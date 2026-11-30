using System.Text.RegularExpressions;
using Matinee.Update;

namespace Matinee.Build.Tests;

/// <summary>Every assembly we ship says product "Matinee" at the release version (code signing checks both).</summary>
public sealed class ProductMetadataTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "matinee metadata " + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static string Version()
    {
        var props = File.ReadAllText(Repo.PathOf("Directory.Build.props"));
        return Regex.Match(props, "<Version>([^<]+)</Version>").Groups[1].Value.Trim();
    }

    // Matinee.Update is a src library this test project references: built with the shared props, it must pass.
    [Fact]
    public void OurBuiltLibraryPasses()
    {
        File.Copy(typeof(FileList).Assembly.Location, Path.Combine(_dir, "Matinee.Update.dll"));

        ProductMetadata.Check(_dir, Version());
    }

    [Fact]
    public void AnotherProductOrVersionFails()
    {
        // The build tool isn't under src, so it keeps the SDK defaults: product "Matinee.Build", version 1.0.0.
        File.Copy(typeof(ProductMetadata).Assembly.Location, Path.Combine(_dir, "Matinee.Stray.dll"));

        var failure = Assert.Throws<BuildFailure>(() => ProductMetadata.Check(_dir, Version()));
        Assert.Contains("Matinee.Stray.dll", failure.Message);
    }

    [Fact]
    public void WrongVersionFails()
    {
        File.Copy(typeof(FileList).Assembly.Location, Path.Combine(_dir, "Matinee.Update.dll"));

        Assert.Throws<BuildFailure>(() => ProductMetadata.Check(_dir, "99.0.0"));
    }
}
