using Matinee.Build;

namespace Matinee.Build.Tests;

/// <summary>The installer command's ISCC call, and the Inno script's decisions that an edit mustn't quietly undo.</summary>
public sealed class InstallerTests
{
    [Fact]
    public void IsccGetsTheVersionAndFolders()
    {
        var args = Installer.IsccArguments(@"C:\r\build\installer\Matinee.iss", "0.12.0", @"C:\r\artifacts\publish\Matinee", @"C:\r\artifacts", @"C:\r");
        Assert.Equal(["/Qp", "/DAppVersion=0.12.0", @"/DPublishDir=C:\r\artifacts\publish\Matinee", @"/DOutputDir=C:\r\artifacts", @"/DRepoRoot=C:\r", @"C:\r\build\installer\Matinee.iss"], args);
    }

    [Fact]
    public void AMissingIsccSaysWhereItLooked()
    {
        var failure = Assert.Throws<BuildFailure>(() => Installer.FindIscc(Path.Combine(Path.GetTempPath(), "nope", "ISCC.exe")));
        Assert.Contains("ISCC.exe", failure.Message);
    }

    [Fact]
    public void TheScriptKeepsItsDecisions() // guards against an edit quietly undoing a spec rule
    {
        var iss = File.ReadAllText(Path.Combine(Repo.Root, "build", "installer", "Matinee.iss"));
        Assert.Contains("PrivilegesRequired=lowest", iss);
        Assert.Contains("PrivilegesRequiredOverridesAllowed=dialog commandline", iss);
        Assert.Contains("InfoBeforeFile=", iss);
        Assert.DoesNotContain("LicenseFile=", iss);
        Assert.Contains("SetupIconFile=", iss);
        Assert.Contains("runasoriginaluser", iss);
    }
}
