using Matinee.Core;

namespace Matinee.Mpv;

/// <summary>One entry of mpv's <c>track-list</c>. <see cref="Type"/> is <c>audio</c>, <c>sub</c> or <c>video</c>.</summary>
public sealed record MpvTrack(long Id, string Type, bool External, string? ExternalFilename, long? FfIndex);

/// <summary>
/// Maps the server's stream index to an mpv track id. Embedded tracks map by their order within the type, not by
/// <c>ff-index</c>: Jellyfin can list external subtitles before the embedded streams, which shifts its indexes away
/// from ffmpeg's. External subtitles map by URL (mpv's <c>external-filename</c> is the URL it was given).
/// </summary>
public static class TrackMap
{
    public static long? ToMpvAudio(int serverIndex, IReadOnlyList<AudioTrack> audio, IReadOnlyList<MpvTrack> tracks)
    {
        var position = audio.OrderBy(t => t.Index).Select(t => t.Index).ToList().IndexOf(serverIndex);
        return Embedded(tracks, "audio", position);
    }

    public static long? ToMpvSubtitle(int serverIndex, IReadOnlyList<SubtitleTrack> subs, IReadOnlyList<MpvTrack> tracks)
    {
        var track = subs.FirstOrDefault(t => t.Index == serverIndex);
        if (track is null) return null;
        if (track.IsExternal)
        {
            // The escaped form, as it was given to mpv (sub-files): ToString() would unescape a space.
            var url = track.ExternalUri?.AbsoluteUri;
            return url is null ? null : tracks.FirstOrDefault(t => t is { Type: "sub", External: true } && t.ExternalFilename == url)?.Id;
        }
        var position = subs.Where(t => !t.IsExternal).OrderBy(t => t.Index).Select(t => t.Index).ToList().IndexOf(serverIndex);
        return Embedded(tracks, "sub", position);
    }

    private static long? Embedded(IReadOnlyList<MpvTrack> tracks, string type, int position)
    {
        if (position < 0) return null;
        var embedded = tracks.Where(t => t.Type == type && !t.External).OrderBy(t => t.Id).ToList();
        return position < embedded.Count ? embedded[position].Id : null;
    }
}
