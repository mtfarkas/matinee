using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Input;
using Matinee.App.Features.Details;
using Matinee.App.Formatting;
using Matinee.Core;
using Matinee.Core.Playback;
using Matinee.Core.Settings;

namespace Matinee.App.Features.Player;

/// <summary>
/// What the overlay controls show and do: title, clock, progress with chapter and segment marks, buffering, volume,
/// track pickers, the episode menu, the skip button and the end screen. The controls show on hover and hide 3 s after
/// the pointer stops (or at once when it leaves the video), except while paused, while a menu is open or while the
/// pointer is over the control bar. A click on the video never pauses: only the button and the keys do.
/// </summary>
public sealed partial class PlayerViewModel : ObservableObject
{
    private static readonly TimeSpan HideAfter = TimeSpan.FromSeconds(3);
    private const int VolumeStep = 5;

    private readonly PlayRequest _request;
    private readonly Func<IPlayer, PlaybackSession> _createSession;
    private readonly SettingsStore _settings;
    private readonly TimeProvider _time;
    private readonly Action<Action> _post;
    private readonly TimeSpan _seekStep;

    private IPlayer? _player;
    private PlaybackSession? _session;
    private ITimer? _hideTimer;
    private Task? _close;
    private string? _optionsItemId;
    private bool _syncing;

