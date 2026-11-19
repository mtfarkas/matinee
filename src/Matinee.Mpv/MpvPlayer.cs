using System.Globalization;
using Matinee.Core;
using Matinee.Core.Playback;

namespace Matinee.Mpv;

/// <summary>
/// <see cref="IPlayer"/> over libmpv. One background thread drains mpv's events; state changes and events reach
/// subscribers through <c>post</c> (the UI thread's dispatcher in the app). The token travels only in the HTTP header
/// list, and mpv never writes a log file.
/// </summary>
public sealed class MpvPlayer : IPlayer
{
    private static readonly TimeSpan PositionPostInterval = TimeSpan.FromMilliseconds(250);

    private enum Prop : ulong
    {
        TimePos = 1, Duration, CacheDuration, CacheTime, CacheSpeed, Pause, PausedForCache, Mute, EofReached, Volume,
    }

    private readonly MpvHandle _mpv;
    private readonly PlayerOptions _options;
    private readonly Action<Action> _post;
    private readonly Thread _events;
    private readonly Lock _gate = new();

    private PlayerState _state = PlayerState.Initial;
    private int _postPending;
    private long _lastPostTicks;
    private int _disposed;

    // Guarded by _gate.
    private TaskCompletionSource? _load;
    private PlayerMedia? _media;
    private IReadOnlyList<MpvTrack> _tracks = [];
    private bool _loaded;
    private bool _endedRaised;

    private MpvPlayer(MpvHandle mpv, PlayerOptions options, Action<Action> post)
    {
        _mpv = mpv;
        _options = options;
        _post = post;
        _events = new Thread(EventLoop) { IsBackground = true, Name = "mpv events" };
    }

    /// <summary>For tests: the underlying handle.</summary>
    internal MpvHandle Handle => _mpv;

    public PlayerState State => Volatile.Read(ref _state);

    public event Action<PlayerState>? StateChanged;
    public event Action? Ended;
    public event Action<string>? Failed;

    public static MpvPlayer Create(IVideoSurface surface, PlayerOptions options, Action<Action> post)
    {
        var mpv = MpvHandle.Create();
        try
        {
            surface.Configure(mpv);
            Configure(mpv, options);
            mpv.Initialize();
            mpv.RequestLogMessages("warn");
            var player = new MpvPlayer(mpv, options, post);
            player.Observe();
            player._events.Start();
            return player;
        }
        catch
        {
            mpv.Dispose();
            throw;
        }
    }

    private static void Configure(MpvHandle mpv, PlayerOptions options)
    {
        // Never "log-file": at debug level it contains the Authorization header. config=no keeps a user mpv.conf out.
        (string Name, string Value)[] settings =
        [
            ("config", "no"),
            ("terminal", "no"),
            ("load-scripts", "no"),
            ("ytdl", "no"),
            ("idle", "yes"),
            ("hwdec", options.HardwareDecoding ? "auto-safe" : "no"),
            ("osc", "no"),
            ("input-default-bindings", "no"),
            ("input-vo-keyboard", "no"),
            ("input-cursor", "no"),
            ("cursor-autohide", "no"),
            ("keep-open", "yes"),
            ("cache", "yes"),
            ("demuxer-max-bytes", $"{options.CacheMiB}MiB"),
            ("demuxer-max-back-bytes", "64MiB"),
            ("sub-scale", options.SubtitleScale.ToString(CultureInfo.InvariantCulture)),
            ("volume-max", "100"),
        ];
        foreach (var (name, value) in settings) mpv.SetOption(name, value);
        if (options.NullAudio) mpv.SetOption("ao", "null");
    }

    private void Observe()
    {
        _mpv.Observe((ulong)Prop.TimePos, "time-pos", MpvFormat.Double);
        _mpv.Observe((ulong)Prop.Duration, "duration", MpvFormat.Double);
        _mpv.Observe((ulong)Prop.CacheDuration, "demuxer-cache-duration", MpvFormat.Double);
        _mpv.Observe((ulong)Prop.CacheTime, "demuxer-cache-time", MpvFormat.Double);
        _mpv.Observe((ulong)Prop.CacheSpeed, "cache-speed", MpvFormat.Double);
        _mpv.Observe((ulong)Prop.Pause, "pause", MpvFormat.Flag);
        _mpv.Observe((ulong)Prop.PausedForCache, "paused-for-cache", MpvFormat.Flag);
        _mpv.Observe((ulong)Prop.Mute, "mute", MpvFormat.Flag);
        _mpv.Observe((ulong)Prop.EofReached, "eof-reached", MpvFormat.Flag);
        _mpv.Observe((ulong)Prop.Volume, "volume", MpvFormat.Double);
    }

