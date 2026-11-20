using System.Security.Cryptography;
using Matinee.Update;

namespace Matinee.Updater.Tests;

public sealed class SetupFlowTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "matinee-sf-" + Guid.NewGuid().ToString("N"));
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly FakeHost _fake = new();
    private readonly FakeHost _elevated = new() { IsElevated = true };

    private string Apps => Path.Combine(_root, "apps");
    private string Install => Path.Combine(Apps, "Matinee");
    // Where setup installs by default; neither "Programs" nor "Matinee" exists yet.
    private string DefaultFolder => Path.Combine(_root, "local", "Programs", "Matinee");
    private string Data => Path.Combine(_root, "data");
    private string Temp => Path.Combine(_root, "temp");
    private string SetupExe => Path.Combine(_root, "downloads", "Matinee-0.7.0-win-x64-setup.exe");

    public SetupFlowTests()
    {
        Directory.CreateDirectory(Temp);
        Directory.CreateDirectory(Data);
        Directory.CreateDirectory(Apps);
        Directory.CreateDirectory(Path.Combine(_root, "local"));
        Directory.CreateDirectory(Path.GetDirectoryName(SetupExe)!);
        TestRelease.WriteSetup(SetupExe, "0.7.0", _key);
        _fake.RealWritable = true;
        _fake.OnRunElevated = args => args.Mode switch
        {
            UpdaterMode.Swap => UpdateFlow.RunSwap(args, _elevated.Host(Temp, Data, PublicPem)),
            UpdaterMode.Rollback => UpdateFlow.RunRollback(args, _elevated.Host(Temp, Data, PublicPem)),
            _ => throw new InvalidOperationException(args.Mode.ToString()),
        };
    }

    public void Dispose()
    {
        _key.Dispose();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private string PublicPem => _key.ExportSubjectPublicKeyInfoPem();

    private UpdaterHost Host => _fake.Host(Temp, Data, PublicPem, SetupExe);

    private int Run() => SetupFlow.Run(Host, DefaultFolder);

    private static string Exe(string folder) => Path.Combine(folder, "Matinee.exe");

    private void Choose(string? folder = null, bool desktopShortcut = false) =>
        _fake.OnAskInstall = prompt => new InstallChoice(folder ?? prompt.DefaultFolder, desktopShortcut);

    private void AssertInstalled(string folder, string version = "0.7.0")
    {
        Assert.Equal("exe " + version, File.ReadAllText(Exe(folder)));
        Assert.Equal("new in " + version, File.ReadAllText(Path.Combine(folder, "lib", "b.dll")));
        Assert.Equal(FolderKind.Matinee, InstallFolder.Inspect(folder));
    }

    private void AssertWorkspaceGone() => Assert.Empty(Directory.GetFileSystemEntries(Temp));

    [Fact]
    public void RefusesWhenElevated()
    {
        _fake.IsElevated = true;

        var code = Run();

        Assert.Equal(1, code);
        Assert.Equal("Run setup normally. It asks for admin rights itself if the folder needs them.",
            Assert.Single(_fake.Errors).Text);
        Assert.Empty(_fake.Prompts);
        Assert.False(Directory.Exists(DefaultFolder));
    }

    [Fact]
    public void WithoutAPayloadSaysToRunMatinee()
    {
        var plain = Path.Combine(_root, "Matinee.Updater.exe");
        File.WriteAllText(plain, "just the updater");

        var code = SetupFlow.Run(_fake.Host(Temp, Data, PublicPem, plain), DefaultFolder);

        Assert.Equal(1, code);
        Assert.Equal("Run Matinee to update it.", Assert.Single(_fake.Errors).Text);
        Assert.Empty(_fake.Prompts);
    }

    [Fact]
    public void FreshInstallRegistersAndOffersOpen()
    {
        Choose(desktopShortcut: true);
        _fake.OnDone = () => true;

        var code = Run();

        Assert.Equal(0, code);
        Assert.Empty(_fake.Errors);
        var prompt = Assert.Single(_fake.Prompts);
        Assert.Equal(new AppVersion(0, 7, 0), prompt.Version);
        Assert.Equal(DefaultFolder, prompt.DefaultFolder);
        Assert.Null(prompt.ExistingVersion);
        AssertInstalled(DefaultFolder);
        var registered = Assert.Single(_fake.Registrations);
        Assert.Equal(DefaultFolder, registered.Folder);
        Assert.Equal(new AppVersion(0, 7, 0), registered.Version);
        Assert.True(registered.Size > 0);
        Assert.True(registered.DesktopShortcut);
        Assert.Equal(("Matinee is installed.", "Open Matinee"), Assert.Single(_fake.Dones));
        Assert.Equal([Exe(DefaultFolder)], _fake.Started);
        Assert.Empty(_fake.ElevatedRuns);
        Assert.Equal(["Matinee"], Directory.GetFileSystemEntries(Path.GetDirectoryName(DefaultFolder)!).Select(Path.GetFileName));
        AssertWorkspaceGone();
    }

    [Fact]
    public void AMissingFolderUnderAWritableOneNeedsNoAdmin()
    {
        // Ruling 4: "Programs" doesn't exist yet, but the folder above it is writable.
        Assert.False(Directory.Exists(Path.GetDirectoryName(DefaultFolder)));
        InstallPrompt? seen = null;
        _fake.OnAskInstall = prompt =>
        {
            seen = prompt;
            return new InstallChoice(prompt.DefaultFolder, false);
        };

        Assert.Equal(0, Run());

        Assert.False(seen!.NeedsAdmin(DefaultFolder));
        Assert.Empty(_fake.ElevatedRuns);
        AssertInstalled(DefaultFolder);
    }

    [Fact]
    public void CloseKeepsMatineeClosed()
    {
        Choose();

        Assert.Equal(0, Run());

        Assert.Single(_fake.Dones);
        Assert.Empty(_fake.Started);
    }

    [Fact]
    public void CancelChangesNothing()
    {
        var code = Run();

        Assert.Equal(2, code);
        Assert.Single(_fake.Prompts);
        Assert.False(Directory.Exists(Path.GetDirectoryName(DefaultFolder)));
        Assert.Empty(_fake.Registrations);
        Assert.Empty(_fake.Errors);
        AssertWorkspaceGone();
    }

    [Fact]
    public void RegisteredOlderInstallIsUpdatedInPlace()
    {
        TestRelease.MakeInstall(Install, "0.6.1");
        _fake.Registered = new RegisteredInstall(Install, new AppVersion(0, 6, 1));
        Choose();

        var code = Run();

        Assert.Equal(0, code);
        Assert.Empty(_fake.Errors);
        var prompt = Assert.Single(_fake.Prompts);
        Assert.Equal(Install, prompt.DefaultFolder);
        Assert.Equal(new AppVersion(0, 6, 1), prompt.ExistingVersion);
        AssertInstalled(Install);
        Assert.Equal(["Matinee"], Directory.GetFileSystemEntries(Apps).Select(Path.GetFileName));
        // The registered install keeps its entry and shortcuts; only the version changes, as in update mode.
        Assert.Equal([(Install, new AppVersion(0, 7, 0))], _fake.VersionUpdates);
        Assert.Empty(_fake.Registrations);
        AssertWorkspaceGone();
    }

    [Fact]
    public void SetupStaysOutWhileAnUpdateOfTheFolderRuns()
    {
        TestRelease.MakeInstall(Install, "0.6.1");
        _fake.Registered = new RegisteredInstall(Install, new AppVersion(0, 6, 1));
        Choose();
        using var running = new LockHolder(Install);

        var code = Run();

        Assert.Equal(2, code);
        var error = Assert.Single(_fake.Errors).Text;
        Assert.Contains("already being updated", error);
        Assert.Equal("exe 0.6.1", File.ReadAllText(Path.Combine(Install, "Matinee.exe")));
        Assert.Equal(["Matinee"], Directory.GetFileSystemEntries(Apps).Select(Path.GetFileName));
        Assert.Empty(_fake.VersionUpdates);
        Assert.Empty(_fake.Registrations);
        Assert.Empty(_fake.Started);
    }

    [Fact]
    public void SetupHoldsTheLockWhileItUpdatesAndReleasesItAfter()
    {
        TestRelease.MakeInstall(Install, "0.6.1");
        _fake.Registered = new RegisteredInstall(Install, new AppVersion(0, 6, 1));
        Choose();
        var heldWhileDone = false;
        _fake.OnDone = () =>
        {
            heldWhileDone = UpdateLock.IsHeld(Install);
            return false;
        };

        var code = Run();

        Assert.Equal(0, code);
        Assert.True(heldWhileDone);
        Assert.False(UpdateLock.IsHeld(Install));
    }

    [Fact]
    public void ARegisteredInstallSharingItsFolderIsNotUpdated()
    {
        TestRelease.MakeInstall(Install, "0.6.1");
        File.WriteAllText(Path.Combine(Install, "notes.txt"), "mine");
        _fake.Registered = new RegisteredInstall(Install, new AppVersion(0, 6, 1));
        Choose();

        var code = Run();

        Assert.Equal(1, code);
        Assert.Equal($"Matinee 0.6.1 is installed in {Install}, but that folder also holds other files. "
            + "Move Matinee into a folder of its own to update it.", Assert.Single(_fake.Errors).Text);
        Assert.Equal("exe 0.6.1", File.ReadAllText(Exe(Install)));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(Install, "notes.txt")));
        Assert.Empty(_fake.VersionUpdates);
        AssertWorkspaceGone();
    }

    [Fact]
    public void OpenAfterAnUpdateStartsTheNewVersionThenDeletesTheOldOne()
    {
        TestRelease.MakeInstall(Install, "0.6.1");
        _fake.Registered = new RegisteredInstall(Install, new AppVersion(0, 6, 1));
        Choose();
        _fake.OnDone = () => true;

        Assert.Equal(0, Run());

        Assert.Equal([Exe(Install)], _fake.Started);
        AssertInstalled(Install);
        Assert.Equal(["Matinee"], Directory.GetFileSystemEntries(Apps).Select(Path.GetFileName));
        Assert.Single(_fake.VersionUpdates);
        Assert.Empty(_fake.Errors);
    }

    [Fact]
    public void AFailedStartAfterSetupUpdatesAnInstallRollsBack()
    {
        TestRelease.MakeInstall(Install, "0.6.1");
        _fake.Registered = new RegisteredInstall(Install, new AppVersion(0, 6, 1));
        Choose();
        _fake.OnDone = () => true;
        _fake.Launches.Enqueue(LaunchOutcome.Failed);

        var code = Run();

        Assert.Equal(1, code);
        Assert.Equal("Matinee 0.7.0 didn't start, so the previous version was put back.", Assert.Single(_fake.Errors).Text);
        Assert.Equal("exe 0.6.1", File.ReadAllText(Exe(Install)));
        Assert.False(File.Exists(Path.Combine(Install, "lib", "b.dll")));
        Assert.Equal([Exe(Install), Exe(Install)], _fake.Started);
        Assert.Empty(_fake.VersionUpdates);
        Assert.Empty(_fake.Registrations);
    }

    [Fact]
    public void AFailedStartAfterAnElevatedSetupUpdateRollsBackElevated()
    {
        TestRelease.MakeInstall(Install, "0.6.1");
        _fake.Registered = new RegisteredInstall(Install, new AppVersion(0, 6, 1));
        _fake.RealWritable = false;
        _fake.Writable = false;
        Choose();
        _fake.OnDone = () => true;
        _fake.Launches.Enqueue(LaunchOutcome.Failed);

        var code = Run();

        Assert.Equal(1, code);
        Assert.Equal([UpdaterMode.Swap, UpdaterMode.Rollback], _fake.ElevatedRuns.Select(r => r.Mode));
        Assert.Equal(Path.Combine(Apps, "Matinee.old-0.6.1"), _fake.ElevatedRuns[1].OldFolder);
        Assert.Equal("exe 0.6.1", File.ReadAllText(Exe(Install)));
        Assert.Contains("previous version was put back", Assert.Single(_fake.Errors).Text);
        Assert.Empty(_fake.VersionUpdates);
    }

    [Fact]
    public void AFreshInstallThatDoesNotStartSaysSo()
    {
        Choose();
        _fake.OnDone = () => true;
        _fake.Launches.Enqueue(LaunchOutcome.Failed);

        var code = Run();

        Assert.Equal(1, code);
        Assert.Equal($"Matinee is installed in {DefaultFolder}, but it didn't start.", Assert.Single(_fake.Errors).Text);
        AssertInstalled(DefaultFolder);
        Assert.Single(_fake.Registrations);
    }

    [Fact]
    public void TheUpdatePageKeepsTheRegisteredFolder()
    {
        TestRelease.MakeInstall(Install, "0.6.1");
        _fake.Registered = new RegisteredInstall(Install, new AppVersion(0, 6, 1));
        var elsewhere = Path.Combine(Apps, "Elsewhere");
        Choose(elsewhere);

        var code = Run();

        Assert.Equal(2, code);
        Assert.NotNull(Assert.Single(_fake.Prompts).ExistingVersion);
        Assert.Equal($"Matinee is installed in {Install}, so setup updates it there.", Assert.Single(_fake.Errors).Text);
        Assert.False(Directory.Exists(elsewhere));
        Assert.Equal("exe 0.6.1", File.ReadAllText(Exe(Install)));
        Assert.Empty(_fake.Registrations);
        Assert.Empty(_fake.VersionUpdates);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFolderThatOnlySharesTheNameSurvivesAFreshInstall(bool elevated)
    {
        // Installing into ...\Programs\Matinee must not delete ...\Programs\Matinee.old-laptop.
        var mine = Path.Combine(Path.GetDirectoryName(DefaultFolder)!, "Matinee.old-laptop");
        Directory.CreateDirectory(mine);
        File.WriteAllText(Path.Combine(mine, "notes.txt"), "mine");
        if (elevated)
        {
            _fake.RealWritable = false;
            _fake.Writable = false;
        }
        Choose();
        _fake.OnDone = () => true;

        Assert.Equal(0, Run());

        AssertInstalled(DefaultFolder);
        Assert.Equal(elevated ? 1 : 0, _fake.ElevatedRuns.Count);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(mine, "notes.txt")));
    }

    [Fact]
    public void RegisteredUpdateWaitsForMatineeToClose()
    {
        TestRelease.MakeInstall(Install, "0.6.1");
        _fake.Registered = new RegisteredInstall(Install, new AppVersion(0, 6, 1));
        _fake.Running.Add(77);
        Choose();

        var code = Run();

        Assert.Equal(2, code);
        Assert.Equal(["Close the other Matinee windows to finish updating."], _fake.Retries);
        Assert.Equal("exe 0.6.1", File.ReadAllText(Exe(Install)));
        Assert.Empty(_fake.Registrations);
    }

    [Theory]
    [InlineData("0.7.0")]
    [InlineData("0.8.0")]
    public void RegisteredSameVersionOffersOpenOnly(string installed)
    {
        TestRelease.MakeInstall(Install, installed);
        _fake.Registered = new RegisteredInstall(Install, TestRelease.Parse(installed));
        _fake.OnDone = () => true;

        var code = Run();

        Assert.Equal(0, code);
        Assert.Empty(_fake.Prompts);
        Assert.Equal(($"Matinee {installed} is already installed.", "Open Matinee"), Assert.Single(_fake.Dones));
        Assert.Equal([Exe(Install)], _fake.Started);
        Assert.Equal("exe " + installed, File.ReadAllText(Exe(Install)));
        Assert.Empty(_fake.Registrations);
        Assert.Empty(_fake.Errors);
    }

    [Fact]
    public void ARegisteredFolderThatIsGoneOffersAFreshInstall()
    {
        _fake.Registered = new RegisteredInstall(Install, new AppVersion(0, 6, 1));
        Choose();

        Assert.Equal(0, Run());

        var prompt = Assert.Single(_fake.Prompts);
        Assert.Equal(DefaultFolder, prompt.DefaultFolder);
        Assert.Null(prompt.ExistingVersion);
        AssertInstalled(DefaultFolder);
    }

    [Fact]
    public void NonEmptyForeignFolderIsRefused()
    {
        var foreign = Path.Combine(Apps, "Stuff");
        Directory.CreateDirectory(foreign);
        File.WriteAllText(Path.Combine(foreign, "notes.txt"), "mine");
        var mixed = Path.Combine(Apps, "Mixed");
        TestRelease.MakeInstall(mixed, "0.6.1");
        File.WriteAllText(Path.Combine(mixed, "notes.txt"), "mine");
        var empty = Path.Combine(Apps, "Empty");
        Directory.CreateDirectory(empty);
        TestRelease.MakeInstall(Install, "0.6.1");
        InstallPrompt? seen = null;
        _fake.OnAskInstall = prompt =>
        {
            seen = prompt;
            return new InstallChoice(foreign, false);
        };

        var code = Run();

        Assert.Equal("Pick an empty folder.", seen!.ValidateFolder(foreign));
        Assert.Equal("Pick an empty folder.", seen.ValidateFolder(mixed));
        Assert.Equal("Pick an empty folder.", seen.ValidateFolder(Path.Combine(foreign, "notes.txt")));
        Assert.Null(seen.ValidateFolder(empty));
        Assert.Null(seen.ValidateFolder(Path.Combine(Apps, "New")));
        Assert.Null(seen.ValidateFolder(Install));
        // Chosen anyway (the page should not let it through): refused, nothing touched.
        Assert.Equal(1, code);
        Assert.Equal("Pick an empty folder.", Assert.Single(_fake.Errors).Text);
        Assert.Equal(["notes.txt"], Directory.GetFileSystemEntries(foreign).Select(Path.GetFileName));
        Assert.Empty(_fake.Registrations);
        AssertWorkspaceGone();
    }

    [Fact]
    public void UnregisteredMatineeFolderIsAdopted()
    {
        TestRelease.MakeInstall(Install, "0.6.1");
        Choose(Install);

        var code = Run();

        Assert.Equal(0, code);
        Assert.Empty(_fake.Errors);
        Assert.Null(Assert.Single(_fake.Prompts).ExistingVersion);
        AssertInstalled(Install);
        Assert.Equal(["Matinee"], Directory.GetFileSystemEntries(Apps).Select(Path.GetFileName));
        Assert.Equal(Install, Assert.Single(_fake.Registrations).Folder);
    }

    [Fact]
    public void UnregisteredSameVersionFolderIsRegisteredAsItIs()
    {
        TestRelease.MakeInstall(Install, "0.7.0");
        var before = File.GetLastWriteTimeUtc(Exe(Install));
        Choose(Install);

        Assert.Equal(0, Run());

        Assert.Empty(_fake.Errors);
        Assert.False(File.Exists(Path.Combine(Install, "lib", "b.dll")));
        Assert.Equal(before, File.GetLastWriteTimeUtc(Exe(Install)));
        var registered = Assert.Single(_fake.Registrations);
        Assert.Equal((Install, new AppVersion(0, 7, 0)), (registered.Folder, registered.Version));
        Assert.Single(_fake.Dones);
    }

    [Fact]
    public void TamperedPayloadIsRefusedBeforeAnyPrompt()
    {
        TestRelease.WriteSetup(SetupExe, "0.7.0", _key, tamper: true);

        var code = Run();

        Assert.Equal(1, code);
        Assert.Contains("didn't pass its check", Assert.Single(_fake.Errors).Text);
        Assert.Empty(_fake.Prompts);
        Assert.Empty(_fake.Registrations);
        AssertWorkspaceGone();
    }

    [Fact]
    public void AFolderThatNeedsAdminGoesThroughTheElevatedSwap()
    {
        _fake.RealWritable = false;
        _fake.Writable = false;
        Choose(desktopShortcut: true);

        var code = Run();

        Assert.Equal(0, code);
        Assert.Empty(_fake.Errors);
        Assert.Empty(_elevated.Errors);
        Assert.True(Assert.Single(_fake.Prompts).NeedsAdmin(DefaultFolder));
        var run = Assert.Single(_fake.ElevatedRuns);
        Assert.Equal(UpdaterMode.Swap, run.Mode);
        Assert.Equal(DefaultFolder, run.Install);
        Assert.True(InstallFolder.IsUnderTemp(run.Package!, Temp));
        Assert.True(InstallFolder.IsUnderTemp(run.Manifest!, Temp));
        Assert.True(InstallFolder.IsUnderTemp(run.Signature!, Temp));
        AssertInstalled(DefaultFolder);
        Assert.Equal(DefaultFolder, Assert.Single(_fake.Registrations).Folder);
        AssertWorkspaceGone();
    }

    [Fact]
    public void DeclinedUacInstallsNothing()
    {
        _fake.RealWritable = false;
        _fake.Writable = false;
        _fake.OnRunElevated = _ => null;
        Choose();

        var code = Run();

        Assert.Equal(2, code);
        Assert.Equal("Matinee 0.7.0 wasn't installed, because admin rights weren't given.", Assert.Single(_fake.Errors).Text);
        Assert.False(Directory.Exists(DefaultFolder));
        Assert.Empty(_fake.Registrations);
        Assert.Empty(_fake.Dones);
        AssertWorkspaceGone();
    }
}
