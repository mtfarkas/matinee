using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Matinee.Build.Libmpv;

namespace Matinee.Build.Tests.Libmpv;

/// <summary>libmpv-sources over a build's source folder (shinchiro's SINGLE_SOURCE_LOCATION: one folder per recipe
/// file), made of real local git repositories and downloaded archives.</summary>
public sealed class CollectSourcesTests : IDisposable
{
    private const string RecipeCommit = "1111111111111111111111111111111111111111";

    private readonly RecipeFixture _recipe = new(withDefaults: false);
    private readonly string _work = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "matinee sources " + Guid.NewGuid().ToString("N"))).FullName;
    private readonly string _sources;
    private readonly string _build;
    private readonly string _patches;
    private readonly string _out;
    private readonly string _pinsFile;
    private readonly Pins _pins = new() { Recipe = new RecipePin { Repository = PinCommand.RecipeRepository, Commit = RecipeCommit } };

    public CollectSourcesTests()
    {
        _sources = Directory.CreateDirectory(Path.Combine(_work, "src")).FullName;
        _build = Directory.CreateDirectory(Path.Combine(_work, "build")).FullName;
        _patches = Directory.CreateDirectory(Path.Combine(_work, "patches")).FullName;
        _out = Path.Combine(_work, "out");
        _pinsFile = Path.Combine(_work, "pins.json");
        File.WriteAllText(Path.Combine(_patches, "0001-slim.patch"), "--- a\n+++ b\n");
    }

    public void Dispose()
    {
        _recipe.Dispose();
        foreach (var f in Directory.GetFiles(_work, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal); // git's read-only objects
        Directory.Delete(_work, recursive: true);
    }

    private void Collect()
    {
        _pins.Save(_pinsFile);
        CollectSources.Run(_sources, _build, _pinsFile, _recipe.Dir, _patches, _out, TextWriter.Null);
    }

    /// <summary>The download stamp the recipe's build leaves for a target it fetched.</summary>
    private void MarkFetched(string name)
    {
        var stamp = Directory.CreateDirectory(Path.Combine(_build, "packages", $"{name}-prefix", "src", $"{name}-stamp")).FullName;
        File.WriteAllText(Path.Combine(stamp, $"{name}-download"), "");
    }

    /// <summary>A git package "foo" whose clone has two commits; returns the first (the pinned one).</summary>
    private string AddGitPackage(string name, bool submodule = false)
    {
        _recipe.Write($"packages/{name}.cmake", $"ExternalProject_Add({name}\n    GIT_REPOSITORY https://example.org/{name}.git\n    SOURCE_DIR ${{SOURCE_LOCATION}}\n)");
        var repo = Path.Combine(_sources, name);
        Git(_work, "init", "-q", repo);
        File.WriteAllText(Path.Combine(repo, "file.txt"), "pinned");
        Git(repo, "add", "-A");
        Git(repo, "commit", "-q", "-m", "one");
        if (submodule)
        {
            var sub = Path.Combine(_work, name + "-sub");
            Git(_work, "init", "-q", sub);
            File.WriteAllText(Path.Combine(sub, "inner.txt"), "inner");
            Git(sub, "add", "-A");
            Git(sub, "commit", "-q", "-m", "inner");
            Git(repo, "-c", "protocol.file.allow=always", "submodule", "add", "-q", sub, "third_party/sub");
            Git(repo, "commit", "-q", "-m", "submodule");
        }
        var pinned = Git(repo, "rev-parse", "HEAD").Trim();
        MarkFetched(name);
        File.WriteAllText(Path.Combine(repo, "file.txt"), "later");
        Git(repo, "commit", "-q", "-am", "two");
        _pins.Packages[name] = new PackagePin
        {
            Group = "library", Type = PackagePin.Git, Url = $"https://example.org/{name}.git", Tag = "main", Commit = pinned, Submodules = submodule,
        };
        return pinned;
    }

    private void AddArchivePackage(string name, byte[] content, string? pinnedSha256 = null)
    {
        _recipe.Write($"packages/{name}.cmake", $"ExternalProject_Add({name}\n    URL https://example.org/dl/{name}-1.0.tar.gz\n    DOWNLOAD_DIR ${{SOURCE_LOCATION}}\n)");
        Directory.CreateDirectory(Path.Combine(_sources, name));
        File.WriteAllBytes(Path.Combine(_sources, name, $"{name}-1.0.tar.gz"), content);
        MarkFetched(name);
        _pins.Packages[name] = new PackagePin
        {
            Group = "library", Type = PackagePin.Archive, Url = $"https://example.org/dl/{name}-1.0.tar.gz",
            Sha256 = pinnedSha256 ?? Convert.ToHexStringLower(SHA256.HashData(content)),
        };
    }

    private Dictionary<string, string> TarEntries(string file)
    {
        using var gz = new GZipStream(File.OpenRead(file), CompressionMode.Decompress);
        using var reader = new TarReader(gz);
        var entries = new Dictionary<string, string>();
        while (reader.GetNextEntry() is { } entry)
        {
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) || entry.DataStream is null) continue;
            using var text = new StreamReader(entry.DataStream);
            entries[entry.Name] = text.ReadToEnd();
        }
        return entries;
    }

    [Fact]
    public void Collect_GitPackageArchivedAtPinnedCommit()
    {
        var pinned = AddGitPackage("foo");
        Collect();
        var entries = TarEntries(Path.Combine(_out, $"foo-{pinned[..12]}.tar.gz"));
        Assert.Equal("pinned", entries[$"foo-{pinned[..12]}/file.txt"]);
    }

    [Fact]
    public void Collect_GitPackageIncludesSubmodules()
    {
        var pinned = AddGitPackage("bar", submodule: true);
        Collect();
        var entries = TarEntries(Path.Combine(_out, $"bar-{pinned[..12]}.tar.gz"));
        Assert.Equal("inner", entries[$"bar-{pinned[..12]}/third_party/sub/inner.txt"]);
    }

    [Fact]
    public void Collect_ArchiveCopiedAsIs()
    {
        AddArchivePackage("baz", Encoding.ASCII.GetBytes("tarball"));
        Collect();
        Assert.Equal("tarball", File.ReadAllText(Path.Combine(_out, "baz-1.0.tar.gz")));
    }

    [Fact]
    public void Collect_TarballHashMismatchFails()
    {
        AddArchivePackage("baz", Encoding.ASCII.GetBytes("tarball"), pinnedSha256: new string('0', 64));
        Assert.Contains("baz", Assert.Throws<BuildFailure>(Collect).Message);
    }

    [Fact]
    public void Collect_MissingPinnedCommitFails()
    {
        AddGitPackage("foo");
        _pins.Packages["foo"] = new PackagePin { Group = "library", Type = PackagePin.Git, Url = "https://example.org/foo.git", Commit = new string('9', 40) };
        Assert.Contains("foo", Assert.Throws<BuildFailure>(Collect).Message);
    }

    [Fact]
    public void Collect_MissingPackageInBuildFails()
    {
        AddGitPackage("foo");
        var foo = Path.Combine(_sources, "foo");
        foreach (var f in Directory.GetFiles(foo, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
        Directory.Delete(foo, recursive: true);
        Assert.Contains("foo", Assert.Throws<BuildFailure>(Collect).Message);
    }

    [Fact]
    public void Collect_SkipsLibrariesTheBuildNeverFetched()
    {
        AddArchivePackage("baz", Encoding.ASCII.GetBytes("tarball"));
        _recipe.Write("packages/unused.cmake", "ExternalProject_Add(unused\n    URL https://example.org/dl/unused-1.0.tar.gz\n)");
        _pins.Packages["unused"] = new PackagePin { Group = "library", Type = PackagePin.Archive, Url = "https://example.org/dl/unused-1.0.tar.gz", Sha256 = new string('f', 64) };
        Collect();
        Assert.False(File.Exists(Path.Combine(_out, "unused-1.0.tar.gz")));
        Assert.True(File.Exists(Path.Combine(_out, "baz-1.0.tar.gz")));
    }

    [Fact]
    public void Collect_SkipsToolchain()
    {
        _recipe.Write("toolchain/gcc/gcc.cmake", "ExternalProject_Add(gcc\n    URL https://example.org/gcc.tar.xz\n)");
        _pins.Packages["gcc"] = new PackagePin { Group = "toolchain", Type = PackagePin.Archive, Url = "https://example.org/gcc.tar.xz", Sha256 = new string('e', 64) };
        AddArchivePackage("baz", Encoding.ASCII.GetBytes("tarball"));
        Collect();
        Assert.DoesNotContain(Directory.GetFiles(_out), f => Path.GetFileName(f).StartsWith("gcc", StringComparison.Ordinal));
    }

    [Fact]
    public void Collect_WritesRecipePinsPatchesAndSha256Sums()
    {
        AddArchivePackage("baz", Encoding.ASCII.GetBytes("tarball"));
        Collect();
        var sums = File.ReadAllLines(Path.Combine(_out, "SHA256SUMS")).Select(l => l.Split("  ", 2)).ToDictionary(p => p[1], p => p[0]);
        var files = Directory.GetFiles(_out).Select(f => Path.GetFileName(f)).Where(f => f != "SHA256SUMS").Order().ToList();
        Assert.Equal(files, sums.Keys.Order().ToList());
        Assert.Contains($"recipe-{RecipeCommit[..12]}.tar.gz", files);
        Assert.Contains("pins.json", files);
        Assert.Contains("0001-slim.patch", files);
        Assert.All(files, f => Assert.Equal(sums[f], Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(_out, f))))));
        Assert.True(TarEntries(Path.Combine(_out, $"recipe-{RecipeCommit[..12]}.tar.gz")).ContainsKey($"recipe-{RecipeCommit[..12]}/packages/baz.cmake"));
    }

    private static string Git(string dir, params string[] args)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { "-c", "user.name=t", "-c", "user.email=t@example.org", "-c", "init.defaultBranch=main" }.Concat(args)) start.ArgumentList.Add(a);
        using var p = Process.Start(start)!;
        var err = p.StandardError.ReadToEndAsync();
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', args)}: {err.Result}");
        return output;
    }
}
