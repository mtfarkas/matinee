using Matinee.Core.Segments;
using Matinee.Core.Settings;
using Matinee.Core.Tracks;

namespace Matinee.Core.Playback;

/// <summary>
/// One player lifetime: loads the request, reports to the server, resolves skippable segments (with the player's
/// duration, so an item without a runtime still gets them), and turns mid-playback track switches into series track
/// memory. Not thread-safe: call it, and let the player raise its events, on one thread (the UI thread in the app).
/// </summary>
public sealed class PlaybackSession
{
    private readonly IPlayer _player;
    private readonly IMediaServer _server;
    private readonly PlaybackPlanner _planner;
    private readonly TrackMemoryStore _memory;
    private readonly Func<AppSettings> _settings;
    private readonly TimeProvider _time;

    private PlaybackReporter? _reporter;
    private IReadOnlyList<SkipSegment>? _serverSegments;
    private bool _segmentsResolved;
    private bool _lastPaused;

    public PlaybackSession(IPlayer player, IMediaServer server, PlaybackPlanner planner, TrackMemoryStore memory,
        Func<AppSettings> settings, TimeProvider time)
    {
        _player = player;
        _server = server;
        _planner = planner;
        _memory = memory;
        _settings = settings;
        _time = time;
        _player.StateChanged += OnStateChanged;
    }

    /// <summary>What's playing. Set by <see cref="StartAsync"/>.</summary>
    public PlayRequest Current { get; private set; } = null!;

    /// <summary>The current picks, as server stream indexes.</summary>
    public TrackSelection Tracks { get; private set; } = new(null, null);

    /// <summary>Empty until the duration is known.</summary>
    public IReadOnlyList<SkipSegment> Segments { get; private set; } = [];

    /// <summary>The segment the position is in (Start &lt;= position &lt; End), if any.</summary>
    public SkipSegment? ActiveSegment { get; private set; }

    /// <summary>The last track-memory save (tests await it).</summary>
    public Task? PendingSave { get; private set; }

    /// <summary>Raised when <see cref="Current"/>, <see cref="Tracks"/>, <see cref="Segments"/> or
    /// <see cref="ActiveSegment"/> changed.</summary>
    public event Action? Changed;

    public async Task StartAsync(PlayRequest request, CancellationToken ct)
    {
        Current = request;
        Tracks = request.Tracks;
        Segments = [];
        ActiveSegment = null;
        _serverSegments = null;
        _segmentsResolved = false;
        Changed?.Invoke();

        var segments = FetchSegmentsAsync(request.Item.Id, ct);
        await _player.LoadAsync(PlayerMedia.From(request), ct);
        _serverSegments = await segments;
        _lastPaused = _player.State.IsPaused;

        _reporter = new PlaybackReporter(_server, _time);
        _reporter.Start(Snapshot);
        TryResolveSegments(_player.State);
    }

    private async Task<IReadOnlyList<SkipSegment>> FetchSegmentsAsync(string itemId, CancellationToken ct)
    {
        try
        {
            return await _server.GetSegmentsAsync(itemId, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            return []; // Chapters still work.
        }
    }

    private PlaybackReport Snapshot()
    {
        var state = _player.State;
        return new PlaybackReport(Current.Item.Id, Current.Source.MediaSourceId, state.Position, state.IsPaused,
            Tracks.AudioIndex, Tracks.SubtitleIndex);
    }

    private void OnStateChanged(PlayerState state)
    {
        if (_reporter is null) return;
        if (state.IsPaused != _lastPaused)
        {
            _lastPaused = state.IsPaused;
            _reporter.ReportNow();
        }
        TryResolveSegments(state);
        UpdateActiveSegment(state.Position);
    }

    /// <summary>Once per item: the player's duration when known, else the server's runtime when it has one.</summary>
    private void TryResolveSegments(PlayerState state)
    {
        if (_segmentsResolved || _serverSegments is null) return;
        var duration = state.Duration ?? (Current.Source.Duration > TimeSpan.Zero ? Current.Source.Duration : (TimeSpan?)null);
        if (duration is null) return;
        _segmentsResolved = true;
        Segments = SegmentDetector.Resolve(_serverSegments, Current.Source.Chapters, duration.Value, ChapterKeywords.Default);
        Changed?.Invoke();
    }

    private void UpdateActiveSegment(TimeSpan position)
    {
        var active = Segments.FirstOrDefault(s => s.Start <= position && position < s.End);
        if (active == ActiveSegment) return;
        ActiveSegment = active;
        Changed?.Invoke();
    }

    /// <summary>Seeks to the end of the active segment; nothing without one. No auto-skip in v1.</summary>
    public void Skip()
    {
        if (ActiveSegment is { } segment) _player.Seek(segment.End);
    }

    public void SelectAudio(AudioTrack track)
    {
        _player.SelectAudio(track.Index);
        Tracks = Tracks with { AudioIndex = track.Index };
        OnTracksChanged();
    }

    /// <summary>Null turns subtitles off.</summary>
    public void SelectSubtitle(SubtitleTrack? track)
    {
        _player.SelectSubtitle(track?.Index);
        Tracks = Tracks with { SubtitleIndex = track?.Index };
        OnTracksChanged();
    }

    private void OnTracksChanged()
    {
        Remember();
        _reporter?.ReportNow();
        Changed?.Invoke();
    }

    /// <summary>Episodes: the pick becomes the series' preference (by language, mode and title tag), exactly as on the
    /// details page. Movies: the pick applies to this play only.</summary>
    private void Remember()
    {
        if (Current.Item is not { Kind: MediaItemKind.Episode, SeriesId: { Length: > 0 } seriesId }) return;
        var audio = Current.Source.AudioTracks.FirstOrDefault(t => t.Index == Tracks.AudioIndex);
        var subtitle = Current.Source.SubtitleTracks.FirstOrDefault(t => t.Index == Tracks.SubtitleIndex);
        _memory.Set(seriesId, TrackPreferences.FromPick(audio, subtitle, _memory.Get(seriesId)));
        PendingSave = SaveQuietlyAsync();
    }

    private async Task SaveQuietlyAsync()
    {
        try
        {
            await _memory.SaveAsync(CancellationToken.None);
        }
        catch (IOException)
        {
            // Kept in memory for this run; the next change saves again.
        }
    }

    /// <summary>Reports Stopped once. Doesn't dispose the player.</summary>
    public Task StopAsync() => _reporter?.StopAsync() ?? Task.CompletedTask;
}
