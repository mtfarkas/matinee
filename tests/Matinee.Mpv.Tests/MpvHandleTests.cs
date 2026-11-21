namespace Matinee.Mpv.Tests;

public class MpvHandleTests
{
    private static MpvHandle Headless()
    {
        var mpv = MpvHandle.Create();
        mpv.SetOption("config", "no");
        mpv.SetOption("vo", "null");
        mpv.SetOption("ao", "null");
        mpv.SetOption("idle", "yes");
        mpv.Initialize();
        return mpv;
    }

    [Fact]
    public void InitializesHeadless()
    {
        using var mpv = Headless();
        Assert.StartsWith("mpv ", mpv.GetString("mpv-version"));
    }

    [Fact]
    public void ChangeListAppendKeepsHeaderAsOneEntry()
    {
        using var mpv = Headless();
        const string header = "Authorization: MediaBrowser Client=\"Matinee\", Token=\"t\"";
        mpv.Command("change-list", "http-header-fields", "append", header);
        Assert.Equal([header], mpv.GetStringList("http-header-fields"));
    }

    [Fact]
    public void SetStringListSetsEachEntry()
    {
        using var mpv = Headless();
        mpv.SetStringList("sub-files", ["http://a/1.srt", "http://a/b;c.srt"]);
        Assert.Equal(["http://a/1.srt", "http://a/b;c.srt"], mpv.GetStringList("sub-files"));
    }

    [Fact]
    public void GetMapListReadsDecoderList()
    {
        using var mpv = Headless();
        var decoders = mpv.GetMapList("decoder-list");
        Assert.NotNull(decoders);
        Assert.NotEmpty(decoders);
        Assert.All(decoders, d =>
        {
            Assert.False(string.IsNullOrEmpty(d.GetValueOrDefault("codec")));
            Assert.False(string.IsNullOrEmpty(d.GetValueOrDefault("driver")));
        });
        Assert.Null(mpv.GetMapList("pause"));
    }

    [Fact]
    public void BadOptionThrowsMpvException()
    {
        using var mpv = MpvHandle.Create();
        Assert.Throws<MpvException>(() => mpv.SetOption("no-such-option", "1"));
    }

    [Fact]
    public void DisposeTwiceIsSafe()
    {
        var mpv = Headless();
        mpv.Dispose();
        mpv.Dispose();
    }

    [Fact]
    public void ObservedPropertyArrivesAsEvent()
    {
        using var mpv = Headless();
        mpv.Observe(7, "pause", MpvFormat.Flag);
        mpv.SetProperty("pause", "yes");
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            var e = mpv.WaitEvent(1);
            if (e is { Id: MpvEventId.PropertyChange, ReplyUserdata: 7, Value: true }) return;
        }
        Assert.Fail("no pause=true property change");
    }
}
