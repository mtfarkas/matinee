namespace Matinee.Mpv;

/// <summary>Per-player settings. <paramref name="Log"/> receives mpv's warning-and-worse lines, already redacted.
/// <paramref name="SubtitleStyle"/> null is the default style.</summary>
public sealed record PlayerOptions(
    bool HardwareDecoding,
    double SubtitleScale,
    int CacheMiB,
    bool NullAudio = false,
    Action<string>? Log = null,
    Matinee.Core.Settings.SubtitleStyle? SubtitleStyle = null);
