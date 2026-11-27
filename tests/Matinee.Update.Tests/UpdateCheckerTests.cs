namespace Matinee.Update.Tests;

public class UpdateCheckerTests
{
    private sealed class MemorySource(Dictionary<string, byte[]> files) : IUpdateSource
    {
        public Task<byte[]> ReadAsync(string name, long maxBytes, CancellationToken ct) =>
            files.TryGetValue(name, out var bytes) ? Task.FromResult(bytes) : throw new FileNotFoundException(name);

        public Task DownloadAsync(string name, string destination, long expectedSize, IProgress<double>? progress, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private static Task<CheckResult> Check(string manifestVersion, AppVersion current, bool withWinPackage = true,
        bool tamper = false, bool omit = false, string platform = "win-x64", bool withInstaller = true)
    {
        var (json, signature, pem) = TestSigning.Sign(TestSigning.Manifest(manifestVersion, withWinPackage, withInstaller));
        if (tamper) json[^3] ^= 1;
        var files = omit
            ? new Dictionary<string, byte[]>()
            : new Dictionary<string, byte[]> { ["release.json"] = json, ["release.json.sig"] = signature };
        return new UpdateChecker(new MemorySource(files), pem).CheckAsync(current, platform, CancellationToken.None);
    }

    [Fact]
    public async Task NewerVersionWithPackageIsAvailable()
    {
        var result = await Check("0.7.0", new AppVersion(0, 6, 0));

        var available = Assert.IsType<CheckResult.Available>(result);
        Assert.Equal(new AppVersion(0, 7, 0), available.Manifest.Version);
        Assert.Equal("Matinee-0.7.0-win-x64.zip", available.Package.File);
        Assert.Equal("Matinee-0.7.0-win-x64-setup.exe", available.Package.Installer?.File);
        Assert.NotEmpty(available.ManifestBytes);
        Assert.NotEmpty(available.Signature);
    }

    [Fact]
    public async Task SameVersionIsUpToDate()
    {
        var result = await Check("0.6.0", new AppVersion(0, 6, 0));

        Assert.Equal(new CheckResult.UpToDate(new AppVersion(0, 6, 0)), result);
    }

    [Fact]
    public async Task OlderVersionIsUpToDate()
    {
        var result = await Check("0.5.0", new AppVersion(0, 6, 0));

        Assert.Equal(new CheckResult.UpToDate(new AppVersion(0, 6, 0)), result);
    }

    [Fact]
    public async Task NewerVersionWithoutThisPlatformIsUpToDate()
    {
        var result = await Check("0.7.0", new AppVersion(0, 6, 0), withWinPackage: false);

        Assert.Equal(new CheckResult.UpToDate(new AppVersion(0, 6, 0)), result);
    }

    [Fact]
    public async Task AReleaseWithoutAnInstallerIsNotOffered()
    {
        var result = await Check("0.7.0", new AppVersion(0, 6, 0), withInstaller: false);

        Assert.Equal(new CheckResult.UpToDate(new AppVersion(0, 6, 0)), result);
    }

    [Fact]
    public async Task MissingManifestFails() =>
        Assert.IsType<CheckResult.Failed>(await Check("0.7.0", new AppVersion(0, 6, 0), omit: true));

    [Fact]
    public async Task BadSignatureFails()
    {
        var result = await Check("0.7.0", new AppVersion(0, 6, 0), tamper: true);

        var failed = Assert.IsType<CheckResult.Failed>(result);
        Assert.Equal("signature", failed.Reason);
    }

    [Fact]
    public async Task ATimeoutIsAFailureNotACancel()
    {
        var source = new TimeoutSource();

        var result = await new UpdateChecker(source, "pem").CheckAsync(new AppVersion(0, 6, 0), "win-x64", CancellationToken.None);

        Assert.IsType<CheckResult.Failed>(result);
    }

    [Fact]
    public async Task ACallerCancelStillPropagates()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new UpdateChecker(new CancelSource(), "pem").CheckAsync(new AppVersion(0, 6, 0), "win-x64", cts.Token));
    }

    private sealed class TimeoutSource : IUpdateSource
    {
        public Task<byte[]> ReadAsync(string name, long maxBytes, CancellationToken ct) => throw new TaskCanceledException("timeout");

        public Task DownloadAsync(string name, string destination, long expectedSize, IProgress<double>? progress, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class CancelSource : IUpdateSource
    {
        public Task<byte[]> ReadAsync(string name, long maxBytes, CancellationToken ct) => throw new OperationCanceledException(ct);

        public Task DownloadAsync(string name, string destination, long expectedSize, IProgress<double>? progress, CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
