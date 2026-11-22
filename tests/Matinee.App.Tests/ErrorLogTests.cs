using Matinee.App.Diagnostics;
using Microsoft.Extensions.Time.Testing;

namespace Matinee.App.Tests;

public sealed class ErrorLogTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 19, 12, 0, 0, TimeSpan.Zero));

    public void Dispose() => _dir.Dispose();

    private ErrorLog Log(long capacity = 1024 * 1024) => new(Path.Combine(_dir.Path, "logs"), _time, capacity);

    [Fact]
    public void EntryHasUtcTimeCategoryAndText()
    {
        var log = Log();

        log.Write("mpv", "hello");

        Assert.Equal("2026-11-19T12:00:00.000Z [mpv] hello" + Environment.NewLine, File.ReadAllText(log.FilePath));
    }

    [Fact]
    public void TokensAreRedactedOnEveryLine()
    {
        var log = Log();

        log.Write("unhandled", new InvalidOperationException("outer", new HttpRequestException("Token=\"abc123\" failed")));

        var text = File.ReadAllText(log.FilePath);
        Assert.DoesNotContain("abc123", text);
        Assert.Contains("Token=\"***\"", text);
        Assert.Contains("HttpRequestException", text);
    }

    [Fact]
    public void ExceptionIncludesTypeMessageInnerAndStack()
    {
        var log = Log();
        Exception caught;
        try
        {
            throw new InvalidOperationException("boom", new TimeoutException("slow"));
        }
        catch (Exception e)
        {
            caught = e;
        }

        log.Write("unhandled", caught);

        var lines = File.ReadAllLines(log.FilePath);
        Assert.StartsWith("2026-11-19T12:00:00.000Z [unhandled] System.InvalidOperationException: boom", lines[0]);
        Assert.Contains(lines, l => l.Contains("TimeoutException: slow"));
        Assert.Contains(lines, l => l.Contains(" at "));
        Assert.All(lines.Skip(1), l => Assert.StartsWith("  ", l));
    }

    [Fact]
    public void RollsOverKeepingOnePreviousFile()
    {
        var log = Log(capacity: 200);

        for (var i = 0; i < 10; i++) log.Write("t", $"entry {i} " + new string('x', 40));

        var dir = Path.GetDirectoryName(log.FilePath)!;
        var previous = File.ReadAllLines(Path.Combine(dir, "matinee.1.log"));
        var current = File.ReadAllLines(log.FilePath);
        Assert.InRange(new FileInfo(log.FilePath).Length, 1, 200);
        Assert.False(File.Exists(Path.Combine(dir, "matinee.2.log")));
        // Nothing lost at the seam: the previous file ends with the entry just before the current file's first one.
        int Number(string line) => int.Parse(line.Split("entry ")[1].Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(Number(current[0]) - 1, Number(previous[^1]));
        Assert.Equal(9, Number(current[^1]));
    }

    [Fact]
    public void LogDeletedBetweenWritesIsStartedAgain()
    {
        var log = Log();
        log.Write("t", "first");

        File.Delete(log.FilePath); // the user cleared it while Matinee runs
        log.Write("t", "second");

        Assert.Contains("[t] second", File.ReadAllText(log.FilePath));
    }

    [Fact]
    public void LockedLogNeverThrowsAndRecoversOnceReleased()
    {
        var log = Log();
        log.Write("t", "first");

        using (new FileStream(log.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
            log.Write("t", "while locked"); // lost, but never thrown

        log.Write("t", "after");
        var text = File.ReadAllText(log.FilePath);
        Assert.Contains("[t] after", text);
        Assert.DoesNotContain("while locked", text);
    }

    [Fact]
    public void UnwritableDirectoryNeverThrows()
    {
        var file = Path.Combine(_dir.Path, "not-a-dir");
        File.WriteAllText(file, "x");
        var log = new ErrorLog(file, _time);

        log.Write("mpv", "hello");
        log.Write("unhandled", new InvalidOperationException("boom"));
    }

    private sealed class BrokenException : Exception
    {
        public override string ToString() => throw new FormatException("can't describe myself");
        public override string Message => throw new FormatException("no message either");
    }

    [Fact]
    public void AnExceptionThatCantBeDescribedNeverThrows()
    {
        var log = Log();

        log.Write("unhandled", new BrokenException());
        log.Write("mpv", "still logging");

        Assert.Contains("[mpv] still logging", File.ReadAllText(log.FilePath));
    }

    [Fact]
    public void FloodingCategoryIsCappedPerMinuteAndSaysHowManyWereSkipped()
    {
        var log = Log();

        for (var i = 0; i < ErrorLog.EntriesPerMinute + 5; i++) log.Write("mpv", $"decode error {i}");
        log.Write("unhandled", "a real error");
        _time.Advance(TimeSpan.FromMinutes(1));
        log.Write("mpv", "later");

        var lines = File.ReadAllLines(log.FilePath);
        Assert.Equal(ErrorLog.EntriesPerMinute, lines.Count(l => l.Contains("[mpv] decode error")));
        Assert.Contains(lines, l => l.Contains("[unhandled] a real error"));
        Assert.Contains(lines, l => l.Contains("[mpv] (5 more entries skipped in the last minute)"));
        Assert.Contains(lines, l => l.Contains("[mpv] later"));
    }

    [WindowsFact("relies on mandatory file locking: Linux lets the rename onto an open file succeed")]
    [Trait("Job", "Windows")]
    public void FailedRolloverStillWritesTheEntry()
    {
        var log = Log(capacity: 200);
        var dir = Path.GetDirectoryName(log.FilePath)!;
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "matinee.1.log"), "older");
        // Held open without delete sharing (an editor, a scanner): the rename onto it fails.
        using var held = new FileStream(Path.Combine(dir, "matinee.1.log"), FileMode.Open, FileAccess.Read, FileShare.Read);

        for (var i = 0; i < 5; i++) log.Write("t", $"entry {i} " + new string('x', 40));

        var text = File.ReadAllText(log.FilePath);
        for (var i = 0; i < 5; i++) Assert.Contains($"entry {i} ", text);
    }
}
