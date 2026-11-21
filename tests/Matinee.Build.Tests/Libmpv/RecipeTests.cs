using Matinee.Build.Libmpv;

namespace Matinee.Build.Tests.Libmpv;

public sealed class RecipeTests : IDisposable
{
    private readonly RecipeFixture _recipe = new();

    public void Dispose() => _recipe.Dispose();

    private RecipePackage Package(string name) => Recipe.Read(_recipe.Dir).Single(p => p.Name == name);

    [Fact]
    public void GitPackageWithBranchTag()
    {
        var p = Package("libass");
        Assert.Equal(("library", "packages/libass.cmake"), (p.Group, p.File));
        Assert.Equal("https://github.com/libass/libass.git", p.GitRepository);
        Assert.Equal("main", p.GitTag);
        Assert.True(p.Submodules);
        Assert.Null(p.Url);
    }

    [Fact]
    public void GitPackageWithoutTagAndSubmodulesOff()
    {
        var p = Package("libplacebo");
        Assert.Null(p.GitTag);
        Assert.False(p.Submodules);
    }

    [Fact]
    public void GitPackageWithFixedTag() => Assert.Equal("2.2.4", Package("zlib").GitTag);

    [Fact]
    public void UrlPackageWithSha256()
    {
        var p = Package("gmp");
        Assert.Equal("https://ftp.gnu.org/gnu/gmp/gmp-6.3.0.tar.xz", p.Url);
        Assert.Equal("SHA256=a3c2b80201b89e68616f4ad30bc66aee4927c3ce50e33929ca819d5c43538898", p.UrlHash);
        Assert.Null(p.GitRepository);
    }

    [Fact]
    public void UrlPackageWithoutHash() => Assert.Null(Package("x265").UrlHash);

    [Fact]
    public void TargetsThatFetchNothingAreSkipped() => Assert.DoesNotContain(Recipe.Read(_recipe.Dir), p => p.Name == "x265-10bit");

    [Fact]
    public void ToolchainFilesAreToolchainGroup()
    {
        var p = Package("gcc");
        Assert.Equal(("toolchain", "toolchain/gcc/gcc.cmake"), (p.Group, p.File));
        Assert.StartsWith("SHA512=", p.UrlHash);
    }
}