    public async Task LoadAsync(PlayerMedia media, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        var load = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            _load?.TrySetCanceled();
            _load = load;
            _media = media;
            _loaded = false;
            _endedRaised = false;
            _tracks = [];
        }
        // A new file: nothing of the previous one's position, duration or cache carries over (volume and mute do).
        var previous = State;
        Volatile.Write(ref _state, previous with
        {
            Position = media.Start, Duration = null, IsBuffering = false,
            BufferedAhead = null, BufferedUntil = null, DownloadSpeed = null,
        });

        _mpv.Command("change-list", "http-header-fields", "clr", "");
        foreach (var (name, value) in media.Headers)
            _mpv.Command("change-list", "http-header-fields", "append", $"{name}: {value}");
        _mpv.SetStringList("sub-files", media.Subtitles.Where(s => s is { IsExternal: true, ExternalUri: not null })
            .Select(s => s.ExternalUri!.ToString()).ToList());
        _mpv.SetProperty("start", media.Start.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture));
        _mpv.SetProperty("pause", "yes");
        _mpv.Command("loadfile", media.StreamUri.ToString(), "replace");

        await using (ct.Register(() =>
        {
            if (load.TrySetCanceled(ct)) TryCommand("stop");
        }))
        {
            await load.Task.ConfigureAwait(false);
        }
    }

    public void SetPaused(bool paused) => TrySetProperty("pause", paused ? "yes" : "no");

    public void Seek(TimeSpan position) =>
        TryCommand("seek", position.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture), "absolute+exact");

    public void SeekBy(TimeSpan delta) =>
        TryCommand("seek", delta.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture), "relative+exact");

    public void SetVolume(int percent) => TrySetProperty("volume", Math.Clamp(percent, 0, 100).ToString(CultureInfo.InvariantCulture));

    public void SetMuted(bool muted) => TrySetProperty("mute", muted ? "yes" : "no");

    public void SelectAudio(int? serverIndex)
    {
        PlayerMedia? media;
        IReadOnlyList<MpvTrack> tracks;
        lock (_gate)
        {
            media = _media;
            tracks = _tracks;
        }
        if (media is null) return;
        TrySetProperty("aid", AudioId(serverIndex, media, tracks));
    }

    public void SelectSubtitle(int? serverIndex)
    {
        PlayerMedia? media;
        IReadOnlyList<MpvTrack> tracks;
        lock (_gate)
        {
            media = _media;
            tracks = _tracks;
        }
        if (media is null) return;
        TrySetProperty("sid", SubtitleId(serverIndex, media, tracks));
    }

    private static string AudioId(int? serverIndex, PlayerMedia media, IReadOnlyList<MpvTrack> tracks) =>
        serverIndex is { } i && TrackMap.ToMpvAudio(i, media.Audio, tracks) is { } id
            ? id.ToString(CultureInfo.InvariantCulture)
            : "auto";

    private static string SubtitleId(int? serverIndex, PlayerMedia media, IReadOnlyList<MpvTrack> tracks) =>
        serverIndex is { } i && TrackMap.ToMpvSubtitle(i, media.Subtitles, tracks) is { } id
            ? id.ToString(CultureInfo.InvariantCulture)
            : "no";

    private void EventLoop()
    {
        while (true)
        {
            MpvEvent e;
            try
            {
                e = _mpv.WaitEvent(-1);
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            switch (e.Id)
            {
                case MpvEventId.Shutdown:
                    return;
                case MpvEventId.PropertyChange:
                    OnProperty((Prop)e.ReplyUserdata, e.Value);
                    break;
                case MpvEventId.FileLoaded:
                    OnFileLoaded();
                    break;
                case MpvEventId.EndFile when e.EndReason == MpvEndFileReason.Error:
                    OnEndFileError(e.Error);
                    break;
                case MpvEventId.LogMessage when e.LogText is not null:
                    _options.Log?.Invoke(MpvLog.Redact(e.LogText));
                    break;
            }
        }
    }

    private void OnFileLoaded()
    {
        var tracks = ReadTracks();
        TaskCompletionSource? load;
        PlayerMedia? media;
        lock (_gate)
        {
            _tracks = tracks;
            _loaded = true;
            load = _load;
            media = _media;
        }
        if (media is not null)
        {
            TrySetProperty("aid", AudioId(media.Tracks.AudioIndex, media, tracks));
            TrySetProperty("sid", SubtitleId(media.Tracks.SubtitleIndex, media, tracks));
        }
        TrySetProperty("pause", "no");
        load?.TrySetResult();
    }

    private void OnEndFileError(int error)
    {
        var reason = MpvHandle.ErrorString(error);
        TaskCompletionSource? load;
        bool loaded;
        lock (_gate)
        {
            load = _load;
            loaded = _loaded;
        }
        if (!loaded)
        {
            load?.TrySetException(new PlayerException($"Couldn't open the stream: {reason}"));
            return;
        }
        _post(() => Failed?.Invoke($"The stream stopped: {reason}"));
    }

    private List<MpvTrack> ReadTracks()
    {
        var count = _mpv.GetInt64("track-list/count") ?? 0;
        var tracks = new List<MpvTrack>((int)count);
        for (var i = 0; i < count; i++)
        {
            var prefix = $"track-list/{i}/";
            tracks.Add(new MpvTrack(
                _mpv.GetInt64(prefix + "id") ?? -1,
                _mpv.GetString(prefix + "type") ?? "",
                _mpv.GetFlag(prefix + "external") ?? false,
                _mpv.GetString(prefix + "external-filename"),
                _mpv.GetInt64(prefix + "ff-index")));
        }
        return tracks;
    }

    private void OnProperty(Prop prop, object? value)
    {
        var s = State;
        static TimeSpan? Seconds(object? v) => v is double d && double.IsFinite(d) ? TimeSpan.FromSeconds(Math.Max(0, d)) : null;
        var flag = value is true;
        var next = prop switch
        {
            Prop.TimePos => s with { Position = Seconds(value) ?? s.Position },
            Prop.Duration => s with { Duration = Seconds(value) is { } d && d > TimeSpan.Zero ? d : null },
            Prop.CacheDuration => s with { BufferedAhead = Seconds(value) },
            Prop.CacheTime => s with { BufferedUntil = Seconds(value) },
            Prop.CacheSpeed => s with { DownloadSpeed = value as double? },
            Prop.Pause => s with { IsPaused = flag },
            Prop.PausedForCache => s with { IsBuffering = flag },
            Prop.Mute => s with { IsMuted = flag },
            Prop.Volume => s with { Volume = value is double v ? (int)Math.Round(v) : s.Volume },
            _ => s,
        };
        if (prop == Prop.EofReached)
        {
            if (flag) RaiseEndedOnce();
            else ResetEnded(); // seeked back from the end: the next end is a new one
        }
        if (next == s) return;
        Volatile.Write(ref _state, next);
        SchedulePost(positionOnly: prop is Prop.TimePos or Prop.CacheDuration or Prop.CacheTime or Prop.CacheSpeed);
    }

    /// <summary>How far before the end an end of file still counts as the real end.</summary>
    private static readonly TimeSpan EndTolerance = TimeSpan.FromSeconds(5);

    /// <summary>mpv reports a connection that dropped mid-file as an ordinary end of file (it plays out the cache, then
    /// eof-reached). Only an end of file at the end of the duration is <see cref="Ended"/>; earlier, it's
    /// <see cref="Failed"/> (otherwise the item would be reported watched and the next episode would start).</summary>
    private void ResetEnded()
    {
        lock (_gate)
        {
            if (_loaded) _endedRaised = false;
        }
    }

    private void RaiseEndedOnce()
    {
        lock (_gate)
        {
            if (!_loaded || _endedRaised) return;
            _endedRaised = true;
        }
        var state = State;
        if (state.Duration is { } duration && state.Position < duration - EndTolerance)
            _post(() => Failed?.Invoke("The stream stopped before the end."));
        else
            _post(() => Ended?.Invoke());
    }

    /// <summary>At most one post in flight; the posted action reads the latest snapshot. Position-only changes (every
    /// frame while playing) are posted at most every 250 ms.</summary>
    private void SchedulePost(bool positionOnly)
    {
        var now = Environment.TickCount64;
        if (positionOnly && now - Volatile.Read(ref _lastPostTicks) < PositionPostInterval.TotalMilliseconds) return;
        if (Interlocked.Exchange(ref _postPending, 1) == 1) return;
        Volatile.Write(ref _lastPostTicks, now);
        _post(() =>
        {
            Volatile.Write(ref _postPending, 0);
            StateChanged?.Invoke(State);
        });
    }

    private void TrySetProperty(string name, string value)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        try
        {
            _mpv.SetProperty(name, value);
        }
        catch (MpvException)
        {
            // Not applicable right now (e.g. no file loaded); nothing to do.
        }
    }

    private void TryCommand(params string[] args)
    {
        if (Volatile.Read(ref _disposed) != 0) return;
        try
        {
            _mpv.Command(args);
        }
        catch (MpvException)
        {
            // e.g. seeking with no file loaded.
        }
    }

    /// <summary>Quits mpv, waits for the event thread to see the shutdown, then destroys the handle off the caller's
    /// thread. Idempotent.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        lock (_gate) _load?.TrySetCanceled();
        await Task.Run(() =>
        {
            try
            {
                _mpv.Command("quit");
            }
            catch (MpvException)
            {
                _mpv.Wakeup();
            }
            _events.Join(TimeSpan.FromSeconds(5));
            _mpv.Dispose();
        }).ConfigureAwait(false);
    }
}
