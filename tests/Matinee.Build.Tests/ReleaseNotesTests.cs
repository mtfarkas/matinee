using System.Text;
using System.Text.Json;
using Matinee.Build;

namespace Matinee.Build.Tests;

/// <summary>The release-notes command appends the libmpv source note to a release body without disturbing it.</summary>
public sealed class ReleaseNotesTests : IDisposable
{
    private const string Url = "https://github.com/example/none/releases/tag/deps-test";
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "matinee notes " + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Notes(string body)
    {
        var manifest = Path.Combine(_dir, "deps.json");
        File.WriteAllText(manifest, JsonSerializer.Serialize(new
        {
            repository = "example/none",
            platforms = new Dictionary<string, object> { ["win-x64"] = new { release = "deps-test", archives = Array.Empty<object>(), files = Array.Empty<object>() } },
        }));
        var bodyFile = Path.Combine(_dir, "body.md");
        var outFile = Path.Combine(_dir, "notes.md");
        File.WriteAllText(bodyFile, body, Utf8);

        ReleaseNotes.Run(bodyFile, outFile, manifest, "win-x64");
        return File.ReadAllText(outFile, Utf8);
    }

    [Fact]
    public void AppendsSourceNoteKeepingTheBodyIntact()
    {
        const string body = "## 0.5.0 (2026-11-20)\n\n### Bug fixes\n\n* seek back cancels autoplay — really\n* two\n";

        var notes = Notes(body);

        Assert.StartsWith(body.TrimEnd() + "\n\n", notes);
        Assert.Contains($"[deps-test]({Url})", notes);
        Assert.Contains("GPL-3.0-or-later", notes);
    }

    [Fact]
    public void NoteClaimsOnlyWhatTheDepsReleaseHolds()
    {
        // The deps release holds mpv's source and the build recipe, not every bundled library's exact source.
        var notes = Notes("### Features\n\n* one\n");

        Assert.DoesNotContain("its source is in", notes);
        Assert.Contains("mpv's source and the build recipe", notes);
        Assert.Contains("THIRD-PARTY-NOTICES.md", notes);
    }

    [Fact]
    public void NoteIsNotAddedTwice()
    {
        var once = Notes("### Features\n\n* one\n");

        var twice = Notes(once);

        Assert.Equal(once.TrimEnd(), twice.TrimEnd());
    }
}
