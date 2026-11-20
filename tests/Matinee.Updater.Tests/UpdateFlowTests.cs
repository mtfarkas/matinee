using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Matinee.Update;

namespace Matinee.Updater.Tests;

public sealed class UpdateFlowTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "matinee-uf-" + Guid.NewGuid().ToString("N"));
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly FakeHost _fake = new();
    private readonly FakeHost _elevated = new() { IsElevated = true };

    private string Apps => Path.Combine(_root, "apps");
    private string Install => Path.Combine(Apps, "Matinee");
    private string Data => Path.Combine(_root, "data");
    private string Temp => Path.Combine(_root, "temp");
    private string Exe => Path.Combine(Install, "Matinee.exe");

    public UpdateFlowTests()
    {
        Directory.CreateDirectory(Temp);
        Directory.CreateDirectory(Data);
        MakeInstall("0.6.1");
        // The elevated helper is the same updater, run with admin rights: here it runs in-process on its own host.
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

    private UpdaterHost Host => _fake.Host(Temp, Data, PublicPem);

    private void MakeInstall(string version)
    {
        if (Directory.Exists(Install)) Directory.Delete(Install, true);
        Directory.CreateDirectory(Path.Combine(Install, "lib"));
        File.WriteAllText(Exe, "exe " + version);
        File.WriteAllText(Path.Combine(Install, "lib", "a.dll"), "dll " + version);
        FileList.Build(Install, AppVersion.TryParse(version, out var v) ? v : default).Write(Path.Combine(Install, FileList.Name));
    }

    /// <summary>A signed release of <paramref name="version"/> staged in the data folder, as the app hands it over.</summary>
    private UpdaterArgs Release(string version, bool tamper = false, string? listVersion = null)
    {
        var folder = Path.Combine(Data, "updates", version);
        Directory.CreateDirectory(folder);
        var zip = Path.Combine(folder, $"Matinee-{version}-win-x64.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            Entry(archive, "Matinee/Matinee.exe", "exe " + version);
            Entry(archive, "Matinee/lib/a.dll", "dll " + version);
            Entry(archive, "Matinee/lib/b.dll", "new in " + version);
            Entry(archive, "Matinee/" + FileList.Name, $"version={listVersion ?? version}\nMatinee.exe\nlib/a.dll\nlib/b.dll\n");
        }

        var bytes = File.ReadAllBytes(zip);
        var manifest = $"{{\"schema\":1,\"version\":\"{version}\",\"tag\":\"v{version}\",\"packages\":{{\"win-x64\":"
            + $"{{\"file\":\"Matinee-{version}-win-x64.zip\",\"size\":{bytes.Length},"
            + $"\"sha256\":\"{Convert.ToHexStringLower(SHA256.HashData(bytes))}\"}}}}}}";
        var json = Encoding.UTF8.GetBytes(manifest);
        File.WriteAllBytes(Path.Combine(folder, "release.json"), json);
        File.WriteAllBytes(Path.Combine(folder, "release.json.sig"),
            _key.SignData(json, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));

        if (tamper)
        {
            bytes[bytes.Length / 2] ^= 0xFF;
            File.WriteAllBytes(zip, bytes);
        }

        return new UpdaterArgs(UpdaterMode.Update, Install: Install, Package: zip,
            Manifest: Path.Combine(folder, "release.json"), Signature: Path.Combine(folder, "release.json.sig"), Pid: 4242);
    }

    private static void Entry(ZipArchive archive, string name, string content)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open());
        writer.Write(content);
    }

    private void AssertOldVersionInPlace()
    {
        Assert.Equal("exe 0.6.1", File.ReadAllText(Exe));
        Assert.Equal("dll 0.6.1", File.ReadAllText(Path.Combine(Install, "lib", "a.dll")));
        Assert.False(File.Exists(Path.Combine(Install, "lib", "b.dll")));
    }

    private string[] Siblings() => [.. Directory.EnumerateFileSystemEntries(Apps).Select(Path.GetFileName).Order()!];

    [Fact]
    public void UpdatesAWritableFolderAndRelaunches()
    {
        var args = Release("0.7.0");

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(0, code);
        Assert.Empty(_fake.Errors);
        Assert.Equal("exe 0.7.0", File.ReadAllText(Exe));
        Assert.Equal("new in 0.7.0", File.ReadAllText(Path.Combine(Install, "lib", "b.dll")));
        Assert.Equal([Exe], _fake.Started);
        Assert.Equal(["Matinee"], Siblings());
        Assert.False(Directory.Exists(Path.Combine(Data, "updates")));
        Assert.Empty(_fake.ElevatedRuns);
    }

    [Fact]
    public void ASecondUpdateWhileTheLockIsHeldExitsQuietly()
    {
        var args = Release("0.7.0");
        using var first = new LockHolder(Install);

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(2, code);
        Assert.Empty(_fake.Errors);
        Assert.Empty(_fake.Waited);
        Assert.Empty(_fake.Started);
        Assert.Empty(_fake.ElevatedRuns);
        AssertOldVersionInPlace();
        Assert.Equal(["Matinee"], Siblings());
        Assert.True(File.Exists(args.Package));
    }

    [Fact]
    public void TheLockIsHeldForTheWholeRunAndReleasedAfter()
    {
        var args = Release("0.7.0");
        _fake.Writable = false;
        var heldDuringHelper = false;
        _fake.OnRunElevated = elevated =>
        {
            heldDuringHelper = UpdateLock.IsHeld(Install);
            return UpdateFlow.RunSwap(elevated, _elevated.Host(Temp, Data, PublicPem));
        };

        Assert.Equal(0, UpdateFlow.RunUpdate(args, Host));

        Assert.True(heldDuringHelper);
        Assert.False(UpdateLock.IsHeld(Install));
    }

    [Fact]
    public void WaitsForEveryMatineeInTheFolder()
    {
        var args = Release("0.7.0");
        _fake.Running.Add(77);
        _fake.OnAskRetry = () =>
        {
            _fake.Running.Clear();
            return true;
        };

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(0, code);
        Assert.Equal(["Close the other Matinee windows to finish updating."], _fake.Retries);
        Assert.Contains(4242, _fake.Waited);
        Assert.Equal("exe 0.7.0", File.ReadAllText(Exe));
    }

    [Fact]
    public void AsksAboutOtherWindowsWithinSecondsAndWaitsBrieflyAfterRetry()
    {
        var args = Release("0.7.0");
        _fake.Running.Add(77);
        var waitsBeforeFirstAsk = -1;
        _fake.OnAskRetry = () =>
        {
            if (waitsBeforeFirstAsk < 0)
            {
                waitsBeforeFirstAsk = _fake.Waits.Count;
                return true;
            }
            _fake.Running.Clear();
            return true;
        };

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(0, code);
        // The app that handed over gets up to 30 s; the other window only a few seconds before the first question.
        Assert.Equal((4242, UpdateFlow.ExitWait), _fake.Waits[0]);
        Assert.Equal(2, waitsBeforeFirstAsk);
        Assert.Equal(77, _fake.Waits[1].Pid);
        Assert.True(_fake.Waits[1].Timeout <= UpdateFlow.RetryWait);
        // After Retry, the same few seconds before the question comes back.
        var afterRetry = _fake.Waits.Skip(2).ToList();
        Assert.Contains(afterRetry, w => w.Pid == 77);
        Assert.All(afterRetry, w => Assert.True(w.Timeout <= UpdateFlow.RetryWait));
        Assert.Equal(2, _fake.Retries.Count);
    }

    [Fact]
    public void OtherWindowsAndCancelChangesNothing()
    {
        var args = Release("0.7.0");
        _fake.Running.Add(77);

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(2, code);
        Assert.Single(_fake.Retries);
        AssertOldVersionInPlace();
        Assert.Equal(["Matinee"], Siblings());
        Assert.Empty(_fake.Started);
        Assert.Empty(_fake.Errors);
    }

    [Fact]
    public void RefusesATamperedPackage()
    {
        var code = UpdateFlow.RunUpdate(Release("0.7.0", tamper: true), Host);

        Assert.Equal(1, code);
        Assert.Contains("didn't pass its check", Assert.Single(_fake.Errors).Text);
        AssertOldVersionInPlace();
        Assert.Equal(["Matinee"], Siblings());
        Assert.Equal([Exe], _fake.Started);
    }

    [Fact]
    public void RefusesABadSignature()
    {
        var args = Release("0.7.0");
        var signature = File.ReadAllBytes(args.Signature!);
        signature[^1] ^= 0xFF;
        File.WriteAllBytes(args.Signature!, signature);

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(1, code);
        Assert.Contains("didn't pass its check", Assert.Single(_fake.Errors).Text);
        AssertOldVersionInPlace();
    }

    [Theory]
    [InlineData("0.6.1")]
    [InlineData("0.6.0")]
    public void RefusesAnOlderSignedManifest(string replayed)
    {
        // A validly signed old release replayed against a newer install must not downgrade it.
        var args = Release(replayed);

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(1, code);
        Assert.Single(_fake.Errors);
        AssertOldVersionInPlace();
        Assert.Equal(["Matinee"], Siblings());
        Assert.Equal([Exe], _fake.Started);
    }

    [Fact]
    public void RefusesAMixedFolder()
    {
        var args = Release("0.7.0");
        File.WriteAllText(Path.Combine(Install, "notes.txt"), "mine");

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(1, code);
        Assert.Equal("Matinee 0.7.0 is available. Move Matinee into a folder of its own to update it. "
            + "The previous version is still in place.", Assert.Single(_fake.Errors).Text);
        AssertOldVersionInPlace();
        Assert.Equal("mine", File.ReadAllText(Path.Combine(Install, "notes.txt")));
        Assert.Equal(["Matinee"], Siblings());
        Assert.Equal([Exe], _fake.Started);
    }

    [Fact]
    public void APackageStagingRejectsKeepsThePreviousVersion()
    {
        // Signed and hashed correctly, but its file list names another version: only staging can tell.
        var args = Release("0.7.0", listVersion: "0.6.9");

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(1, code);
        var error = Assert.Single(_fake.Errors).Text;
        Assert.Contains("didn't pass its check", error);
        Assert.Contains("still in place", error);
        AssertOldVersionInPlace();
        Assert.Equal(["Matinee"], Siblings());
        Assert.Equal([Exe], _fake.Started);
    }

    [Fact]
    public void AFailedExtractionKeepsThePreviousVersion()
    {
        // A file where the staging folder goes: creating the folder fails, as a full disk would.
        var args = Release("0.7.0");
        var blocker = Path.Combine(Apps, "Matinee.new-0.7.0");
        File.WriteAllText(blocker, "not a folder");

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(1, code);
        Assert.Contains("still in place", Assert.Single(_fake.Errors).Text);
        AssertOldVersionInPlace();
        Assert.Empty(Directory.GetDirectories(Apps, "Matinee.new-*"));
        Assert.True(File.Exists(blocker));
        Assert.Equal([Exe], _fake.Started);
    }

    [Fact]
    public void UnwritableFolderGoesThroughElevatedSwap()
    {
        var args = Release("0.7.0");
        _fake.Writable = false;

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(0, code);
        var run = Assert.Single(_fake.ElevatedRuns);
        Assert.Equal(UpdaterMode.Swap, run.Mode);
        Assert.Equal(args.Install, run.Install);
        Assert.Equal(args.Package, run.Package);
        Assert.Equal(args.Manifest, run.Manifest);
        Assert.Equal(args.Signature, run.Signature);
        Assert.NotNull(run.ResultFile);
        Assert.False(File.Exists(run.ResultFile));
        Assert.Equal("exe 0.7.0", File.ReadAllText(Exe));
        Assert.Equal([Exe], _fake.Started);
        Assert.Empty(_fake.Errors);
        Assert.Empty(_elevated.Errors);
        // The outer updater has no rights to delete the old folder; the next elevated swap does.
        Assert.Equal(["Matinee", "Matinee.old-0.6.1"], Siblings());
    }

    [Fact]
    public void ElevatedSwapDeletesEarlierLeftovers()
    {
        var args = Release("0.7.0");
        TestRelease.MakeInstall(Path.Combine(Apps, "Matinee.old-0.5.0"), "0.5.0");
        _fake.Writable = false;

        Assert.Equal(0, UpdateFlow.RunUpdate(args, Host));

        Assert.Equal(["Matinee", "Matinee.old-0.6.1"], Siblings());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LeftoverCleanupKeepsFoldersThatOnlyShareTheName(bool writable)
    {
        var args = Release("0.7.0");
        var mine = Path.Combine(Apps, "Matinee.old-laptop");
        Directory.CreateDirectory(mine);
        File.WriteAllText(Path.Combine(mine, "notes.txt"), "mine");
        _fake.Writable = writable;

        Assert.Equal(0, UpdateFlow.RunUpdate(args, Host));

        Assert.Equal("mine", File.ReadAllText(Path.Combine(mine, "notes.txt")));
    }

    [Fact]
    public void SwapModeIntoAnEmptyFolderDoesNotMentionAPreviousVersion()
    {
        Directory.Delete(Install, true);
        var args = Release("0.7.0", tamper: true) with
        {
            Mode = UpdaterMode.Swap, Pid = null, ResultFile = Path.Combine(Temp, "r.txt"),
        };

        Assert.Equal(1, UpdateFlow.RunSwap(args, _elevated.Host(Temp, Data, PublicPem)));

        Assert.Equal("The update didn't pass its check.", Assert.Single(_elevated.Errors).Text);
    }

    [Fact]
    public void DeclinedUacRelaunchesTheCurrentVersion()
    {
        var args = Release("0.7.0");
        _fake.Writable = false;
        _fake.OnRunElevated = _ => null;

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(2, code);
        Assert.Contains("wasn't installed", Assert.Single(_fake.Errors).Text);
        Assert.Equal([Exe], _fake.Started);
        AssertOldVersionInPlace();
        Assert.Equal(["Matinee"], Siblings());
    }

    [Fact]
    public void FailedElevatedSwapRelaunchesTheCurrentVersion()
    {
        var args = Release("0.7.0");
        _fake.Writable = false;
        _fake.OnRunElevated = _ => 1;

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(1, code);
        Assert.Equal([Exe], _fake.Started);
        AssertOldVersionInPlace();
    }

    [Fact]
    public void FailedStartRollsBack()
    {
        var args = Release("0.7.0");
        _fake.Launches.Enqueue(LaunchOutcome.Failed);

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(1, code);
        AssertOldVersionInPlace();
        Assert.Equal([Exe, Exe], _fake.Started);
        Assert.Single(_fake.Errors);
        // The new version's start, then the message, then the previous version: the user knows why before it appears.
        Assert.Equal(["start", "error", "start"], _fake.Order);
        Assert.True(Directory.Exists(Path.Combine(Data, "updates")));
        Assert.Empty(_fake.VersionUpdates);
    }

    [Fact]
    public void FailedStartOfAFreshInstallSaysWhereTheNewFilesWent()
    {
        Directory.Delete(Install, true);
        Directory.CreateDirectory(Install);
        Directory.CreateDirectory(Path.Combine(Apps, "Matinee.failed"));
        var args = Release("0.7.0");
        _fake.Launches.Enqueue(LaunchOutcome.Failed);

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(1, code);
        var error = Assert.Single(_fake.Errors).Text;
        Assert.DoesNotContain("previous version", error);
        Assert.Contains("The new files were moved to " + Path.Combine(Apps, "Matinee.failed-2") + ".", error);
        Assert.Equal("exe 0.7.0", File.ReadAllText(Path.Combine(Apps, "Matinee.failed-2", "Matinee.exe")));
        Assert.Equal([Exe], _fake.Started);
    }

    [Fact]
    public void FailedStartAfterAnElevatedSwapRollsBackElevated()
    {
        var args = Release("0.7.0");
        _fake.Writable = false;
        _fake.Launches.Enqueue(LaunchOutcome.Failed);

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(1, code);
        Assert.Equal([UpdaterMode.Swap, UpdaterMode.Rollback], _fake.ElevatedRuns.Select(r => r.Mode));
        Assert.Equal(Path.Combine(Apps, "Matinee.old-0.6.1"), _fake.ElevatedRuns[1].OldFolder);
        AssertOldVersionInPlace();
        Assert.Equal([Exe, Exe], _fake.Started);
        Assert.Single(_fake.Errors);
    }

    [Fact]
    public void DeclinedRollbackSaysWhereThePreviousVersionIs()
    {
        var args = Release("0.7.0");
        _fake.Writable = false;
        _fake.Launches.Enqueue(LaunchOutcome.Failed);
        var swap = _fake.OnRunElevated;
        _fake.OnRunElevated = a => a.Mode == UpdaterMode.Rollback ? null : swap(a);

        var code = UpdateFlow.RunUpdate(args, Host);

        Assert.Equal(1, code);
        Assert.Contains(Path.Combine(Apps, "Matinee.old-0.6.1"), Assert.Single(_fake.Errors).Text);
        Assert.Equal([Exe], _fake.Started);
    }

    [Fact]
    public void SwapModeRefusesWhenNotElevated()
    {
        var args = Release("0.7.0") with { Mode = UpdaterMode.Swap, Pid = null, ResultFile = Path.Combine(Temp, "r.txt") };

        var code = UpdateFlow.RunSwap(args, Host);

        Assert.Equal(1, code);
        Assert.Single(_fake.Errors);
        AssertOldVersionInPlace();
        Assert.Equal(["Matinee"], Siblings());
        Assert.False(File.Exists(args.ResultFile));
    }

    [Fact]
    public void SwapModeVerifiesOnItsOwn()
    {
        var args = Release("0.7.0", tamper: true) with
        {
            Mode = UpdaterMode.Swap, Pid = null, ResultFile = Path.Combine(Temp, "r.txt"),
        };

        var code = UpdateFlow.RunSwap(args, _elevated.Host(Temp, Data, PublicPem));

        Assert.Equal(1, code);
        Assert.Single(_elevated.Errors);
        AssertOldVersionInPlace();
        Assert.False(File.Exists(args.ResultFile));
    }

    [Fact]
    public void SwapModeWritesWhereTheOldFolderWent()
    {
        var args = Release("0.7.0") with { Mode = UpdaterMode.Swap, Pid = null, ResultFile = Path.Combine(Temp, "r.txt") };

        Assert.Equal(0, UpdateFlow.RunSwap(args, _elevated.Host(Temp, Data, PublicPem)));

        Assert.Equal(Path.Combine(Apps, "Matinee.old-0.6.1"), File.ReadAllText(args.ResultFile!, Encoding.UTF8));
        Assert.Equal("exe 0.7.0", File.ReadAllText(Exe));
    }

    [Fact]
    public void RollbackModeOnlyTakesAFolderBesideTheInstall()
    {
        var elsewhere = Path.Combine(_root, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        var args = new UpdaterArgs(UpdaterMode.Rollback, Install: Install, OldFolder: elsewhere,
            ResultFile: Path.Combine(Temp, "r.txt"));

        var code = UpdateFlow.RunRollback(args, _elevated.Host(Temp, Data, PublicPem));

        Assert.Equal(1, code);
        AssertOldVersionInPlace();
        Assert.True(Directory.Exists(elsewhere));
    }

    [Theory]
    [InlineData("same", true)]
    [InlineData("other", false)]
    [InlineData("none", false)]
    public void UpdatesTheRegisteredVersionOnlyForTheRegisteredFolder(string registered, bool updated)
    {
        var args = Release("0.7.0");
        _fake.Registered = registered switch
        {
            // Same folder, spelled with a trailing separator.
            "same" => new RegisteredInstall(Install + Path.DirectorySeparatorChar, new AppVersion(0, 6, 1)),
            "other" => new RegisteredInstall(Path.Combine(_root, "other", "Matinee"), new AppVersion(0, 6, 1)),
            _ => null,
        };

        Assert.Equal(0, UpdateFlow.RunUpdate(args, Host));

        if (updated) Assert.Equal([(Install, new AppVersion(0, 7, 0))], _fake.VersionUpdates);
        else Assert.Empty(_fake.VersionUpdates);
    }
}
