using Matinee.Build.Libmpv;

namespace Matinee.Build.Tests.Libmpv;

public sealed class PinCommandTests : IDisposable
{
    private const string RecipeCommit = "1111111111111111111111111111111111111111";
    private const string Main = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string Head = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string Tag = "cccccccccccccccccccccccccccccccccccccccc";
    private const string X265Hash = "dddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd";
    private const string GccHash = "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee";

    private readonly RecipeFixture _recipe = new();
    private readonly string _out;
    private readonly FakeGit _git = new();
    private readonly FakeHttp _http = new();

    public PinCommandTests()
    {
        _out = Path.Combine(_recipe.Dir, "out", "pins.json");
        _git.Refs[("https://github.com/libass/libass.git", "main")] = Main;
        _git.Refs[("https://github.com/haasn/libplacebo.git", "HEAD")] = Head;
        _git.Refs[("https://github.com/zlib-ng/zlib-ng.git", "2.2.4")] = Tag;
        _git.WithSubmodules.Add(("https://github.com/libass/libass.git", Main));
        _git.WithSubmodules.Add(("https://github.com/haasn/libplacebo.git", Head));
        _http.Hashes["https://example.org/x265.tar.gz"] = X265Hash;
        _http.Hashes["https://ftp.gnu.org/gnu/gcc/gcc-14.4.0/gcc-14.4.0.tar.xz"] = GccHash;
    }

    public void Dispose() => _recipe.Dispose();

    private Pins Run(DateTimeOffset? asOf = null)
    {
        PinCommand.Run(_recipe.Dir, RecipeCommit, _out, _git, _http, TextWriter.Null, asOf);
        return Pins.Load(_out);
    }

    [Fact]
    public void Pins_AsOfResolvesEachRefAtThatDate()
    {
        var date = new DateTimeOffset(2026, 11, 11, 0, 0, 0, TimeSpan.Zero);
        const string OldMain = "1234567890123456789012345678901234567890";
        _git.AsOf[("https://github.com/libass/libass.git", "main", date)] = OldMain;
        _git.AsOf[("https://github.com/haasn/libplacebo.git", "HEAD", date)] = Head;
        _git.AsOf[("https://github.com/zlib-ng/zlib-ng.git", "2.2.4", date)] = Tag;

        var pins = Run(date);

        Assert.Equal(OldMain, pins.Packages["libass"].Commit);
        Assert.Equal("main", pins.Packages["libass"].Tag);
        Assert.Equal("2026-11-11T00:00:00+00:00", pins.Recipe.AsOf);
    }

    [Fact]
    public void Pins_WithoutAsOfRecordNone() => Assert.Null(Run().Recipe.AsOf);

    [Fact]
    public void Pins_BranchResolvedToCommit()
    {
        var pins = Run();
        var libass = pins.Packages["libass"];
        Assert.Equal(("git", "https://github.com/libass/libass.git", "main", Main), (libass.Type, libass.Url, libass.Tag, libass.Commit));
        Assert.True(libass.Submodules);
        Assert.Equal(("https://github.com/shinchiro/mpv-winbuild-cmake", RecipeCommit), (pins.Recipe.Repository, pins.Recipe.Commit));
    }

    [Fact]
    public void Pins_DefaultBranchAndSubmodulesTheRecipeTurnsOff()
    {
        var placebo = Run().Packages["libplacebo"];
        Assert.Equal((null, Head), (placebo.Tag, placebo.Commit));
        Assert.False(placebo.Submodules); // the repo has submodules, but the recipe sets GIT_SUBMODULES ""
    }

    [Fact]
    public void Pins_UrlWithoutHashIsHashed()
    {
        var x265 = Run().Packages["x265"];
        Assert.Equal(("archive", "https://example.org/x265.tar.gz", X265Hash), (x265.Type, x265.Url, x265.Sha256));
    }

    [Fact]
    public void Pins_UrlWithSha256KeepsIt()
    {
        Assert.Equal("a3c2b80201b89e68616f4ad30bc66aee4927c3ce50e33929ca819d5c43538898", Run().Packages["gmp"].Sha256);
        Assert.DoesNotContain("https://ftp.gnu.org/gnu/gmp/gmp-6.3.0.tar.xz", _http.Requested);
    }

    [Fact]
    public void Pins_OtherHashKindsAreReplacedBySha256()
    {
        var gcc = Run().Packages["gcc"];
        Assert.Equal(("toolchain", GccHash), (gcc.Group, gcc.Sha256));
    }

    [Fact]
    public void Pins_OutputIsSortedAndStable()
    {
        Run();
        var first = File.ReadAllBytes(_out);
        Run();
        Assert.Equal(first, File.ReadAllBytes(_out));
        var names = Pins.Load(_out).Packages.Keys.ToList();
        Assert.Equal(names.Order(StringComparer.Ordinal), names);
    }

    [Fact]
    public void Pins_UnresolvableRefFails()
    {
        _git.Refs.Remove(("https://github.com/libass/libass.git", "main"));
        var failure = Assert.Throws<BuildFailure>(() => Run());
        Assert.Contains("libass", failure.Message);
    }

    [Fact]
    public void Pins_DuplicateTargetNameFails()
    {
        _recipe.Write("packages/libass2.cmake", "ExternalProject_Add(libass\n    URL https://example.org/x265.tar.gz\n)");
        Assert.Contains("libass", Assert.Throws<BuildFailure>(() => Run()).Message);
    }

    private sealed class FakeGit : IGitRemote
    {
        public Dictionary<(string Repo, string Ref), string> Refs { get; } = [];
        public HashSet<(string Repo, string Commit)> WithSubmodules { get; } = [];
        public Dictionary<(string Repo, string Ref, DateTimeOffset AsOf), string> AsOf { get; } = [];
        public string? ResolveCommit(string repo, string gitRef) => Refs.GetValueOrDefault((repo, gitRef));
        public string? ResolveCommitAsOf(string repo, string gitRef, DateTimeOffset asOf) => AsOf.GetValueOrDefault((repo, gitRef, asOf));
        public bool HasSubmodules(string repo, string commit) => WithSubmodules.Contains((repo, commit));
    }

    private sealed class FakeHttp : IDownloader
    {
        public Dictionary<string, string> Hashes { get; } = [];
        public List<string> Requested { get; } = [];
        public Task<string> Sha256Async(string url)
        {
            Requested.Add(url);
            return Task.FromResult(Hashes[url]);
        }
    }
}
