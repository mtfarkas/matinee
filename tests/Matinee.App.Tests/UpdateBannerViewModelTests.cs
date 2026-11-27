using System.Security.Cryptography;
using System.Text;
using Matinee.App.Updates;
using Matinee.Update;
using Microsoft.Extensions.Time.Testing;

namespace Matinee.App.Tests;

public sealed class UpdateBannerViewModelTests : IDisposable
{
    private static readonly AppVersion Current = new(0, 6, 0);
    private static readonly AppVersion Next = new(0, 7, 0);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "matinee-banner-" + Guid.NewGuid().ToString("N"));
    private readonly string _release;
    private readonly string _install;
    private readonly string _pem;
    private readonly byte[] _package = Encoding.UTF8.GetBytes(new string('x', 5000));
    private readonly byte[] _setup = Encoding.UTF8.GetBytes(new string('s', 3000));
    private readonly List<string> _events = [];

    public UpdateBannerViewModelTests()
    {
        _release = Directory.CreateDirectory(Path.Combine(_root, "release")).FullName;
        _install = Directory.CreateDirectory(Path.Combine(_root, "apps", "Matinee")).FullName;
        File.WriteAllText(Path.Combine(_install, "Matinee.exe"), "exe");
        File.WriteAllText(Path.Combine(_install, InstallFolder.Uninstaller), "uninstaller");
        Directory.CreateDirectory(Path.Combine(_root, "temp"));
        _pem = WriteRelease();
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private string WriteRelease()
    {
        File.WriteAllBytes(Path.Combine(_release, "Matinee-0.7.0-win-x64.zip"), _package);
        File.WriteAllBytes(Path.Combine(_release, "Matinee-0.7.0-win-x64-setup.exe"), _setup);
        var zipSha = Convert.ToHexStringLower(SHA256.HashData(_package));
        var setupSha = Convert.ToHexStringLower(SHA256.HashData(_setup));
        var manifest = "{\"schema\":1,\"version\":\"0.7.0\",\"tag\":\"v0.7.0\",\"packages\":{\"win-x64\":"
            + $"{{\"file\":\"Matinee-0.7.0-win-x64.zip\",\"size\":{_package.Length},\"sha256\":\"{zipSha}\","
            + $"\"installer\":{{\"file\":\"Matinee-0.7.0-win-x64-setup.exe\",\"size\":{_setup.Length},\"sha256\":\"{setupSha}\"}}}}}}}}";
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var json = Encoding.UTF8.GetBytes(manifest);
        File.WriteAllBytes(Path.Combine(_release, "release.json"), json);
        File.WriteAllBytes(Path.Combine(_release, "release.json.sig"),
            key.SignData(json, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
        return key.ExportSubjectPublicKeyInfoPem();
    }

    /// <summary>Reads from the release folder; the download reports 42 % and then waits for the gate (or the token).</summary>
    private sealed class HeldSource(IUpdateSource inner, Task gate) : IUpdateSource
    {
        public Task<byte[]> ReadAsync(string name, long maxBytes, CancellationToken ct) => inner.ReadAsync(name, maxBytes, ct);

        public async Task DownloadAsync(string name, string destination, long expectedSize, IProgress<double>? progress, CancellationToken ct)
        {
            progress?.Report(0.42);
            await gate.WaitAsync(ct);
            await inner.DownloadAsync(name, destination, expectedSize, progress, ct);
        }
    }

    private sealed class BrokenSource(IUpdateSource inner) : IUpdateSource
    {
        public Task<byte[]> ReadAsync(string name, long maxBytes, CancellationToken ct) => inner.ReadAsync(name, maxBytes, ct);

        public Task DownloadAsync(string name, string destination, long expectedSize, IProgress<double>? progress, CancellationToken ct) =>
            throw new IOException("connection reset");
    }

    private sealed class FakeLauncher(List<string> events, bool result = true) : ISetupLauncher
    {
        public List<IReadOnlyList<string>> Launches { get; } = [];

        public Task<int>? TryStart(string setup, IReadOnlyList<string> args, string installFolder)
        {
            events.Add("handoff");
            Launches.Add(args.ToList());
            return result ? new TaskCompletionSource<int>().Task : null;
        }
    }

    private (UpdateService Service, FakeLauncher Launcher) Service(IUpdateSource? source = null, bool launches = true)
    {
        source ??= new FolderUpdateSource(_release);
        var launcher = new FakeLauncher(_events, launches);
        var service = new UpdateService(new UpdateChecker(source, _pem), source, Current, "win-x64", _install,
            Path.Combine(_root, "data"), Path.Combine(_root, "temp"), launcher, () => false, new FakeTimeProvider(), (_, _) => { });
        return (service, launcher);
    }

    private UpdateBannerViewModel Banner(UpdateService service, Func<bool>? isPlaying = null) =>
        new(service, isPlaying ?? (() => false), () =>
        {
            _events.Add("exit");
            return Task.CompletedTask;
        });

    private static UpdateOffer Offer(InstallKind kind, AppVersion? version = null, string? sha = null)
    {
        var v = version ?? Next;
        var package = new ManifestPackage($"Matinee-{v}-win-x64.zip", 5000, "00",
            new ManifestPackage($"Matinee-{v}-win-x64-setup.exe", 3000, sha ?? "00"));
        var manifest = new ReleaseManifest(v, $"v{v}", new Dictionary<string, ManifestPackage> { ["win-x64"] = package });
        return new UpdateOffer(v, kind, new CheckResult.Available(manifest, package, [], []));
    }


    [Fact]
    public async Task OfferShowsAvailable()
    {
        var (service, _) = Service();
        var banner = Banner(service);
        Assert.Equal(BannerState.Hidden, banner.State);

        await service.CheckNowAsync(CancellationToken.None);

        Assert.Equal(BannerState.Available, banner.State);
        Assert.Equal("Matinee 0.7.0 is available.", banner.Text);
        Assert.Equal("Update now", banner.UpdateLabel);
        Assert.False(banner.ShowsShield);
    }

    [Fact]
    public void NeedsAdminShowsShieldLabel()
    {
        var banner = Banner(Service().Service);

        banner.Show(Offer(InstallKind.AllUsers));

        Assert.Equal(BannerState.Available, banner.State);
        Assert.Equal("Update now (needs admin)", banner.UpdateLabel);
        Assert.True(banner.ShowsShield);
    }

    [Fact]
    public void PortableOffersOnlyLater()
    {
        var banner = Banner(Service().Service);

        banner.Show(Offer(InstallKind.Portable));

        Assert.Equal(BannerState.Blocked, banner.State);
        Assert.Equal("Matinee 0.7.0 is available. Download it from the release page to update.", banner.Text);
        Assert.False(banner.UpdateNowCommand.CanExecute(null));
        Assert.True(banner.LaterCommand.CanExecute(null));
    }

    [Fact]
    public void LaterHidesForTheRun()
    {
        var banner = Banner(Service().Service);
        banner.Show(Offer(InstallKind.PerUser));

        banner.LaterCommand.Execute(null);
        banner.Show(Offer(InstallKind.PerUser));
        banner.Show(Offer(InstallKind.PerUser, new AppVersion(0, 8, 0)));

        Assert.Equal(BannerState.Hidden, banner.State);
    }

    [Fact]
    public async Task CheckForUpdatesAfterLaterBringsTheBannerBack()
    {
        var (service, _) = Service();
        var banner = Banner(service);
        await service.CheckNowAsync(CancellationToken.None);
        banner.LaterCommand.Execute(null);

        // The next automatic check stays quiet; the user asking does not.
        await service.CheckNowAsync(CancellationToken.None);
        Assert.Equal(BannerState.Hidden, banner.State);
        var result = await service.CheckForUserAsync(CancellationToken.None);

        Assert.IsType<CheckResult.Available>(result);
        Assert.Equal(BannerState.Available, banner.State);
        Assert.Equal("Matinee 0.7.0 is available.", banner.Text);
    }

    [Fact]
    public async Task CheckForUpdatesWhileTheBannerIsShownChangesNothing()
    {
        var (service, _) = Service(new BrokenSource(new FolderUpdateSource(_release)));
        var banner = Banner(service);
        await service.CheckNowAsync(CancellationToken.None);
        await banner.UpdateNowCommand.ExecuteAsync(null);
        Assert.Equal(BannerState.Failed, banner.State);

        await service.CheckForUserAsync(CancellationToken.None);

        Assert.Equal(BannerState.Failed, banner.State);
        Assert.Equal("Couldn't download the update.", banner.Text);
    }

    [Fact]
    public void AnOfferForTheVersionAlreadyShownChangesNothing()
    {
        var banner = Banner(Service().Service);
        banner.Show(Offer(InstallKind.PerUser));
        var changes = new List<string?>();
        banner.PropertyChanged += (_, e) => changes.Add(e.PropertyName);

        banner.Show(Offer(InstallKind.PerUser));

        Assert.Empty(changes);
    }

    [Fact]
    public async Task DownloadProgressUpdatesText()
    {
        var gate = new TaskCompletionSource();
        var (service, _) = Service(new HeldSource(new FolderUpdateSource(_release), gate.Task));
        var banner = Banner(service);
        await service.CheckNowAsync(CancellationToken.None);

        var download = banner.UpdateNowCommand.ExecuteAsync(null);
        await Wait.Until(() => banner.Text.EndsWith("42%"), "the banner to show 42%");

        Assert.Equal(BannerState.Downloading, banner.State);
        Assert.Equal("Downloading Matinee 0.7.0… 42%", banner.Text);
        Assert.Equal(0.42, banner.Progress, 3);
        gate.SetResult();
        await download;
    }

    [Fact]
    public async Task CancelReturnsToAvailable()
    {
        var gate = new TaskCompletionSource();
        var (service, _) = Service(new HeldSource(new FolderUpdateSource(_release), gate.Task));
        var banner = Banner(service);
        await service.CheckNowAsync(CancellationToken.None);
        var download = banner.UpdateNowCommand.ExecuteAsync(null);
        await Wait.Until(() => banner.Progress > 0, "download progress");

        banner.CancelCommand.Execute(null);
        await download;

        Assert.Equal(BannerState.Available, banner.State);
        Assert.Equal("Matinee 0.7.0 is available.", banner.Text);
        Assert.Empty(_events);
    }

    [Fact]
    public async Task FailureShowsRetry()
    {
        var (service, _) = Service(new BrokenSource(new FolderUpdateSource(_release)));
        var banner = Banner(service);
        await service.CheckNowAsync(CancellationToken.None);

        await banner.UpdateNowCommand.ExecuteAsync(null);

        Assert.Equal(BannerState.Failed, banner.State);
        Assert.Equal("Couldn't download the update.", banner.Text);
        Assert.True(banner.RetryCommand.CanExecute(null));
        Assert.False(banner.UpdateNowCommand.CanExecute(null));
    }

    [Fact]
    public async Task RetryRunsTheDownloadAgain()
    {
        var source = new SwitchingSource(new BrokenSource(new FolderUpdateSource(_release)), new FolderUpdateSource(_release));
        var (service, launcher) = Service(source);
        var banner = Banner(service);
        await service.CheckNowAsync(CancellationToken.None);
        await banner.UpdateNowCommand.ExecuteAsync(null);
        Assert.Equal(BannerState.Failed, banner.State);

        source.Working = true;
        await banner.RetryCommand.ExecuteAsync(null);

        Assert.Single(launcher.Launches);
        Assert.Equal(["handoff", "exit"], _events);
    }

    private sealed class SwitchingSource(IUpdateSource broken, IUpdateSource working) : IUpdateSource
    {
        public bool Working { get; set; }

        public Task<byte[]> ReadAsync(string name, long maxBytes, CancellationToken ct) => working.ReadAsync(name, maxBytes, ct);

        public Task DownloadAsync(string name, string destination, long expectedSize, IProgress<double>? progress, CancellationToken ct) =>
            (Working ? working : broken).DownloadAsync(name, destination, expectedSize, progress, ct);
    }

    [Fact]
    public async Task TamperedPackageShowsCheckFailure()
    {
        var banner = Banner(Service().Service);
        banner.Show(Offer(InstallKind.PerUser, sha: new string('0', 64))); // the file served doesn't hash to this

        await banner.UpdateNowCommand.ExecuteAsync(null);

        Assert.Equal(BannerState.Failed, banner.State);
        Assert.Equal("The update didn't pass its check.", banner.Text);
        Assert.Empty(_events);
    }

    [Fact]
    public async Task WhilePlayingHandOffWaitsForPlayerClosed()
    {
        var playing = true;
        var (service, launcher) = Service();
        var banner = Banner(service, () => playing);
        await service.CheckNowAsync(CancellationToken.None);

        var update = banner.UpdateNowCommand.ExecuteAsync(null);
        await Task.Delay(300);
        Assert.False(update.IsCompleted);
        Assert.Empty(launcher.Launches);

        playing = false;
        banner.PlayerClosed();
        await update;

        Assert.Equal(["handoff", "exit"], _events);
    }

    [Fact]
    public async Task HandOffThenExits()
    {
        var (service, launcher) = Service();
        var banner = Banner(service);
        await service.CheckNowAsync(CancellationToken.None);

        await banner.UpdateNowCommand.ExecuteAsync(null);

        Assert.Equal(["handoff", "exit"], _events);
        Assert.Contains("/RELAUNCH", Assert.Single(launcher.Launches));
    }

    [Fact]
    public async Task LauncherRefusalShowsFailedAndDoesNotExit()
    {
        var (service, _) = Service(launches: false);
        var banner = Banner(service);
        await service.CheckNowAsync(CancellationToken.None);

        await banner.UpdateNowCommand.ExecuteAsync(null);

        Assert.Equal(BannerState.Failed, banner.State);
        Assert.Equal("Couldn't start the update.", banner.Text);
        Assert.Equal(["handoff"], _events);
    }

    [Fact]
    public async Task AnUpdateAlreadyRunningSaysSoWithOnlyLater()
    {
        var (service, launcher) = Service();
        var banner = Banner(service);
        await service.CheckNowAsync(CancellationToken.None);
        // Another updater holds the lock: taken and released on a thread of its own (a mutex is thread-affine, and
        // this test's awaits can resume on another thread).
        using var taken = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var holder = new Thread(() =>
        {
            using var held = UpdateLock.TryTake(_install);
            taken.Set();
            release.Wait();
        });
        holder.Start();
        taken.Wait();

        try
        {
            await banner.UpdateNowCommand.ExecuteAsync(null);
        }
        finally
        {
            release.Set();
            holder.Join();
        }

        Assert.Equal(BannerState.Blocked, banner.State);
        Assert.Equal("Matinee is already being updated.", banner.Text);
        Assert.False(banner.RetryCommand.CanExecute(null));
        Assert.True(banner.LaterCommand.CanExecute(null));
        Assert.Empty(launcher.Launches);
        Assert.Empty(_events);
    }
}
