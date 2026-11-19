using Matinee.App.Diagnostics;

namespace Matinee.App.Tests;

[Collection(nameof(StartupTraceTests))] // StartupTrace is process-wide: every test that marks or waits for Home is in here
public class StartupTraceTests
{
    [Fact]
    public void FirstMarkWinsAndFormatIsOneLinePerMark()
    {
        StartupTrace.Reset();
        StartupTrace.Mark("main");
        var first = StartupTrace.Marks[0].Elapsed;
        StartupTrace.Mark("services");
        StartupTrace.Mark("main");

        Assert.Equal(["main", "services"], StartupTrace.Marks.Select(m => m.Name));
        Assert.Equal(first, StartupTrace.Marks[0].Elapsed);
        var lines = StartupTrace.Format().Split('\n');
        Assert.Equal(2, lines.Length);
        Assert.Matches(@"^main \d+ ms$", lines[0]);
        Assert.Matches(@"^services \d+ ms$", lines[1]);
    }
}
