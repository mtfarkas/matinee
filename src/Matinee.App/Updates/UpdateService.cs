using Matinee.Update;

namespace Matinee.App.Updates;

/// <summary>Why an available update can't simply be installed from this copy of Matinee.</summary>
public enum UpdateBlocker
{
    None,

    /// <summary>The install folder isn't writable by this user; the updater has to ask for admin rights.</summary>
    NeedsAdmin,

    /// <summary>Matinee is running from a temp folder (an unextracted zip).</summary>
    RunningFromZip,

    /// <summary>Matinee's folder holds other things too (or is a pre-file-list install); swapping it would take them along.</summary>
    SharedFolder,
}

/// <summary>
/// An update the user can be offered: the signed check result and what, if anything, stops it being installed from
/// here. <see cref="Manual"/> when it answers the user's own "Check for updates".
/// </summary>
public sealed record UpdateOffer(AppVersion Version, UpdateBlocker Blocker, CheckResult.Available Check, bool Manual = false);

/// <summary>A downloaded, verified package with the signed manifest and signature that came with it, ready for the updater.</summary>
public sealed record StagedUpdate(AppVersion Version, string Package, string Manifest, string Signature);

/// <summary>Starts the updater exe for a staged update.</summary>
public interface IUpdaterLauncher
{
    /// <summary>False if another update is already running for this folder, or the updater couldn't be started.</summary>
    bool TryLaunch(UpdaterArgs args, string installFolder);
}

