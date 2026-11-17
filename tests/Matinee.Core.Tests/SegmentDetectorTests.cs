using Matinee.Core.Segments;

namespace Matinee.Core.Tests;

public class SegmentDetectorTests
{
    private static readonly TimeSpan Duration = TimeSpan.FromMinutes(24);
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);
    private static Chapter C(string? name, double startSeconds) => new(name, S(startSeconds));
    private static readonly SkipSegment[] NoServer = [];

    private static IReadOnlyList<SkipSegment> Resolve(IReadOnlyList<SkipSegment> server, params Chapter[] chapters) =>
        SegmentDetector.Resolve(server, chapters, Duration, ChapterKeywords.Default);

    [Fact]
    public void ServerSegmentsWinOverChapters()
    {
        var server = new[]
        {
            new SkipSegment(SegmentKind.Outro, S(1300), S(1400)),
            new SkipSegment(SegmentKind.Intro, S(30), S(120)),
        };
        var result = Resolve(server, C("Intro", 0), C("Part A", 90));
        Assert.Equal([server[1], server[0]], result); // only server segments, sorted by start
    }

    [Fact]
    public void IntroChapterBecomesSegmentEndingAtNextChapter()
    {
        var result = Resolve(NoServer, C("Cold open", 0), C("Opening", 60), C("Part A", 150));
        Assert.Equal([new SkipSegment(SegmentKind.Intro, S(60), S(150))], result);
    }

    [Fact]
    public void LastCreditsChapterEndsAtDuration()
    {
        var result = Resolve(NoServer, C("Part A", 0), C("End Credits", 1350));
        Assert.Equal([new SkipSegment(SegmentKind.Outro, S(1350), Duration)], result);
    }

    [Theory]
    [InlineData("Operation")]
    [InlineData("Edward")]
    [InlineData("Introduction to the case")]
    public void KeywordMustBeWholeWord(string name)
    {
        Assert.Empty(Resolve(NoServer, C(name, 0), C("Part A", 60)));
    }

    [Theory]
    [InlineData("OP", SegmentKind.Intro)]
    [InlineData("Opening Credits", SegmentKind.Intro)]
    [InlineData("Intro - Cold open", SegmentKind.Intro)]
    [InlineData("  op: Theme  ", SegmentKind.Intro)]
    [InlineData("ED", SegmentKind.Outro)]
    [InlineData("CREDITS", SegmentKind.Outro)]
    public void KeywordsAreCaseInsensitive(string name, SegmentKind kind)
    {
        var result = Resolve(NoServer, C(name, 0), C("Part A", 60));
        Assert.Equal([new SkipSegment(kind, S(0), S(60))], result);
    }

    [Fact]
    public void UnnamedChaptersAreIgnored()
    {
        Assert.Empty(Resolve(NoServer, C(null, 0), C("", 60), C("   ", 120), C("Part A", 180)));
    }

    [Fact]
    public void ZeroLengthChapterIsDropped()
    {
        var result = Resolve(NoServer, C("Intro", 60), C("Part A", 60), C("Outro", 1300), C("Preview", 1300.5));
        Assert.Empty(result); // 0 s intro and 0.5 s outro are both dropped (< 1 s)
    }

    [Fact]
    public void ChapterBeyondDurationIsClampedOrDropped()
    {
        var result = Resolve(NoServer, C("Part A", 0), C("Credits", 1400), C("Ending", 1500));
        // Credits 1400..1500 is clamped to 1400..1440; Ending starts past the end and is dropped.
        Assert.Equal([new SkipSegment(SegmentKind.Outro, S(1400), Duration)], result);
    }

    [Fact]
    public void ServerSegmentWithEndBeforeStartIsDropped()
    {
        var server = new[] { new SkipSegment(SegmentKind.Intro, S(120), S(30)) };
        var result = Resolve(server, C("Intro", 0), C("Part A", 90));
        Assert.Equal([new SkipSegment(SegmentKind.Intro, S(0), S(90))], result); // falls back to chapters
    }

    [Fact]
    public void ServerSegmentIsClampedToDuration()
    {
        var server = new[] { new SkipSegment(SegmentKind.Outro, S(1400), S(2000)) };
        Assert.Equal([new SkipSegment(SegmentKind.Outro, S(1400), Duration)], Resolve(server));
    }
}
