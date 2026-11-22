using Matinee.Core.Tests;
using Matinee.Mpv.Tests.Support;

namespace Matinee.Mpv.Tests;

/// <summary>
/// The check a newer libmpv has to pass: whatever libmpv is pinned must still offer everything the baseline (taken
/// from shinchiro's 20261111 DLL) did, unless build/libmpv/dropped.json lists the entry with a reason, and must always
/// offer the formats Matinee can't do without. Decoders are compared by driver name (h264, libdav1d); the must-haves
/// by codec, so a different decoder for the same codec still counts.
/// </summary>
public class LibmpvCapabilityTests
{
    private static readonly string[] MustHaveCodecs =
    [
        "h264", "hevc", "av1", "vp9", "mpeg2video", "vc1", "aac", "ac3", "eac3", "truehd", "dts", "flac", "opus", "vorbis",
        "mp3", "pcm_s16le",
    ];
    // Subtitle decoders aren't in mpv's decoder-list (it lists audio and video only), so ASS/SSA, SRT, WebVTT, PGS,
    // DVD/DVB and mov_text are checked by hand on a libmpv bump (CONTRIBUTING.md → libmpv).
    private static readonly string[] MustHaveDemuxers = ["matroska", "mov", "mpegts", "avi"]; // lavf names like "matroska,webm" are split into their parts
    private static readonly string[] MustHaveProtocols = ["http", "https", "tls"];

    private static LibmpvCapabilities Current()
    {
        using var mpv = MpvHandle.Create();
        mpv.SetOption("config", "no");
        mpv.SetOption("vo", "null");
        mpv.SetOption("ao", "null");
        mpv.SetOption("idle", "yes");
        mpv.Initialize();
        return LibmpvCapabilities.Read(mpv);
    }

    [WindowsFact("checks the shipped win-x64 libmpv against its baseline")]
    [Trait("Job", "Windows")]
    public void EveryBaselineEntryIsPresentOrDropped()
    {
        var baseline = LibmpvCapabilities.Load(RepoFiles.PathOf("build/libmpv/baseline.json"));
        var dropped = DroppedCapabilities.Load(RepoFiles.PathOf("build/libmpv/dropped.json"));
        var current = Current();

        var missing = new List<string>();
        void Check(string list, IEnumerable<string> before, IEnumerable<string> now, IReadOnlyDictionary<string, string> allowed)
        {
            var gone = before.Except(now, StringComparer.Ordinal).Where(n => !allowed.ContainsKey(n)).ToList();
            if (gone.Count > 0) missing.Add($"{list}: {string.Join(", ", gone)}");
        }
        Check("decoders", baseline.Decoders, current.Decoders, dropped.Decoders);
        Check("demuxers", baseline.Demuxers, current.Demuxers, dropped.Demuxers);
        Check("protocols", baseline.Protocols, current.Protocols, dropped.Protocols);

        Assert.True(missing.Count == 0,
            "Missing from this libmpv and not listed in build/libmpv/dropped.json:\n" + string.Join("\n", missing));
    }

    [WindowsFact("checks the shipped win-x64 libmpv against its baseline")]
    [Trait("Job", "Windows")]
    public void DroppedEntriesHaveReasons()
    {
        var dropped = DroppedCapabilities.Load(RepoFiles.PathOf("build/libmpv/dropped.json"));
        Assert.All(dropped.Decoders.Concat(dropped.Demuxers).Concat(dropped.Protocols),
            e => Assert.False(string.IsNullOrWhiteSpace(e.Value), $"{e.Key} has no reason"));
    }

    [WindowsFact("checks the shipped win-x64 libmpv against its baseline")]
    [Trait("Job", "Windows")]
    public void MustHavesArePresent()
    {
        var current = Current();
        var codecs = current.DecoderCodecs.Select(d => d.Codec).ToHashSet(StringComparer.Ordinal);
        var missing = MustHaveCodecs.Where(c => !codecs.Contains(c))
            .Concat(MustHaveDemuxers.Where(d => !current.Demuxers.Contains(d)))
            .Concat(MustHaveProtocols.Where(p => !current.Protocols.Contains(p))).ToList();
        Assert.True(missing.Count == 0, "Must-haves missing from this libmpv: " + string.Join(", ", missing));
    }

    /// <summary>Writes build/libmpv/baseline.json from the pinned libmpv when MATINEE_WRITE_LIBMPV_BASELINE=1; otherwise
    /// does nothing. Run against the DLL the baseline should describe (it was taken from shinchiro's 20261111 build).</summary>
    [WindowsFact("checks the shipped win-x64 libmpv against its baseline")]
    [Trait("Job", "Windows")]
    public void WritesBaselineWhenAsked()
    {
        if (Environment.GetEnvironmentVariable("MATINEE_WRITE_LIBMPV_BASELINE") != "1") return;
        Current().Save(RepoFiles.PathOf("build/libmpv/baseline.json"));
    }
}
