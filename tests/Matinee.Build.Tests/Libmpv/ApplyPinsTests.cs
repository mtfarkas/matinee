using Matinee.Build.Libmpv;

namespace Matinee.Build.Tests.Libmpv;

public sealed class ApplyPinsTests : IDisposable
{
    private const string RecipeCommit = "1111111111111111111111111111111111111111";
    private const string AssCommit = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string PlaceboCommit = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string ZlibCommit = "cccccccccccccccccccccccccccccccccccccccc";
    private const string X265Hash = "dddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddddd";
    private const string GccHash = "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee";
    private const string GmpHash = "a3c2b80201b89e68616f4ad30bc66aee4927c3ce50e33929ca819d5c43538898";

    private readonly RecipeFixture _recipe = new();
    private readonly string _pinsFile;
    private readonly Pins _pins;

    public ApplyPinsTests()
    {
        _pinsFile = Path.Combine(_recipe.Dir, "pins.json");
        _pins = new Pins
        {
            Recipe = new RecipePin { Repository = PinCommand.RecipeRepository, Commit = RecipeCommit },
            Packages = new(StringComparer.Ordinal)
            {
                ["libass"] = Git("https://github.com/libass/libass.git", AssCommit, "main"),
                ["libplacebo"] = Git("https://github.com/haasn/libplacebo.git", PlaceboCommit, null),
                ["zlib"] = Git("https://github.com/zlib-ng/zlib-ng.git", ZlibCommit, "2.2.4"),
                ["gmp"] = Archive("https://ftp.gnu.org/gnu/gmp/gmp-6.3.0.tar.xz", GmpHash),
                ["x265"] = Archive("https://example.org/x265.tar.gz", X265Hash),
                ["gcc"] = new PackagePin { Group = "toolchain", Type = PackagePin.Archive, Url = "https://ftp.gnu.org/gnu/gcc/gcc-14.4.0/gcc-14.4.0.tar.xz", Sha256 = GccHash },
            },
        };
        _pins.Save(_pinsFile);
    }

    public void Dispose() => _recipe.Dispose();

    private static PackagePin Git(string url, string commit, string? tag) =>
        new() { Group = "library", Type = PackagePin.Git, Url = url, Commit = commit, Tag = tag };

    private static PackagePin Archive(string url, string sha256) =>
        new() { Group = "library", Type = PackagePin.Archive, Url = url, Sha256 = sha256 };

    private void Apply() => ApplyPins.Run(_recipe.Dir, RecipeCommit, _pinsFile, TextWriter.Null);

    [Fact]
    public void ApplyPins_GitPackageUsesCommitNotBranch()
    {
        Apply();
        var text = _recipe.Read("packages/libass.cmake");
        Assert.Contains($"GIT_TAG {AssCommit}", text);
        Assert.DoesNotContain("GIT_TAG main", text);
        Assert.Equal(AssCommit, Recipe.Read(_recipe.Dir).Single(p => p.Name == "libass").GitTag);
    }

    [Fact]
    public void ApplyPins_AddsMissingGitTagAndDropsShallowClone()
    {
        Apply();
        var placebo = _recipe.Read("packages/libplacebo.cmake");
        Assert.Contains($"GIT_TAG {PlaceboCommit}", placebo);
        Assert.DoesNotContain("--depth", placebo); // a shallow clone can't check out an arbitrary commit
        Assert.Contains("--filter=tree:0", placebo);
    }

    [Fact]
    public void ApplyPins_RemovesRemoteNameAndReset()
    {
        // With a remote name or reset ref, shinchiro's force_rebuild_git resets the clone to that branch, off the pin.
        _recipe.Write("packages/libass.cmake", """
            ExternalProject_Add(libass
                GIT_REPOSITORY https://github.com/libass/libass.git
                SOURCE_DIR ${SOURCE_LOCATION}
                GIT_REMOTE_NAME origin
                GIT_TAG main
                GIT_RESET origin/main
            )
            """);
        Apply();
        var text = _recipe.Read("packages/libass.cmake");
        Assert.DoesNotContain("GIT_REMOTE_NAME", text);
        Assert.DoesNotContain("GIT_RESET", text);
        Assert.Contains($"GIT_TAG {AssCommit}", text);
    }

    [Fact]
    public void ApplyPins_SetsUrlHash()
    {
        Apply();
        Assert.Contains($"URL_HASH SHA256={X265Hash}", _recipe.Read("packages/x265.cmake"));
        var gcc = _recipe.Read("toolchain/gcc/gcc.cmake");
        Assert.Contains($"URL_HASH SHA256={GccHash}", gcc);
        Assert.DoesNotContain("SHA512", gcc);
    }

    [Fact]
    public void ApplyPins_FailsOnPackageMissingFromPins()
    {
        _pins.Packages.Remove("zlib");
        _pins.Save(_pinsFile);
        Assert.Contains("zlib", Assert.Throws<BuildFailure>(Apply).Message);
    }

    [Fact]
    public void ApplyPins_FailsOnPinOfTheWrongType()
    {
        _pins.Packages["zlib"] = Archive("https://example.org/zlib.tar.gz", X265Hash);
        _pins.Save(_pinsFile);
        Assert.Contains("zlib", Assert.Throws<BuildFailure>(Apply).Message);
    }

    [Theory]
    [InlineData("    COMMAND bash -c \"curl -sL https://example.org/x | tar x\"")]
    [InlineData("    COMMAND ${EXEC} wget -O <BINARY_DIR>/Windows.winmd https://github.com/x/raw/master/a.winmd")]
    [InlineData("    COMMAND git clone https://example.org/x.git")]
    [InlineData("file(DOWNLOAD https://example.org/x.tar.gz x.tar.gz)")]
    public void ApplyPins_FailsOnUnpinnedFetch(string line)
    {
        _recipe.Write("toolchain/extra.cmake", $"ExternalProject_Add(extra\n    DOWNLOAD_COMMAND \"\"\n{line}\n)");
        var failure = Assert.Throws<BuildFailure>(Apply);
        Assert.Contains("toolchain/extra.cmake:3", failure.Message);
    }

    [Fact]
    public void ApplyPins_FailsOnRecipeCommitMismatch() =>
        Assert.Throws<BuildFailure>(() => ApplyPins.Run(_recipe.Dir, "2222222222222222222222222222222222222222", _pinsFile, TextWriter.Null));

    [Fact]
    public void ApplyPins_IsIdempotent()
    {
        Apply();
        var once = Directory.GetFiles(_recipe.Dir, "*.cmake", SearchOption.AllDirectories).Order().Select(File.ReadAllText).ToList();
        Apply();
        Assert.Equal(once, Directory.GetFiles(_recipe.Dir, "*.cmake", SearchOption.AllDirectories).Order().Select(File.ReadAllText).ToList());
    }
}
