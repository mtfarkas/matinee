using Matinee.Core;

namespace Matinee.App.Features.Details;

/// <summary>One entry in a track picker. Exactly one of the tracks is set, except "Off" (neither).</summary>
public sealed record TrackOption(string Label, AudioTrack? Audio, SubtitleTrack? Subtitle)
{
    public static TrackOption Off { get; } = new("Off", null, null);

    public static TrackOption For(AudioTrack track) => new(track.Title ?? track.Language.ToUpperInvariant(), track, null);

    /// <summary>The title plus " (Forced)" / " (External)" unless the title already says so.</summary>
    public static TrackOption For(SubtitleTrack track)
    {
        var label = track.Title ?? track.Language.ToUpperInvariant();
        if (track.IsForced && !label.Contains("forced", StringComparison.OrdinalIgnoreCase)) label += " (Forced)";
        if (track.IsExternal && !label.Contains("external", StringComparison.OrdinalIgnoreCase)) label += " (External)";
        return new TrackOption(label, null, track);
    }

    public override string ToString() => Label;
}
