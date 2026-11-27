using System.Text.RegularExpressions;
using Matinee.Build;
using Matinee.Update;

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
        // Both [Run] lines start Matinee as the user who ran setup, never elevated.
        Assert.True(Regex.Matches(iss, @"^Filename: ""\{app\}\\Matinee\.exe"";.*\brunasoriginaluser\b", RegexOptions.Multiline).Count >= 2);
        Assert.Contains("MsgBox('Pick an empty folder.'", iss);
        Assert.Contains("MsgBox('Also remove your settings and sign-in?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2)", iss);
        Assert.DoesNotContain("AppMutex=", iss); // it would stop "Restart to update" (Matinee is running then)
        // The uninstaller waits for a running Matinee or setup instead, holding its own mutex from the start.
        Assert.Contains("while CheckForMutexes(RunningMutex + ',' + SetupMutexName) do", iss);
        var uninstall = iss[iss.IndexOf("function InitializeUninstall", StringComparison.Ordinal)..];
        Assert.True(uninstall.IndexOf("CreateMutex(UninstallingMutex);", StringComparison.Ordinal) is >= 0 and var created
                    && created < uninstall.IndexOf("while CheckForMutexes", StringComparison.Ordinal),
            "InitializeUninstall must create the uninstalling mutex before it waits for Matinee");
        // Stale files are only deleted once the install has succeeded, so a rolled-back update keeps them.
        Assert.Contains("if CurStep = ssInstall then FindStaleFiles;", iss);
        Assert.Contains("if CurStep = ssPostInstall then DeleteStaleFiles;", iss);
    }

    /// <summary>The app finds its install by the uninstall entry the script's AppGuid names: the two must agree.</summary>
    [Fact]
    public void TheAppKnowsTheScriptsAppGuid()
    {
        var iss = File.ReadAllText(Path.Combine(Repo.Root, "build", "installer", "Matinee.iss"));
        var define = Regex.Match(iss, @"^#define AppGuid ""([0-9A-F-]+)""", RegexOptions.Multiline);
        Assert.True(define.Success, "no #define AppGuid in Matinee.iss");
        Assert.Equal(InstallerIdentity.AppGuid, define.Groups[1].Value);
        Assert.Contains("AppId={{{#AppGuid}}", iss);
        Assert.EndsWith("{" + InstallerIdentity.AppGuid + "}_is1", InstallerIdentity.UninstallKey);
    }

    /// <summary>The app and the script meet on three mutex names: the two must agree on each.</summary>
    [Fact]
    public void TheAppKnowsTheScriptsMutexNames()
    {
        var iss = File.ReadAllText(Path.Combine(Repo.Root, "build", "installer", "Matinee.iss"));
        Assert.Equal(InstallerIdentity.RunningMutex, CodeConstant(iss, "RunningMutex"));
        Assert.Equal(InstallerIdentity.UninstallingMutex, CodeConstant(iss, "UninstallingMutex"));
        Assert.Equal(InstallerIdentity.SetupMutex, CodeConstant(iss, "SetupMutexName"));
        var setupMutex = Regex.Match(iss, @"^SetupMutex=(.+?)\s*$", RegexOptions.Multiline);
        Assert.True(setupMutex.Success, "no SetupMutex= in [Setup]");
        Assert.Equal(InstallerIdentity.SetupMutex, setupMutex.Groups[1].Value);
    }

    private static string CodeConstant(string iss, string name)
    {
        var match = Regex.Match(iss, $@"^\s*{name} = '([^']*)';", RegexOptions.Multiline);
        Assert.True(match.Success, $"no {name} constant in Matinee.iss");
        return match.Groups[1].Value;
    }
}
