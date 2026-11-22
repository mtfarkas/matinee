using Matinee.Update;

namespace Matinee.Updater.Tests;

public sealed class UninstallFlowTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "matinee-un-" + Guid.NewGuid().ToString("N"));
    private readonly FakeHost _fake = new();
    private readonly FakeHost _elevated = new() { IsElevated = true };
    private readonly List<string> _junctions = [];

    private string Apps => Path.Combine(_root, "apps");
    private string Install => Path.Combine(Apps, "Matinee");
    private string Data => Path.Combine(_root, "data");
    private string Temp => Path.Combine(_root, "temp");

    public UninstallFlowTests()
    {
        Directory.CreateDirectory(Temp);
        Directory.CreateDirectory(Path.Combine(Data, "settings"));
        File.WriteAllText(Path.Combine(Data, "settings", "settings.json"), "{}");
        TestRelease.MakeInstall(Install, "0.7.0");
        _fake.OnAskUninstall = () => false;
        _fake.OnRunElevated = args => args.Mode switch
        {
            UpdaterMode.RemoveFiles => UninstallFlow.RunRemoveFiles(args, _elevated.Host(Temp, Data, "")),
            _ => throw new InvalidOperationException(args.Mode.ToString()),
        };
    }

    public void Dispose()
    {
        foreach (var link in _junctions) try { Directory.Delete(link); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        try { Directory.Delete(_root, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // The temp copy of the updater, as the installed-apps entry's command ends up running it.
    private UpdaterHost Host => _fake.Host(Temp, Data, "");

    private UpdaterArgs Args => new(UpdaterMode.Uninstall, Install: Install);

    private int Run() => UninstallFlow.Run(Args, Host, Data);

    [Fact]
    public void RefusesWhenElevated()
    {
        _fake.IsElevated = true;

        var code = Run();

        Assert.Equal(1, code);
        Assert.Equal("Run setup normally. It asks for admin rights itself if the folder needs them.",
            Assert.Single(_fake.Errors).Text);
        Assert.Equal(0, _fake.UninstallQuestions);
        Assert.Equal(FolderKind.Matinee, InstallFolder.Inspect(Install));
    }

    [Fact]
    public void UninstallRemovesTheFolderTheEntryAndTheShortcuts()
    {
        var code = Run();

        Assert.Equal(0, code);
        Assert.Empty(_fake.Errors);
        Assert.False(Directory.Exists(Install));
        Assert.True(Directory.Exists(Apps));
        Assert.Equal(1, _fake.Unregistered);
        Assert.Empty(_fake.ElevatedRuns);
    }

    [Fact]
    public void UninstallDeletesOnlyListedFiles()
    {
        File.WriteAllText(Path.Combine(Install, "notes.txt"), "mine");
        Directory.CreateDirectory(Path.Combine(Install, "mine"));
        File.WriteAllText(Path.Combine(Install, "lib", "plugin.dll"), "mine too");

        var code = Run();

        Assert.Equal(0, code);
        Assert.Empty(_fake.Errors);
        Assert.Equal(["lib", "mine", "notes.txt"],
            Directory.GetFileSystemEntries(Install).Select(Path.GetFileName).Order());
        Assert.Equal(["plugin.dll"], Directory.GetFileSystemEntries(Path.Combine(Install, "lib")).Select(Path.GetFileName));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(Install, "notes.txt")));
        Assert.Equal(1, _fake.Unregistered);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UninstallKeepsDataUnlessAsked(bool removeData)
    {
        _fake.OnAskUninstall = () => removeData;

        Assert.Equal(0, Run());

        Assert.Equal(!removeData, Directory.Exists(Data));
        Assert.False(Directory.Exists(Install));
    }

    [Fact]
    public void CancelChangesNothing()
    {
        _fake.OnAskUninstall = () => null;

        var code = Run();

        Assert.Equal(2, code);
        Assert.Equal(FolderKind.Matinee, InstallFolder.Inspect(Install));
        Assert.True(File.Exists(Path.Combine(Data, "settings", "settings.json")));
        Assert.Equal(0, _fake.Unregistered);
    }

    [Fact]
    public void RunningMatineeIsClosedFirst()
    {
        _fake.Running.Add(77);

        var code = Run();

        Assert.Equal(2, code);
        Assert.Equal(["Close Matinee to uninstall it."], _fake.Retries);
        Assert.Equal(0, _fake.UninstallQuestions);
        Assert.Equal(FolderKind.Matinee, InstallFolder.Inspect(Install));
        Assert.Equal(0, _fake.Unregistered);
    }

    [Fact]
    public void RetryAfterClosingMatineeUninstalls()
    {
        _fake.Running.Add(77);
        _fake.OnAskRetry = () =>
        {
            _fake.Running.Clear();
            return true;
        };

        Assert.Equal(0, Run());

        Assert.False(Directory.Exists(Install));
    }

    [Fact]
    public void UninstallFromInsideTheFolderRelaunchesFromTemp()
    {
        var self = Path.Combine(Install, "Matinee.Updater.exe");

        var code = UninstallFlow.Run(Args, _fake.Host(Temp, Data, "", self), Data);

        Assert.Equal(0, code);
        var (exe, arguments) = Assert.Single(_fake.Spawned);
        Assert.True(InstallFolder.IsUnderTemp(exe, Temp));
        Assert.Equal("Matinee.Updater.exe", Path.GetFileName(exe));
        Assert.Equal("updater 0.7.0", File.ReadAllText(exe));
        Assert.Equal((Args with { Pid = Environment.ProcessId }).ToArgs(), arguments);
        Assert.Equal(0, _fake.UninstallQuestions);
        Assert.Equal(FolderKind.Matinee, InstallFolder.Inspect(Install));
        Assert.Equal(0, _fake.Unregistered);
    }

    [Fact]
    public void TheTempCopyWaitsForTheUpdaterThatStartedIt()
    {
        Assert.Equal(0, UninstallFlow.Run(Args with { Pid = 4242 }, Host, Data));

        Assert.Contains(4242, _fake.Waited);
        Assert.False(Directory.Exists(Install));
    }

    [Fact]
    public void AnUnwritableFolderIsEmptiedByTheElevatedHelper()
    {
        _fake.Writable = false;

        var code = Run();

        Assert.Equal(0, code);
        var run = Assert.Single(_fake.ElevatedRuns);
        Assert.Equal(UpdaterMode.RemoveFiles, run.Mode);
        Assert.Equal(Install, run.Install);
        Assert.False(Directory.Exists(Install));
        Assert.Equal(1, _fake.Unregistered);
        Assert.Empty(_elevated.Errors);
    }

    /// <summary>What earlier updates left beside the install: a previous version, a new one that didn't start, and someone else's folder.</summary>
    private void MakeLeftovers()
    {
        TestRelease.MakeInstall(Install + ".old-0.6.1", "0.6.1");
        TestRelease.MakeInstall(Install + ".failed", "0.6.9");
        Directory.CreateDirectory(Install + ".old-notes");
        File.WriteAllText(Path.Combine(Install + ".old-notes", "notes.txt"), "mine");
    }

    [Fact]
    public void UninstallRemovesLeftoversOfEarlierUpdates()
    {
        MakeLeftovers();

        Assert.Equal(0, Run());

        Assert.Equal(["Matinee.old-notes"], Directory.GetFileSystemEntries(Apps).Select(Path.GetFileName));
    }

    [Fact]
    public void TheElevatedHelperRemovesLeftoversOfEarlierUpdates()
    {
        MakeLeftovers();
        _fake.Writable = false;

        Assert.Equal(0, Run());

        Assert.Equal(UpdaterMode.RemoveFiles, Assert.Single(_fake.ElevatedRuns).Mode);
        Assert.Equal(["Matinee.old-notes"], Directory.GetFileSystemEntries(Apps).Select(Path.GetFileName));
    }

    [Fact]
    public void DeclinedUacUninstallsNothing()
    {
        _fake.Writable = false;
        _fake.OnRunElevated = _ => null;
        _fake.OnAskUninstall = () => true;

        var code = Run();

        Assert.Equal(2, code);
        Assert.Equal("Matinee wasn't uninstalled, because admin rights weren't given.", Assert.Single(_fake.Errors).Text);
        Assert.Equal(FolderKind.Matinee, InstallFolder.Inspect(Install));
        Assert.True(Directory.Exists(Data));
        Assert.Equal(0, _fake.Unregistered);
    }

    [Fact]
    public void AFolderWithoutAFileListKeepsItsFiles()
    {
        File.Delete(Path.Combine(Install, FileList.Name));

        var code = Run();

        Assert.Equal(1, code);
        Assert.Contains(Install, Assert.Single(_fake.Errors).Text);
        Assert.True(File.Exists(Path.Combine(Install, "Matinee.exe")));
        Assert.Equal(0, _fake.Unregistered);
    }

    [Fact]
    public void AFolderThatIsAlreadyGoneIsStillUnregistered()
    {
        Directory.Delete(Install, true);

        Assert.Equal(0, Run());

        Assert.Empty(_fake.Errors);
        Assert.Equal(1, _fake.Unregistered);
    }

    [Fact]
    public void RemoveFilesRefusesWhenNotElevated()
    {
        var code = UninstallFlow.RunRemoveFiles(new UpdaterArgs(UpdaterMode.RemoveFiles, Install: Install), Host);

        Assert.Equal(1, code);
        Assert.Single(_fake.Errors);
        Assert.Equal(FolderKind.Matinee, InstallFolder.Inspect(Install));
    }

    /// <summary>
    /// Item 14: a subfolder swapped for a junction after the link check (the race a same-user program could win
    /// against the elevated helper) must not redirect the delete out of the install folder.
    /// </summary>
    [Trait("Job", "Windows")]
    [Fact]
    public void ASubfolderSwappedForAJunctionAfterTheCheckDoesNotRedirectTheDelete()
    {
        if (!OperatingSystem.IsWindows()) return;
        var outside = Path.Combine(_root, "victim");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "a.dll"), "not Matinee's");
        var list = InstallFolder.ReadList(Install)!;
        var lib = Path.Combine(Install, "lib");

        var problem = UninstallFlow.RemoveListed(Install, list, afterCheck: path =>
        {
            if (!path.EndsWith("a.dll", StringComparison.OrdinalIgnoreCase)) return;
            Directory.Move(lib, lib + "-moved");
            MakeJunction(lib, outside);
        });

        Assert.True(File.Exists(Path.Combine(outside, "a.dll")));
        Assert.Equal("not Matinee's", File.ReadAllText(Path.Combine(outside, "a.dll")));
        Assert.Null(problem); // skipped like a file behind a link, not reported as left
    }

    [Trait("Job", "Windows")]
    [Fact]
    public void ALinkedSubfolderIsNotDeletedThrough()
    {
        if (!OperatingSystem.IsWindows()) return;
        var outside = Path.Combine(_root, "victim");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "a.dll"), "not Matinee's");
        var lib = Path.Combine(Install, "lib");
        Directory.Delete(lib, true);
        MakeJunction(lib, outside);

        UninstallFlow.RemoveListed(Install, InstallFolder.ReadList(Install)!);

        Assert.True(File.Exists(Path.Combine(outside, "a.dll")));
    }

    [Fact]
    public void RemoveListedDeletesReadOnlyFiles()
    {
        var dll = Path.Combine(Install, "lib", "a.dll");
        File.SetAttributes(dll, FileAttributes.ReadOnly);

        Assert.Null(UninstallFlow.RemoveListed(Install, InstallFolder.ReadList(Install)!));

        Assert.False(Directory.Exists(Install));
    }

    /// <summary>A file another program holds open (sharing delete, as a scanner does) is gone at once, so its folder goes too.</summary>
    [Trait("Job", "Windows")]
    [Fact]
    public void AFileHeldOpenWithDeleteSharingDoesNotKeepItsFolder()
    {
        if (!OperatingSystem.IsWindows()) return;
        var dll = Path.Combine(Install, "lib", "a.dll");

        string? problem;
        using (new FileStream(dll, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            problem = UninstallFlow.RemoveListed(Install, InstallFolder.ReadList(Install)!);

        Assert.Null(problem);
        Assert.False(Directory.Exists(Install));
    }

    /// <summary>A directory junction (no admin rights or developer mode needed, unlike a symlink).</summary>
    private void MakeJunction(string link, string target)
    {
        using var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe")
        {
            ArgumentList = { "/c", "mklink", "/J", link, target },
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;
        mklink.StandardOutput.ReadToEnd();
        mklink.WaitForExit();
        Assert.Equal(0, mklink.ExitCode);
        _junctions.Add(link);
    }

    [Fact]
    public void RemoveFilesIsWiredInTheProgram()
    {
        var code = Program.Run(["remove-files", "--install", Install], _elevated.Host(Temp, Data, ""));

        Assert.Equal(0, code);
        Assert.False(Directory.Exists(Install));
    }
}