/// <summary>
/// Checks for updates (10 s after <see cref="Start"/>, then every 24 h, or on demand), downloads and verifies the
/// package, and hands it to the updater. A check or a download that is already running is joined, not repeated.
/// </summary>
public sealed class UpdateService(
    UpdateChecker checker,
    IUpdateSource source,
    AppVersion current,
    string platform,
    string installFolder,
    string dataDirectory,
    string tempPath,
    IUpdaterLauncher launcher,
    TimeProvider time,
    Action<string, Exception> log) : IDisposable
{
    public static readonly TimeSpan FirstCheckDelay = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);

    /// <summary>The <see cref="UpdateCheckException"/> message of a download refused because an updater is running for this install.</summary>
    public const string Busy = "busy";

    private const string LogCategory = "update";

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Flight<CheckResult>> _checks = [];
    private readonly Dictionary<AppVersion, Flight<StagedUpdate>> _downloads = [];
    private ITimer? _timer;

    /// <summary>Raised (on whatever thread ran the check) when a check finds an update, automatic or manual.</summary>
    public event Action<UpdateOffer>? Offered;

    /// <summary>Begins the schedule: a check after <see cref="FirstCheckDelay"/>, then every <see cref="CheckInterval"/>. Failures are only logged.</summary>
    public void Start()
    {
        lock (_gate)
        {
            _timer ??= time.CreateTimer(_ => _ = CheckInBackgroundAsync(), null, FirstCheckDelay, CheckInterval);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _timer?.Dispose();
            _timer = null;
        }
    }

    private async Task CheckInBackgroundAsync()
    {
        try
        {
            if (await CheckNowAsync(CancellationToken.None).ConfigureAwait(false) is CheckResult.Failed failed)
                log(LogCategory, new UpdateCheckException(failed.Reason));
        }
        catch (Exception e)
        {
            // Nobody awaits this: a failed background check must end up in the log, not on the finalizer thread.
            log(LogCategory, e);
        }
    }

    /// <summary>Checks now. Callers that arrive while a check is running share its result (and its single <see cref="Offered"/>).</summary>
    public Task<CheckResult> CheckNowAsync(CancellationToken ct) =>
        Share(_checks, "check", CheckAsync, ct);

    /// <summary>
    /// The user's "Check for updates": checks as <see cref="CheckNowAsync"/> does, and offers an update it finds once
    /// more as <see cref="UpdateOffer.Manual"/>, so a banner hidden with "Later" shows it again.
    /// </summary>
    public async Task<CheckResult> CheckForUserAsync(CancellationToken ct)
    {
        var result = await CheckNowAsync(ct).ConfigureAwait(false);
        if (result is CheckResult.Available available)
            Raise(new UpdateOffer(available.Manifest.Version, ComputeBlocker(), available, Manual: true));
        return result;
    }

    private async Task<CheckResult> CheckAsync(CancellationToken ct)
    {
        var result = await checker.CheckAsync(current, platform, ct).ConfigureAwait(false);
        if (result is CheckResult.Available available)
            Raise(new UpdateOffer(available.Manifest.Version, ComputeBlocker(), available));
        return result;
    }

    // A subscriber that throws must not turn a successful check into a failed one for everyone waiting on it.
    private void Raise(UpdateOffer offer)
    {
        if (Offered is not { } handlers) return;
        foreach (var handler in handlers.GetInvocationList().Cast<Action<UpdateOffer>>())
        {
            try { handler(offer); }
            catch (Exception e) { log(LogCategory, e); }
        }
    }

    private UpdateBlocker ComputeBlocker()
    {
        if (InstallFolder.IsUnderTemp(installFolder, tempPath)) return UpdateBlocker.RunningFromZip;
        if (InstallFolder.Inspect(installFolder) != FolderKind.Matinee) return UpdateBlocker.SharedFolder;
        if (!InstallFolder.IsWritable(installFolder)) return UpdateBlocker.NeedsAdmin;
        return UpdateBlocker.None;
    }

    /// <summary>
    /// Downloads the offer's package to <c>&lt;data&gt;\updates\&lt;version&gt;\</c>, verifies it against the signed
    /// manifest and writes the manifest and signature beside it. Callers for the same version share one download
    /// (only the first one's <paramref name="progress"/> is reported to); it is cancelled once every caller has
    /// cancelled. Any failure deletes the folder and is thrown to every caller. While an updater holds this install's
    /// <see cref="UpdateLock"/> nothing is touched: it throws <see cref="UpdateCheckException"/> (<see cref="Busy"/>).
    /// </summary>
    public Task<StagedUpdate> DownloadAsync(UpdateOffer offer, IProgress<double>? progress, CancellationToken ct) =>
        Share(_downloads, offer.Version, token => StageAsync(offer, progress, token), ct);

    private async Task<StagedUpdate> StageAsync(UpdateOffer offer, IProgress<double>? progress, CancellationToken ct)
    {
        var package = offer.Check.Package;
        var folder = Path.Combine(dataDirectory, "updates", offer.Version.ToString());
        // An updater for this install may be installing from that very folder: leave it alone.
        if (UpdateLock.IsHeld(installFolder)) throw new UpdateCheckException(Busy);
        try
        {
            // The manifest is signed, but the name still ends up in a path: it must be a file name and nothing more.
            if (package.File.Length == 0 || Path.GetFileName(package.File) != package.File)
                throw new UpdateCheckException("package");

            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            Directory.CreateDirectory(folder);

            var zip = Path.Combine(folder, package.File);
            await source.DownloadAsync(package.File, zip, package.Size, progress, ct).ConfigureAwait(false);
            PackageCheck.Verify(zip, package);

            var manifest = Path.Combine(folder, UpdateChecker.ManifestName);
            var signature = Path.Combine(folder, UpdateChecker.SignatureName);
            await File.WriteAllBytesAsync(manifest, offer.Check.ManifestBytes, ct).ConfigureAwait(false);
            await File.WriteAllBytesAsync(signature, offer.Check.Signature, ct).ConfigureAwait(false);
            return new StagedUpdate(offer.Version, zip, manifest, signature);
        }
        catch
        {
            try { Directory.Delete(folder, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>True while an updater holds this install's <see cref="UpdateLock"/> (from this window or another).</summary>
    public bool IsUpdating => UpdateLock.IsHeld(installFolder);

    /// <summary>
    /// Starts the updater for a staged update. False if it couldn't be started, or an updater is already running for
    /// this install; the app then keeps running.
    /// </summary>
    public bool HandOff(StagedUpdate staged, int pid) =>
        !UpdateLock.IsHeld(installFolder) && launcher.TryLaunch(
            new UpdaterArgs(UpdaterMode.Update, Install: installFolder, Package: staged.Package,
                Manifest: staged.Manifest, Signature: staged.Signature, Pid: pid),
            installFolder);

    private sealed class Flight<T>
    {
        public required Task<T> Task { get; set; }
        public CancellationTokenSource Cancel { get; } = new();
        public int Waiters { get; set; }
    }

    /// <summary>
    /// Runs <paramref name="work"/> once per key at a time; later callers join it. The work isn't tied to any one
    /// caller's token: each caller stops waiting on its own, and the work is cancelled when no caller is left.
    /// </summary>
    private async Task<T> Share<TKey, T>(Dictionary<TKey, Flight<T>> flights, TKey key,
        Func<CancellationToken, Task<T>> work, CancellationToken ct) where TKey : notnull
    {
        Flight<T> flight = null!;
        while (true)
        {
            Flight<T>? cancelled = null;
            lock (_gate)
            {
                // A flight whose last caller walked away is still winding down (and cleaning up after itself). A
                // new one must not start until that is over, or the two would fight over the same files.
                if (flights.TryGetValue(key, out var existing) && existing.Cancel.IsCancellationRequested)
                    cancelled = existing;
                else
                    flight = Join(flights, key, work);
            }

            if (cancelled is null) break;
            try
            {
                await cancelled.Task.WaitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // How the old one ended doesn't matter; only that it has.
            }
        }

        try
        {
            return await flight.Task.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            lock (_gate)
            {
                if (--flight.Waiters == 0) flight.Cancel.Cancel();
            }

            throw;
        }
    }

    // Called with the lock held: joins the running flight or starts one, and counts the caller as a waiter.
    private Flight<T> Join<TKey, T>(Dictionary<TKey, Flight<T>> flights, TKey key,
        Func<CancellationToken, Task<T>> work) where TKey : notnull
    {
        if (!flights.TryGetValue(key, out var flight))
        {
            var created = flight = new Flight<T> { Task = null! };
            flights[key] = created;
            created.Task = Task.Run(async () =>
            {
                try
                {
                    return await work(created.Cancel.Token).ConfigureAwait(false);
                }
                finally
                {
                    lock (_gate)
                    {
                        if (flights.TryGetValue(key, out var live) && ReferenceEquals(live, created))
                            flights.Remove(key);
                    }
                }
            });
        }

        flight.Waiters++;
        return flight;
    }
}
