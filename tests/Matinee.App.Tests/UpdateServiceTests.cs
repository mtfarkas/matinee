using System.Security.Cryptography;
using System.Text;
using Matinee.App.Updates;
using Matinee.Update;
using Microsoft.Extensions.Time.Testing;

namespace Matinee.App.Tests;

public sealed class UpdateServiceTests : IDisposable
{
    private static readonly AppVersion Current = new(0, 6, 0);
    private static readonly AppVersion Next = new(0, 7, 0);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "matinee-update-svc-" + Guid.NewGuid().ToString("N"));
    private readonly string _release;
    private readonly string _data;
    private readonly string _install;
    private readonly string _tempPath;
    private readonly string _pem;
    private readonly byte[] _package = Encoding.UTF8.GetBytes(new string('x', 5000));
    private readonly FakeTimeProvider _time = new();
    private readonly List<(string Category, Exception Error)> _logged = [];

    public UpdateServiceTests()
    {
        _release = Directory.CreateDirectory(Path.Combine(_root, "release")).FullName;
        _data = Path.Combine(_root, "data");
        _install = Directory.CreateDirectory(Path.Combine(_root, "apps", "Matinee")).FullName;
        _tempPath = Directory.CreateDirectory(Path.Combine(_root, "temp")).FullName;

        File.WriteAllText(Path.Combine(_install, "Matinee.exe"), "exe");
        FileList.Build(_install, Current).Write(Path.Combine(_install, FileList.Name));

        _pem = WriteRelease(Convert.ToHexStringLower(SHA256.HashData(_package)));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    /// <summary>Writes the package and a test-key-signed manifest naming <paramref name="sha"/>; returns the test key's public PEM.</summary>
    private string WriteRelease(string sha)
    {
        File.WriteAllBytes(Path.Combine(_release, "Matinee-0.7.0-win-x64.zip"), _package);
        var manifest = "{\"schema\":1,\"version\":\"0.7.0\",\"tag\":\"v0.7.0\",\"packages\":{\"win-x64\":"
            + $"{{\"file\":\"Matinee-0.7.0-win-x64.zip\",\"size\":{_package.Length},\"sha256\":\"{sha}\","
            + $"\"installer\":{{\"file\":\"Matinee-0.7.0-win-x64-setup.exe\",\"size\":1,\"sha256\":\"{sha}\"}}}}}}}}";
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var json = Encoding.UTF8.GetBytes(manifest);
        File.WriteAllBytes(Path.Combine(_release, "release.json"), json);
        File.WriteAllBytes(Path.Combine(_release, "release.json.sig"),
            key.SignData(json, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
        return key.ExportSubjectPublicKeyInfoPem();
    }

    /// <summary>Counts manifest reads and package downloads, and holds each one until <paramref name="gate"/> opens.</summary>
    private sealed class CountingSource(IUpdateSource inner, Task? gate = null) : IUpdateSource
    {
        public int Reads;
        public int Downloads;

        public async Task<byte[]> ReadAsync(string name, long maxBytes, CancellationToken ct)
        {
            if (name == "release.json") Interlocked.Increment(ref Reads);
            if (gate is not null) await gate;
            return await inner.ReadAsync(name, maxBytes, ct);
        }

        public async Task DownloadAsync(string name, string destination, long expectedSize, IProgress<double>? progress, CancellationToken ct)
        {
            Interlocked.Increment(ref Downloads);
            if (gate is not null) await gate;
            await inner.DownloadAsync(name, destination, expectedSize, progress, ct);
        }
    }

    /// <summary>A download that leaves half a file behind and then fails.</summary>
    private sealed class CuttingSource : IUpdateSource
    {
        public Task<byte[]> ReadAsync(string name, long maxBytes, CancellationToken ct) => throw new NotSupportedException();

        public Task DownloadAsync(string name, string destination, long expectedSize, IProgress<double>? progress, CancellationToken ct)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.WriteAllText(destination, "half");
            throw new IOException("connection reset");
        }
    }

    private sealed class FakeLauncher(bool result = true) : IUpdaterLauncher
    {
        public List<(UpdaterArgs Args, string Install)> Launches { get; } = [];

        public bool TryLaunch(UpdaterArgs args, string installFolder)
        {
            Launches.Add((args, installFolder));
            return result;
        }
    }

    private UpdateService Create(IUpdateSource source, string? install = null, FakeLauncher? launcher = null, string? pem = null) =>
        new(new UpdateChecker(source, pem ?? _pem), source, Current, "win-x64", install ?? _install, _data, _tempPath,
            launcher ?? new FakeLauncher(), _time, (category, error) => _logged.Add((category, error)));

    private IUpdateSource Folder() => new FolderUpdateSource(_release);

    private static async Task<UpdateOffer> Offer(UpdateService service)
    {
        UpdateOffer? offer = null;
        service.Offered += o => offer = o;
        await service.CheckNowAsync(CancellationToken.None);
        return offer!;
    }

    private string Staged => Path.Combine(_data, "updates", "0.7.0");

    [Fact]
    public async Task StartChecksAfter10SecondsAndEvery24Hours()
    {
        var source = new CountingSource(Folder());
        using var service = Create(source);
        using var offered = new SemaphoreSlim(0);
        service.Offered += _ => offered.Release();

        service.Start();
        _time.Advance(TimeSpan.FromSeconds(9));
        Assert.Equal(0, source.Reads);

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.True(await offered.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(1, source.Reads);

        _time.Advance(TimeSpan.FromHours(23));
        Assert.False(await offered.WaitAsync(TimeSpan.FromMilliseconds(200)));
        _time.Advance(TimeSpan.FromHours(1));
        Assert.True(await offered.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(2, source.Reads);
    }

    [Fact]
    public async Task AutomaticCheckFailuresAreOnlyLogged()
    {
        File.Delete(Path.Combine(_release, "release.json"));
        using var service = Create(Folder());
        var offered = false;
        service.Offered += _ => offered = true;

        service.Start();
        _time.Advance(TimeSpan.FromSeconds(10));
        await Wait.Until(() => _logged.Count > 0, "the failure to be logged");

        Assert.False(offered);
        Assert.Equal("update", Assert.Single(_logged).Category);
    }

    [Fact]
    public async Task ManualCheckRaisesOfferedWithTheCheck()
    {
        using var service = Create(Folder());

        var offer = await Offer(service);

        Assert.Equal(Next, offer.Version);
        Assert.Equal(UpdateBlocker.None, offer.Blocker);
        Assert.Equal(Next, offer.Check.Manifest.Version);
    }

    [Fact]
    public async Task OfferCarriesTheBlocker()
    {
        var underTemp = Directory.CreateDirectory(Path.Combine(_tempPath, "unzipped", "Matinee")).FullName;
        var shared = Directory.CreateDirectory(Path.Combine(_root, "apps", "Shared")).FullName;

        async Task<UpdateBlocker> BlockerFor(string install)
        {
            using var service = Create(Folder(), install);
            return (await Offer(service)).Blocker;
        }

        Assert.Equal(UpdateBlocker.RunningFromZip, await BlockerFor(underTemp));
        Assert.Equal(UpdateBlocker.SharedFolder, await BlockerFor(shared));
        Assert.Equal(UpdateBlocker.None, await BlockerFor(_install));
    }

    [Fact]
    public async Task TwoChecksAtOnceReadTheManifestOnce()
    {
        var open = new TaskCompletionSource();
        var source = new CountingSource(Folder(), open.Task);
        using var service = Create(source);
        var offers = 0;
        service.Offered += _ => offers++;

        var first = service.CheckNowAsync(CancellationToken.None);
        var second = service.CheckNowAsync(CancellationToken.None);
        open.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal(1, source.Reads);
        Assert.Equal(1, offers);
    }

    [Fact]
    public async Task DownloadStagesAVerifiedPackageWithItsManifestAndSignature()
    {
        using var service = Create(Folder());
        var offer = await Offer(service);

        var staged = await service.DownloadAsync(offer, null, CancellationToken.None);

        Assert.Equal(Next, staged.Version);
        Assert.Equal(Path.Combine(Staged, "Matinee-0.7.0-win-x64.zip"), staged.Package);
        Assert.Equal(_package, File.ReadAllBytes(staged.Package));
        Assert.Equal(File.ReadAllBytes(Path.Combine(_release, "release.json")), File.ReadAllBytes(staged.Manifest));
        Assert.Equal(File.ReadAllBytes(Path.Combine(_release, "release.json.sig")), File.ReadAllBytes(staged.Signature));
        Assert.Equal("release.json", Path.GetFileName(staged.Manifest));
        Assert.Equal("release.json.sig", Path.GetFileName(staged.Signature));
    }

    [Fact]
    public async Task TwoDownloadsAtOnceDownloadOnce()
    {
        var open = new TaskCompletionSource();
        var source = new CountingSource(Folder());
        // Hold the package download open until both calls are in.
        using var service = Create(new GateOnDownload(source, open.Task));
        var offer = await Offer(service);

        var first = service.DownloadAsync(offer, null, CancellationToken.None);
        var second = service.DownloadAsync(offer, null, CancellationToken.None);
        open.SetResult();
        var results = await Task.WhenAll(first, second);

        Assert.Equal(1, source.Downloads);
        Assert.Equal(results[0], results[1]);
    }

    private sealed class GateOnDownload(IUpdateSource inner, Task gate) : IUpdateSource
    {
        public Task<byte[]> ReadAsync(string name, long maxBytes, CancellationToken ct) =>
            inner.ReadAsync(name, maxBytes, ct);

        public async Task DownloadAsync(string name, string destination, long expectedSize, IProgress<double>? progress, CancellationToken ct)
        {
            await gate;
            await inner.DownloadAsync(name, destination, expectedSize, progress, ct);
        }
    }

    [Fact]
    public async Task FailedDownloadLeavesNoStagedFiles()
    {
        using var service = Create(Folder());
        var offer = await Offer(service);
        using var failing = Create(new CuttingSource());

        await Assert.ThrowsAsync<IOException>(() => failing.DownloadAsync(offer, null, CancellationToken.None));

        Assert.False(Directory.Exists(Staged));
    }

    [Fact]
    public async Task DownloadRefusesWhileAnUpdaterHoldsTheLock()
    {
        var source = new CountingSource(Folder());
        using var service = Create(source);
        var offer = await Offer(service);
        // What that updater is installing from: it must not be deleted or downloaded again under it.
        Directory.CreateDirectory(Staged);
        File.WriteAllText(Path.Combine(Staged, "Matinee-0.7.0-win-x64.zip"), "in use");
        using var updater = new LockHolder(_install);

        var error = await Assert.ThrowsAsync<UpdateCheckException>(() => service.DownloadAsync(offer, null, CancellationToken.None));

        Assert.Equal("busy", error.Message);
        Assert.Equal(0, source.Downloads);
        Assert.Equal("in use", File.ReadAllText(Path.Combine(Staged, "Matinee-0.7.0-win-x64.zip")));
    }

    [Fact]
    public void HandOffRefusesWhileAnUpdaterHoldsTheLock()
    {
        var launcher = new FakeLauncher();
        using var service = Create(Folder(), launcher: launcher);
        using var updater = new LockHolder(_install);

        Assert.False(service.HandOff(new StagedUpdate(Next, "p.zip", "m.json", "m.sig"), 1));
        Assert.Empty(launcher.Launches);
    }

    [Fact]
    public async Task TamperedPackageLeavesNoStagedFiles()
    {
        // The signed manifest names a different hash than the package on disk has.
        var pem = WriteRelease(new string('0', 64));
        using var service = Create(Folder(), pem: pem);
        var offer = await Offer(service);

        var error = await Assert.ThrowsAsync<UpdateCheckException>(() => service.DownloadAsync(offer, null, CancellationToken.None));

        Assert.Equal("package", error.Message);
        Assert.False(Directory.Exists(Staged));
    }

    /// <summary>
    /// The first package download writes half a file, says it started, and waits for <see cref="Release"/> (or for its
    /// token): then it fails with <paramref name="failure"/> if given, or finishes. Seeing its token cancelled, it takes
    /// 200 ms to give up, as a real transfer that is closing its file would. Later downloads don't wait.
    /// </summary>
    private sealed class BlockingSource(IUpdateSource inner, Exception? failure = null) : IUpdateSource
    {
        private int _downloads;
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Downloads => _downloads;

        public Task<byte[]> ReadAsync(string name, long maxBytes, CancellationToken ct) =>
            inner.ReadAsync(name, maxBytes, ct);

        public async Task DownloadAsync(string name, string destination, long expectedSize, IProgress<double>? progress, CancellationToken ct)
        {
            if (Interlocked.Increment(ref _downloads) == 1)
            {
                await using var half = new FileStream(destination + ".part", FileMode.Create);
                Started.SetResult();
                try
                {
                    await Release.Task.WaitAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    await Task.Delay(200);
                    throw;
                }

                if (failure is not null) throw failure;
            }

            await inner.DownloadAsync(name, destination, expectedSize, progress, ct);
        }
    }


    [Fact]
    public async Task CancelledDownloadLeavesNoStagedFiles()
    {
        var source = new BlockingSource(Folder());
        using var service = Create(source);
        var offer = await Offer(service);
        using var cancel = new CancellationTokenSource();
        var download = service.DownloadAsync(offer, null, cancel.Token);
        await source.Started.Task;

        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => download);
        await Wait.Until(() => !Directory.Exists(Staged), "the staged files to be removed");
    }

    [Fact]
    public async Task RetryAfterCancelWaitsForTheCancelledDownloadToClearUp()
    {
        var source = new BlockingSource(Folder());
        using var service = Create(source);
        var offer = await Offer(service);
        using var cancel = new CancellationTokenSource();
        var first = service.DownloadAsync(offer, null, cancel.Token);
        await source.Started.Task;
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);

        // Straight away, while the cancelled one is still closing its file.
        var staged = await service.DownloadAsync(offer, null, CancellationToken.None);

        Assert.Equal(2, source.Downloads);
        Assert.Equal(_package, File.ReadAllBytes(staged.Package));
        Assert.True(File.Exists(staged.Manifest));
        Assert.True(File.Exists(staged.Signature));
    }

    [Fact]
    public async Task OneCallerCancellingLeavesTheOtherDownloadRunning()
    {
        var source = new BlockingSource(Folder());
        using var service = Create(source);
        var offer = await Offer(service);
        using var cancelA = new CancellationTokenSource();
        var a = service.DownloadAsync(offer, null, cancelA.Token);
        var b = service.DownloadAsync(offer, null, CancellationToken.None);
        await source.Started.Task;

        await cancelA.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => a);
        source.Release.SetResult();
        var staged = await b;

        Assert.Equal(1, source.Downloads);
        Assert.Equal(_package, File.ReadAllBytes(staged.Package));
    }

    [Fact]
    public async Task WhenEveryCallerCancelsTheDownloadStopsAndClearsUp()
    {
        var source = new BlockingSource(Folder());
        using var service = Create(source);
        var offer = await Offer(service);
        using var cancelA = new CancellationTokenSource();
        using var cancelB = new CancellationTokenSource();
        var a = service.DownloadAsync(offer, null, cancelA.Token);
        var b = service.DownloadAsync(offer, null, cancelB.Token);
        await source.Started.Task;

        await cancelA.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => a);
        Assert.True(Directory.Exists(Staged), "one caller is still waiting");
        await cancelB.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => b);

        await Wait.Until(() => !Directory.Exists(Staged), "the staged files to be removed");
        Assert.Equal(1, source.Downloads);
    }

    [Fact]
    public async Task AFailedDownloadReachesEveryWaiter()
    {
        var failure = new IOException("disk full");
        var source = new BlockingSource(Folder(), failure);
        using var service = Create(source);
        var offer = await Offer(service);
        var a = service.DownloadAsync(offer, null, CancellationToken.None);
        var b = service.DownloadAsync(offer, null, CancellationToken.None);
        await source.Started.Task;

        source.Release.SetResult();

        Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => a));
        Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => b));
        Assert.Equal(1, source.Downloads);
        await Wait.Until(() => !Directory.Exists(Staged), "the staged files to be removed");
    }

    [Fact]
    public async Task AThrowingOfferedSubscriberDoesNotFailTheCheck()
    {
        using var service = Create(Folder());
        var other = 0;
        service.Offered += _ => throw new InvalidOperationException("boom");
        service.Offered += _ => other++;

        var result = await service.CheckNowAsync(CancellationToken.None);

        Assert.IsType<CheckResult.Available>(result);
        Assert.Equal(1, other);
        Assert.Equal("update", Assert.Single(_logged).Category);
    }

    [Fact]
    public void HandOffPassesTheInstallFolderAndPid()
    {
        var launcher = new FakeLauncher();
        using var service = Create(Folder(), launcher: launcher);

        Assert.True(service.HandOff(new StagedUpdate(Next, "p.zip", "m.json", "m.sig"), 4242));

        var (args, install) = Assert.Single(launcher.Launches);
        Assert.Equal(_install, install);
        Assert.Equal(new UpdaterArgs(UpdaterMode.Update, Install: _install, Package: "p.zip", Manifest: "m.json",
            Signature: "m.sig", Pid: 4242), args);
    }

    [Fact]
    public void HandOffReturnsFalseWhenTheLauncherDoes()
    {
        using var service = Create(Folder(), launcher: new FakeLauncher(result: false));

        Assert.False(service.HandOff(new StagedUpdate(Next, "p.zip", "m.json", "m.sig"), 1));
    }
}
