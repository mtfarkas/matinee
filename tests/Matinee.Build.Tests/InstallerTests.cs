using System.Text.RegularExpressions;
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
        Assert.True(Regex.Count(iss, @"^Filename: ""\{app\}\\Matinee\.exe"";.*\brunasoriginaluser\b", RegexOptions.Multiline) >= 2);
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

    /// <summary>A setup started while the uninstaller runs refuses, before anything else (the version check included).</summary>
    [Fact]
    public void SetupRefusesWhileTheUninstallerRuns()
    {
        var iss = File.ReadAllText(Path.Combine(Repo.Root, "build", "installer", "Matinee.iss"));
        var setup = Function(iss, "function InitializeSetup");
        var refusal = setup.IndexOf("if CheckForMutexes(UninstallingMutex) then", StringComparison.Ordinal);
        Assert.True(refusal >= 0, "InitializeSetup must refuse while the uninstalling mutex exists");
        Assert.True(refusal < setup.IndexOf("InstalledVersion", StringComparison.Ordinal), "the refusal comes first");
        var branch = setup[refusal..setup.IndexOf("Installed := InstalledVersion;", StringComparison.Ordinal)];
        Assert.Contains("Result := False;", branch);
        Assert.Contains("if not WizardSilent then", branch); // a message only when someone is there to read it
        // Only the uninstaller creates that mutex (once, in InitializeUninstall), and the app never creates it or the
        // setup's: so neither Restart to update nor install on close is ever refused by them.
        Assert.Single(Regex.Matches(iss, @"CreateMutex\(UninstallingMutex\)"));
        foreach (var source in Directory.EnumerateFiles(Path.Combine(Repo.Root, "src"), "*.cs", SearchOption.AllDirectories))
        foreach (var line in File.ReadLines(source).Where(l => l.Contains("new Mutex(", StringComparison.Ordinal)))
        {
            Assert.DoesNotContain(nameof(InstallerIdentity.UninstallingMutex), line);
            Assert.DoesNotContain(nameof(InstallerIdentity.SetupMutex), line);
        }
    }

    /// <summary>A failed ISCC run names the script it compiled, not its first argument (/Qp).</summary>
    [Fact]
    public void AFailedToolRunNamesWhatItWasGiven()
    {
        var failure = Assert.Throws<BuildFailure>(() => Processes.Exec("dotnet", ["--no-such-option"], what: "Matinee.iss"));

        Assert.StartsWith("dotnet Matinee.iss exited with ", failure.Message);
    }

    /// <summary>The stale-file step: lists read as UTF-8, entries as strict as FileList.Read, empty folders removed.</summary>
    [Fact]
    public void TheStaleFileStepReadsUtf8AndCleansUp()
    {
        var iss = File.ReadAllText(Path.Combine(Repo.Root, "build", "installer", "Matinee.iss"));
        // FileList.Write writes UTF-8 without a BOM; the script decodes the bytes as UTF-8 itself.
        Assert.Contains("Text := Utf8Decode(Raw);", iss);
        var find = Function(iss, "procedure FindStaleFiles");
        Assert.Equal(2, Regex.Count(find, @"\bLoadFileList\("));
        Assert.DoesNotContain("LoadStringsFromFile", find);
        // Any \ is refused, as FileList.Read does.
        Assert.Contains(@"(Pos('\', Line) = 0)", Function(iss, "function IsSafeEntry"));
        // Empty parents go, never the install folder itself, and RemoveDir (empty folders only), never DelTree.
        var parents = Function(iss, "procedure RemoveEmptyParents");
        Assert.Contains("(Length(Dir) > Length(App))", parents);
        Assert.Contains("IsEmptyDir(Dir)", parents);
        Assert.Contains("RemoveDir(Dir)", parents);
        Assert.DoesNotContain("DelTree", parents);
        Assert.Contains("RemoveEmptyParents(StaleFiles[I], App);", Function(iss, "procedure DeleteStaleFiles"));
    }

    /// <summary>The script's text from <paramref name="header"/> to the end of that routine (the next top-level <c>end;</c>).</summary>
    private static string Function(string iss, string header)
    {
        var start = iss.IndexOf(header, StringComparison.Ordinal);
        Assert.True(start >= 0, $"no {header} in Matinee.iss");
        var end = Regex.Match(iss[start..], @"^end;", RegexOptions.Multiline);
        Assert.True(end.Success, $"{header} has no end");
        return iss.Substring(start, end.Index + end.Length);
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

    /// <summary>The app reads setup's "Check for updates automatically" choice from the registry value the script writes
    /// when the box is unticked (and deletes when it is ticked): the two must agree on where.</summary>
    [Fact]
    public void TheAppKnowsWhereTheScriptRecordsTheUpdateCheckChoice()
    {
        var iss = File.ReadAllText(Path.Combine(Repo.Root, "build", "installer", "Matinee.iss"));
        var entries = Regex.Matches(iss, @"^Root: HKA; Subkey: ""([^""]+)""; ValueType: (\w+); ValueName: ""([^""]+)"";.*Tasks: ([\w ]+);",
            RegexOptions.Multiline);
        Assert.Equal(2, entries.Count);
        Assert.All(entries, e =>
        {
            Assert.Equal(InstallerIdentity.ChoicesKey, e.Groups[1].Value);
            Assert.Equal(InstallerIdentity.AutomaticUpdateChecksValue, e.Groups[3].Value);
        });
        Assert.Contains(entries, e => e.Groups[2].Value == "dword" && e.Groups[4].Value == "not updatecheck" && e.Value.Contains("ValueData: 0;"));
        Assert.Contains(entries, e => e.Groups[2].Value == "none" && e.Groups[4].Value == "updatecheck");
        Assert.Matches(@"(?m)^Name: ""updatecheck""; Description: ""Check for updates automatically""\s*$", iss); // ticked by default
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