    public PlayerViewModel(PlayRequest request, Func<IPlayer, PlaybackSession> createSession, SettingsStore settings,
        TimeProvider time, Action<Action>? post = null)
    {
        _request = request;
        _createSession = createSession;
        _settings = settings;
        _time = time;
        var context = SynchronizationContext.Current;
        _post = post ?? (context is null ? a => a() : a => context.Post(_ => a(), null));
        _seekStep = TimeSpan.FromSeconds(Math.Max(1, settings.Load().SeekStepSeconds));
        SeekStepLabel = ((int)_seekStep.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
        ShowItem(request);
        UpdateClock(PlayerState.Initial with { IsPaused = false });
    }

    private PlayRequest Current => _session?.Current ?? _request;

    [ObservableProperty] public partial string Title { get; private set; } = "";
    [ObservableProperty] public partial string? Subtitle { get; private set; }
    [ObservableProperty] public partial bool IsEpisode { get; private set; }
    [ObservableProperty] public partial string PositionLabel { get; private set; } = "0:00";
    [ObservableProperty] public partial string DurationLabel { get; private set; } = "--:--";
    /// <summary>The duration in seconds (0 while unknown), for the seek bar's hover time.</summary>
    [ObservableProperty] public partial double DurationSeconds { get; private set; }
    [ObservableProperty] public partial double Progress { get; private set; }
    [ObservableProperty] public partial double BufferedUntil { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<SeekMark> Marks { get; private set; } = [];
    [ObservableProperty] public partial bool IsPaused { get; private set; }
    [ObservableProperty] public partial bool IsLoading { get; private set; } = true;
    [ObservableProperty] public partial string? BufferingLabel { get; private set; }
    [ObservableProperty] public partial int Volume { get; set; } = 100;
    [ObservableProperty] public partial bool IsMuted { get; private set; }
    [ObservableProperty] public partial string? SkipLabel { get; private set; }
    [ObservableProperty] public partial string SeekStepLabel { get; private set; }
    [ObservableProperty] public partial TrackOption? SelectedAudio { get; set; }
    [ObservableProperty] public partial TrackOption? SelectedSubtitle { get; set; }
    [ObservableProperty] public partial IReadOnlyList<SeasonGroup> EpisodeMenu { get; private set; } = [];
    [ObservableProperty] public partial string? UpNextTitle { get; private set; }
    [ObservableProperty] public partial string? UpNextLabel { get; private set; }
    [ObservableProperty] public partial bool HasCountdown { get; private set; }
    [ObservableProperty] public partial bool ControlsVisible { get; private set; } = true;
    [ObservableProperty] public partial bool IsFullscreen { get; set; }
    [ObservableProperty] public partial bool IsMenuOpen { get; set; }
    [ObservableProperty] public partial bool IsPointerOverControls { get; set; }

    public ObservableCollection<TrackOption> AudioOptions { get; } = [];
    public ObservableCollection<TrackOption> SubtitleOptions { get; } = [];

    /// <summary>Set when the player closes itself (end, failure, Esc); tests await it.</summary>
    public Task? PendingClose { get; private set; }

    /// <summary>The player has closed (stopped, reported, disposed).</summary>
    public event Action? Closed;

    /// <summary>Raised just before <see cref="Closed"/> when playback couldn't go on.</summary>
    public event Action<string>? Failed;

    /// <summary>Creates the player for a video window (mpv in the app).</summary>
    public Func<nint, IPlayer>? PlayerFactory { get; init; }

    public const string MissingPlayerMessage = "Can't play: libmpv-2.dll is missing or broken.";

    /// <summary>The view calls this once the video window exists: creates the player through
    /// <see cref="PlayerFactory"/> and starts. A missing or broken libmpv closes the player with a message.</summary>
    public async Task StartWithAsync(nint videoWindow)
    {
        IPlayer player;
        try
        {
            player = (PlayerFactory ?? throw new InvalidOperationException("No player factory."))(videoWindow);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException
                                      or Mpv.MpvException)
        {
            await (PendingClose = CloseCoreAsync(MissingPlayerMessage));
            return;
        }
        await StartAsync(player);
    }

    /// <summary>Starts playback on <paramref name="player"/>.</summary>
    public async Task StartAsync(IPlayer player)
    {
        _player = player;
        _session = _createSession(player);
        _session.Changed += OnSessionChanged;
        _session.Finished += () => PendingClose = CloseCoreAsync(null);
        _session.Failed += message => PendingClose = CloseCoreAsync(message);
        player.StateChanged += OnStateChanged;
        player.SetVolume(_settings.Load().Volume);
        try
        {
            await _session.StartAsync(_request, CancellationToken.None);
        }
        catch (PlayerException e)
        {
            await (PendingClose = CloseCoreAsync(e.Message));
            return;
        }
        catch (Exception e) when (_close is not null && e is OperationCanceledException or ObjectDisposedException)
        {
            return; // closed while the first file was loading
        }
        IsLoading = false;
        OnStateChanged(player.State);
        OnSessionChanged();
        ShowControls();
    }

    public void OnPointerMoved() => ShowControls();

    /// <summary>The pointer left the video area: hide now, unless something keeps the controls up.</summary>
    public void OnPointerExited()
    {
        if (KeepControls) return;
        _hideTimer?.Dispose();
        ControlsVisible = false;
    }

    /// <returns>True when the key belongs to the player.</returns>
    public bool HandleKey(Key key, KeyModifiers modifiers)
    {
        switch (PlayerKeys.Map(key, modifiers))
        {
            case PlayerCommand.TogglePause: TogglePause(); break;
            case PlayerCommand.SeekBack: SeekBack(); break;
            case PlayerCommand.SeekForward: SeekForward(); break;
            case PlayerCommand.VolumeUp: _player?.SetVolume(Volume + VolumeStep); break;
            case PlayerCommand.VolumeDown: _player?.SetVolume(Volume - VolumeStep); break;
            case PlayerCommand.ToggleMute: ToggleMute(); break;
            case PlayerCommand.ToggleFullscreen: ToggleFullscreen(); break;
            case PlayerCommand.Escape: Escape(); break;
            case PlayerCommand.Back: PendingClose = CloseAsync(); break;
            default: return false;
        }
        return true;
    }

    /// <summary>Esc: close an open menu, else leave fullscreen, else close the player.</summary>
    private void Escape()
    {
        if (IsMenuOpen) IsMenuOpen = false;
        else if (IsFullscreen) IsFullscreen = false;
        else PendingClose = CloseAsync();
    }

    [RelayCommand]
    private void TogglePause()
    {
        if (_player is { } p) p.SetPaused(!p.State.IsPaused);
    }

    [RelayCommand]
    private void SeekBack() => _player?.SeekBy(-_seekStep);

    [RelayCommand]
    private void SeekForward() => _player?.SeekBy(_seekStep);

    [RelayCommand]
    private void SeekTo(double fraction)
    {
        if (_player is { } p && Duration(p.State) is { } d) p.Seek(d * Math.Clamp(fraction, 0, 1));
    }

    [RelayCommand]
    private void ToggleMute()
    {
        if (_player is { } p) p.SetMuted(!p.State.IsMuted);
    }

    [RelayCommand]
    private void ToggleFullscreen() => IsFullscreen = !IsFullscreen;

    [RelayCommand]
    private void Skip() => _session?.Skip();

    [RelayCommand]
    private async Task PlayEpisodeAsync(MediaItem episode)
    {
        if (_session is null) return;
        IsMenuOpen = false;
        IsLoading = true;
        try
        {
            await _session.PlayEpisodeAsync(episode, CancellationToken.None);
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task PlayNextNowAsync()
    {
        if (_session is null) return;
        IsLoading = true;
        try
        {
            await _session.PlayNextNowAsync();
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private void CancelUpNext() => _session?.CancelUpNext();

    [RelayCommand]
    private Task Close() => CloseAsync();

    /// <summary>Stops (reporting it), keeps the volume for next time and disposes the player. Once.</summary>
    public Task CloseAsync() => CloseCoreAsync(null);

    private Task CloseCoreAsync(string? failure) => _close ??= CloseOnceAsync(failure);

    private async Task CloseOnceAsync(string? failure)
    {
        _hideTimer?.Dispose();
        if (_session is not null) await _session.StopAsync();
        if (_player is not null)
        {
            await SaveVolumeAsync(_player.State.Volume);
            _player.StateChanged -= OnStateChanged;
            await _player.DisposeAsync();
        }
        if (failure is not null) Failed?.Invoke(failure);
        Closed?.Invoke();
    }

    private async Task SaveVolumeAsync(int volume)
    {
        try
        {
            // Only the volume changes: a setting changed elsewhere meanwhile is kept.
            if (_settings.Load().Volume != volume)
                await _settings.UpdateAsync(s => s with { Volume = volume }, CancellationToken.None);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Next time starts at the old volume.
        }
    }

    // ---- State from the player ----

    private void OnStateChanged(PlayerState state)
    {
        _syncing = true;
        try
        {
            IsPaused = state.IsPaused;
            Volume = state.Volume;
            IsMuted = state.IsMuted;
        }
        finally
        {
            _syncing = false;
        }
        BufferingLabel = Labels.Buffering(state.IsBuffering, state.BufferedAhead, state.DownloadSpeed);
        var hadDuration = Marks.Count > 0 || DurationLabel != "--:--";
        UpdateClock(state);
        if (!hadDuration && Duration(state) is not null) UpdateMarks(state);
    }

    private TimeSpan? Duration(PlayerState state) =>
        state.Duration ?? (Current.Source.Duration > TimeSpan.Zero ? Current.Source.Duration : null);

    private void UpdateClock(PlayerState state)
    {
        PositionLabel = Labels.Position(state.Position);
        DurationSeconds = Duration(state)?.TotalSeconds ?? 0;
        if (Duration(state) is { } d)
        {
            DurationLabel = Labels.Position(d);
            Progress = Math.Clamp(state.Position / d, 0, 1);
            BufferedUntil = state.BufferedUntil is { } until ? Math.Clamp(until / d, 0, 1) : 0;
        }
        else
        {
            DurationLabel = "--:--";
            Progress = 0;
            BufferedUntil = 0;
        }
    }

    private void UpdateMarks(PlayerState state)
    {
        if (Duration(state) is not { } d || d <= TimeSpan.Zero)
        {
            Marks = [];
            return;
        }
        var marks = Current.Source.Chapters
            .Where(c => c.Start > TimeSpan.Zero && c.Start < d)
            .Select(c => new SeekMark(SeekMarkKind.Chapter, c.Start / d, c.Start / d))
            .Concat((_session?.Segments ?? []).Select(s => new SeekMark(
                s.Kind == SegmentKind.Intro ? SeekMarkKind.Intro : SeekMarkKind.Outro, s.Start / d, s.End / d)))
            .ToList();
        Marks = marks;
    }

    partial void OnVolumeChanged(int value)
    {
        if (!_syncing) _player?.SetVolume(value);
    }

    partial void OnIsPausedChanged(bool value)
    {
        if (value) ShowControls();
        else RestartHideTimer();
    }

    partial void OnIsMenuOpenChanged(bool value)
    {
        if (value) ControlsVisible = true;
        else RestartHideTimer();
    }

    partial void OnIsPointerOverControlsChanged(bool value)
    {
        if (!value) RestartHideTimer();
    }

    // ---- Auto-hide ----

    private bool KeepControls => IsPaused || IsMenuOpen || IsPointerOverControls;

    private void ShowControls()
    {
        ControlsVisible = true;
        RestartHideTimer();
    }

    private void RestartHideTimer()
    {
        _hideTimer?.Dispose();
        if (_close is not null) return;
        _hideTimer = _time.CreateTimer(_ => _post(TryHide), null, HideAfter, Timeout.InfiniteTimeSpan);
    }

    private void TryHide()
    {
        if (!KeepControls) ControlsVisible = false;
    }

    // ---- From the session ----

    private void OnSessionChanged()
    {
        if (_session is null) return;
        ShowItem(_session.Current);
        _syncing = true;
        try
        {
            SelectedAudio = AudioOptions.FirstOrDefault(o => o.Audio?.Index == _session.Tracks.AudioIndex) ?? SelectedAudio;
            SelectedSubtitle = SubtitleOptions.FirstOrDefault(o => o.Subtitle?.Index == _session.Tracks.SubtitleIndex) ?? TrackOption.Off;
        }
        finally
        {
            _syncing = false;
        }
        SkipLabel = _session.ActiveSegment?.Kind switch
        {
            SegmentKind.Intro => "Skip intro",
            SegmentKind.Outro => "Skip credits",
            _ => null,
        };
        if (_player is not null) UpdateMarks(_player.State);
        EpisodeMenu = BuildEpisodeMenu(_session.Episodes, _session.Current.Item.Id);
        var next = _session.Next;
        UpNextTitle = next is null ? null : EpisodeTitle(next.Episode);
        HasCountdown = next?.CountdownLeft is not null;
        UpNextLabel = next is null ? null
            : next.CountdownLeft is { } left ? $"Up next in {(int)Math.Ceiling(left.TotalSeconds)}" : "Up next";
    }

    /// <summary>Title, subtitle and the track pickers for the item now playing.</summary>
    private void ShowItem(PlayRequest request)
    {
        var item = request.Item;
        IsEpisode = item.Kind == MediaItemKind.Episode;
        if (IsEpisode)
        {
            var numbers = item is { SeasonNumber: { } s, EpisodeNumber: { } e } ? $"S{s} E{e}" : null;
            Title = string.Join(" · ", new[] { item.SeriesName, numbers }.Where(p => !string.IsNullOrEmpty(p)));
            if (Title.Length == 0) Title = item.Name;
            Subtitle = item.Name;
        }
        else
        {
            Title = item.Name;
            Subtitle = null;
        }

        if (_optionsItemId == item.Id) return;
        _optionsItemId = item.Id;
        _syncing = true;
        try
        {
            AudioOptions.Clear();
            foreach (var track in request.Source.AudioTracks) AudioOptions.Add(TrackOption.For(track));
            SubtitleOptions.Clear();
            SubtitleOptions.Add(TrackOption.Off);
            foreach (var track in request.Source.SubtitleTracks) SubtitleOptions.Add(TrackOption.For(track));
            SelectedAudio = AudioOptions.FirstOrDefault(o => o.Audio?.Index == request.Tracks.AudioIndex);
            SelectedSubtitle = SubtitleOptions.FirstOrDefault(o => o.Subtitle?.Index == request.Tracks.SubtitleIndex) ?? TrackOption.Off;
        }
        finally
        {
            _syncing = false;
        }
    }

    partial void OnSelectedAudioChanged(TrackOption? value)
    {
        if (!_syncing && value?.Audio is { } track) _session?.SelectAudio(track);
    }

    partial void OnSelectedSubtitleChanged(TrackOption? value)
    {
        if (!_syncing && value is not null) _session?.SelectSubtitle(value.Subtitle);
    }

    private static IReadOnlyList<SeasonGroup> BuildEpisodeMenu(IReadOnlyList<MediaItem> episodes, string currentId) =>
        episodes
            .GroupBy(e => e.SeasonNumber)
            .OrderBy(g => g.Key is null).ThenBy(g => g.Key)
            .Select(g => new SeasonGroup(
                g.Key switch { null => "Other", 0 => "Specials", { } n => $"Season {n}" },
                g.OrderBy(e => e.EpisodeNumber is null).ThenBy(e => e.EpisodeNumber)
                    .Select(e => new EpisodeEntry(e, e.EpisodeNumber is { } n ? $"E{n} · {e.Name}" : e.Name, e.Id == currentId))
                    .ToList()))
            .ToList();

    private static string EpisodeTitle(MediaItem episode) =>
        episode is { SeasonNumber: { } s, EpisodeNumber: { } e } ? $"S{s} E{e} · {episode.Name}" : episode.Name;
}
