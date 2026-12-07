namespace Matinee.App.Tests;

/// <summary>MATINEE_DATA_DIR moves everything Matinee keeps (sign-in, settings, caches, logs) to another folder, for a
/// throwaway instance next to the real one; unset, it's %LOCALAPPDATA%\Matinee as always.</summary>
public class AppEnvironmentTests
{
    private static readonly string LocalAppData = Path.Combine(Path.GetTempPath(), "local-app-data");

    [Fact]
    public void UnsetUsesTheMatineeFolderInLocalAppData() =>
        Assert.Equal(Path.Combine(LocalAppData, "Matinee"), AppEnvironment.ResolveDataDirectory(null, LocalAppData));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankCountsAsUnset(string value) =>
        Assert.Equal(Path.Combine(LocalAppData, "Matinee"), AppEnvironment.ResolveDataDirectory(value, LocalAppData));

    [Fact]
    public void SetUsesThatFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "screenshot-lab", "app");
        Assert.Equal(folder, AppEnvironment.ResolveDataDirectory(folder, LocalAppData));
    }

    [Fact]
    public void RelativeFolderIsMadeFull() =>
        Assert.Equal(Path.GetFullPath("lab-app"), AppEnvironment.ResolveDataDirectory("lab-app", LocalAppData));

    [Fact]
    public void VariableName() => Assert.Equal("MATINEE_DATA_DIR", AppEnvironment.DataDirectoryVariable);
}
