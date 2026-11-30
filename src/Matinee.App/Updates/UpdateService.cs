using Matinee.Update;

namespace Matinee.App.Updates;

/// <summary>
/// An update the user can be offered: the signed check result and the kind of install it would be applied to.
/// <see cref="Manual"/> when it answers the user's own "Check for updates".
/// </summary>
public sealed record UpdateOffer(AppVersion Version, InstallKind Kind, CheckResult.Available Check, bool Manual = false);

/// <summary>
/// A downloaded, verified setup exe. <see cref="Attempted"/> when a setup for this version was started before (its
/// marker is beside it) and Matinee is still the older version: that setup didn't install.
/// </summary>
public sealed record StagedUpdate(AppVersion Version, string Setup, bool Attempted);

/// <summary>How the setup runs: <see cref="Restart"/> shows its progress and relaunches Matinee; <see cref="OnClose"/> runs unseen as Matinee exits.</summary>
public enum SetupMode { Restart, OnClose }

/// <summary>Starts a setup exe for this install.</summary>
public interface ISetupLauncher
{
    /// <summary>
    /// Null when it couldn't be started, or another setup holds this folder's <see cref="UpdateLock"/>. Otherwise the
    /// task completes with the setup's exit code.
    /// </summary>
    Task<int>? TryStart(string setup, IReadOnlyList<string> args, string installFolder);
}

/// <summary>
/// Checks for updates (10 s after <see cref="Start"/>, then every 24 h, or on demand), downloads and verifies the
/// setup exe, and starts it. A check or a download that is already running is joined, not repeated.
/// </summary>
public sealed class UpdateService(
    UpdateChecker checker,
    IUpdateSource source,
    AppVersion current,
    string platform,
    string installFolder,
    string dataDirectory,
    string tempPath,
    IInstallRecords records,
    ISetupLauncher launcher,
    Func<bool> otherInstancesRunning,
    TimeProvider time,
    Action<string, Exception> log,
    Func<bool>? uninstalling = null,
    Action<Task<int>>? untilSetupRuns = null,
    Func<bool>? setupRunning = null) : IDisposable
{
    public static readonly TimeSpan FirstCheckDelay = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);

    /// <summary>The <see cref="UpdateCheckException"/> message of a download refused because a setup is running for this install.</summary>
    public const string Busy = "busy";

    private const string LogCategory = "update";

    /// <summary>Written beside the setup just before it is started; see <see cref="StagedUpdate.Attempted"/>.</summary>
    private const string AttemptedMarker = "attempted";

    private const string SetupLog = "setup.log";

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Flight<CheckResult>> _checks = [];
    private readonly Dictionary<AppVersion, Flight<StagedUpdate>> _downloads = [];
    // What this run's offers said each version's setup must be: a staged file is only ever started against these.
    private readonly Dictionary<AppVersion, ManifestPackage> _installers = [];
    private ITimer? _timer;
    private StagedUpdate? _ready;
    private bool _setupStarted;

    /// <summary>
    /// What kind of install this is, worked out once from Inno's uninstall entries: it decides whether and how an
    /// update can be applied.
    /// </summary>
    public InstallKind Kind { get; } = InstallFolder.KindOf(installFolder, tempPath, records);

    /// <summary>Raised (on whatever thread ran the check) when a check finds an update, automatic or manual.</summary>
    public event Action<UpdateOffer>? Offered;

    /// <summary>
    /// Whether automatic checks are on, given the user's setting (null: never picked): the setting when there is one,
    /// otherwise what setup's "Check for updates automatically" box said (<see cref="IInstallRecords.UpdateChecksTurnedOff"/>;
    /// on for a portable copy).
    /// </summary>
    public bool AutomaticChecks(bool? setting) => setting ?? !records.UpdateChecksTurnedOff(Kind);

    private bool _started;
    private bool _disposed;

    /// <summary>
    /// Clears out the downloads of versions already installed, then, when <paramref name="automaticChecks"/>, begins
    /// the schedule: a check after <see cref="FirstCheckDelay"/>, then every <see cref="CheckInterval"/>. Failures are
    /// only logged. Only the first call does anything.
    /// </summary>
    public void Start(bool automaticChecks = true)
    {
        lock (_gate)
        {
            if (_started || _disposed) return;
            _started = true;
            if (automaticChecks) StartTimer();
        }

        CleanUp();
    }

    /// <summary>
    /// Turns the automatic schedule on (the first check <see cref="FirstCheckDelay"/> later) or off, after
    /// <see cref="Start"/>. A check already running finishes. "Check for updates" works either way.
    /// </summary>
    public void SetAutomaticChecks(bool on)
    {
        lock (_gate)
        {
            if (!_started || _disposed) return;
            if (on) StartTimer();
            else StopTimer();
        }
    }

    // Under _gate.
    private void StartTimer() =>
        _timer ??= time.CreateTimer(_ => _ = CheckInBackgroundAsync(), null, FirstCheckDelay, CheckInterval);

    // Under _gate.
    private void StopTimer()
    {
        _timer?.Dispose();
        _timer = null;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            StopTimer();
        }
    }

    private string UpdatesFolder => Path.Combine(dataDirectory, "updates");

    private string FolderFor(AppVersion version) => Path.Combine(UpdatesFolder, version.ToString());

    private string MarkerFor(AppVersion version) => Path.Combine(FolderFor(version), AttemptedMarker);

    // A setup for this version or an older one has done its work (this is that version, or a newer one): its download
    // can go. Anything else in the folder, a newer download or something that isn't a version, is left alone.
    private void CleanUp()
    {
        try
        {
            if (!Directory.Exists(UpdatesFolder)) return;
            foreach (var folder in Directory.EnumerateDirectories(UpdatesFolder))
            {
                if (!AppVersion.TryParse(Path.GetFileName(folder), out var version) || version.CompareTo(current) > 0)
                    continue;
                try
                {
                    Directory.Delete(folder, recursive: true);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    log(LogCategory, e);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log(LogCategory, e);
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
        Share(_checks, "check", (token, _) => CheckAsync(token), null, ct);

    /// <summary>
    /// The user's "Check for updates": checks as <see cref="CheckNowAsync"/> does, and offers an update it finds once
    /// more as <see cref="UpdateOffer.Manual"/>, so a banner hidden with "Later" shows it again.
    /// </summary>
    public async Task<CheckResult> CheckForUserAsync(CancellationToken ct)
    {
        var result = await CheckNowAsync(ct).ConfigureAwait(false);
        if (result is CheckResult.Available available)
            Raise(new UpdateOffer(available.Manifest.Version, Kind, available, Manual: true));
        return result;
    }

    private async Task<CheckResult> CheckAsync(CancellationToken ct)
    {
        var result = await checker.CheckAsync(current, platform, ct).ConfigureAwait(false);
        if (result is CheckResult.Available available)
            Raise(new UpdateOffer(available.Manifest.Version, Kind, available));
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

    /// <summary>
    /// The offer's setup exe and where it is staged. Remembers the setup as this run's for its version, which is what
    /// <see cref="StartSetup"/> checks against. Throws <see cref="UpdateCheckException"/> ("package") when there is no
    /// setup or its name isn't a bare file name.
    /// </summary>
    private (ManifestPackage Installer, string Path) Locate(UpdateOffer offer)
    {
        // The manifest is signed, but the name still ends up in a path: it must be a file name and nothing more.
        if (offer.Check.Package.Installer is not { } installer
            || installer.File.Length == 0 || Path.GetFileName(installer.File) != installer.File)
            throw new UpdateCheckException("package");
        lock (_gate) _installers[offer.Version] = installer;
        return (installer, Path.Combine(FolderFor(offer.Version), installer.File));
    }

    private static bool Verifies(string path, ManifestPackage expected)
    {
        try
        {
            PackageCheck.Verify(path, expected);
            return true;
        }
        catch (UpdateCheckException)
        {
            return false;
        }
    }

    private StagedUpdate Staged(AppVersion version, string setup) => new(version, setup, File.Exists(MarkerFor(version)));

    /// <summary>The verified setup already staged for <paramref name="offer"/>, or null. Downloads nothing.</summary>
    public StagedUpdate? FindStaged(UpdateOffer offer)
    {
        if (Kind == InstallKind.Portable) return null;
        var (installer, path) = Locate(offer);
        return Verifies(path, installer) ? Staged(offer.Version, path) : null;
    }

    /// <summary>
    /// Downloads the offer's setup exe to <c>&lt;data&gt;\updates\&lt;version&gt;\</c> and verifies it against the
    /// signed manifest; a setup already there that verifies is used as it is. Callers for the same version share one
    /// download, and each one's <paramref name="progress"/> hears it (one that joins late hears the latest figure at
    /// once); it is cancelled once every caller has cancelled. Any failure deletes the partial setup and is thrown to every caller. While a setup holds this
    /// install's <see cref="UpdateLock"/> nothing is touched: it throws <see cref="UpdateCheckException"/>
    /// (<see cref="Busy"/>). A portable copy isn't updated by setup: <see cref="UpdateCheckException"/> ("package").
    /// </summary>
    public Task<StagedUpdate> DownloadAsync(UpdateOffer offer, IProgress<double>? progress, CancellationToken ct) =>
        Share(_downloads, offer.Version, (token, shared) => StageAsync(offer, shared, token), progress, ct);

    private async Task<StagedUpdate> StageAsync(UpdateOffer offer, IProgress<double>? progress, CancellationToken ct)
    {
        if (Kind == InstallKind.Portable) throw new UpdateCheckException("package");
        var (installer, setup) = Locate(offer);
        // A setup for this install may be running from that very file: leave it alone.
        if (UpdateLock.IsHeld(installFolder)) throw new UpdateCheckException(Busy);

        if (!Verifies(setup, installer))
        {
            try
            {
                // A file that doesn't match is replaced; the marker and log of an earlier attempt stay.
                Directory.CreateDirectory(FolderFor(offer.Version));
                File.Delete(setup);
                await source.DownloadAsync(installer.File, setup, installer.Size, progress, ct).ConfigureAwait(false);
                PackageCheck.Verify(setup, installer);
            }
            catch
            {
                RemoveFailedDownload(setup);
                throw;
            }
        }

        var staged = Staged(offer.Version, setup);
        lock (_gate) _ready = staged;
        return staged;
    }

    private static void RemoveFailedDownload(string setup)
    {
        try
        {
            File.Delete(setup);
            File.Delete(setup + ".part");
            var folder = Path.GetDirectoryName(setup)!;
            if (InstallFolder.IsEmptyOrMissing(folder)) Directory.Delete(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>True while a setup holds this install's <see cref="UpdateLock"/> (started from this window or another).</summary>
    public bool IsUpdating => UpdateLock.IsHeld(installFolder);

    /// <summary>
    /// Starts the staged setup: checks it once more against this run's offer (and keeps it open, so it can't be
    /// replaced, until the process has started), writes the attempted marker, and starts it. Null, with no marker left,
    /// when it doesn't verify, this run has no offer for it, or it couldn't be started (another setup is running for
    /// this install, say). The task completes with the setup's exit code.
    /// </summary>
    public Task<int>? StartSetup(StagedUpdate staged, SetupMode mode)
    {
        if (Kind == InstallKind.Portable) return null;
        ManifestPackage? installer;
        lock (_gate) _installers.TryGetValue(staged.Version, out installer);
        if (installer is null) return null;

        var setup = Path.Combine(FolderFor(staged.Version), installer.File);
        var marker = MarkerFor(staged.Version);
        try
        {
            using var verified = PackageCheck.OpenVerified(setup, installer);
            File.WriteAllBytes(marker, []);
            var running = launcher.TryStart(setup, ArgumentsFor(mode, staged.Version), installFolder);
            if (running is null)
            {
                File.Delete(marker);
                return null;
            }

            lock (_gate) _setupStarted = true;
            return running;
        }
        catch (Exception e) when (e is UpdateCheckException or IOException or UnauthorizedAccessException)
        {
            log(LogCategory, e);
            try { File.Delete(marker); }
            catch (Exception again) when (again is IOException or UnauthorizedAccessException) { }
            return null;
        }
    }

    private List<string> ArgumentsFor(SetupMode mode, AppVersion version)
    {
        var logFile = "/LOG=" + Path.Combine(FolderFor(version), SetupLog);
        return mode == SetupMode.Restart
            ? ["/SILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/CLOSEAPPLICATIONS",
                Kind == InstallKind.AllUsers ? "/ALLUSERS" : "/CURRENTUSER", logFile, "/RELAUNCH"]
            // Only ever for a per-user install (InstallOnClose), so never an admin prompt after the window has gone.
            : ["/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/CLOSEAPPLICATIONS", "/CURRENTUSER", logFile];
    }

    /// <summary>
    /// Matinee is closing: starts the update downloaded this run, unseen, and returns true; false (nothing started)
    /// unless this is a per-user install, the setup hasn't been tried before, no other Matinee window from this folder
    /// is open, and no setup was started this run already. The install is looked at again first: one uninstalled
    /// while Matinee was open (no uninstaller, or its uninstall entry gone or naming another folder) gets nothing,
    /// and so does a close while the uninstaller runs (<c>uninstalling</c>: its
    /// <see cref="InstallerIdentity.UninstallingMutex"/> exists), which asks for Matinee to be closed, and so does a close
    /// while any Matinee setup runs (<c>setupRunning</c>: its <see cref="InstallerIdentity.SetupMutex"/> exists; one run
    /// by hand or by winget, which asked for the close). Restart to update never comes here. Once the setup is
    /// started, <c>untilSetupRuns</c> holds Matinee back a moment, until setup holds its own mutex: an uninstaller
    /// started meanwhile then waits for that setup, not only for Matinee.
    /// </summary>
    public bool InstallOnClose()
    {
        StagedUpdate? ready;
        lock (_gate)
        {
            if (_setupStarted) return false;
            ready = _ready;
        }

        if (ready is null || Kind != InstallKind.PerUser || ready.Attempted || File.Exists(MarkerFor(ready.Version)))
            return false;
        if (otherInstancesRunning()) return false;
        if (uninstalling?.Invoke() == true) return false;
        if (setupRunning?.Invoke() == true) return false;
        if (InstallFolder.KindOf(installFolder, tempPath, records) != InstallKind.PerUser) return false;
        if (StartSetup(ready, SetupMode.OnClose) is not { } running) return false;
        untilSetupRuns?.Invoke(running);
        return true;
    }

    /// <summary>Forgets that a setup for this version was tried, so it can be started again (Retry).</summary>
    public void ClearAttempt(StagedUpdate staged)
    {
        try
        {
            File.Delete(MarkerFor(staged.Version));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log(LogCategory, e);
        }
    }

    private sealed class Flight<T>
    {
        public required Task<T> Task { get; set; }
        public CancellationTokenSource Cancel { get; } = new();
        public int Waiters { get; set; }
        public ProgressFan Progress { get; } = new();
    }

    /// <summary>Hands a shared download's progress to every caller waiting on it; one that joins late hears the latest figure at once.</summary>
    private sealed class ProgressFan : IProgress<double>
    {
        private readonly Lock _gate = new();
        private readonly List<IProgress<double>> _listeners = [];
        private double? _last;

        public void Add(IProgress<double> listener)
        {
            double? last;
            lock (_gate)
            {
                _listeners.Add(listener);
                last = _last;
            }

            if (last is { } value) listener.Report(value);
        }

        public void Remove(IProgress<double> listener)
        {
            lock (_gate) _listeners.Remove(listener);
        }

        public void Report(double value)
        {
            IProgress<double>[] listeners;
            lock (_gate)
            {
                _last = value;
                listeners = [.. _listeners];
            }

            foreach (var listener in listeners) listener.Report(value);
        }
    }

    /// <summary>
    /// Runs <paramref name="work"/> once per key at a time; later callers join it. The work isn't tied to any one
    /// caller's token: each caller stops waiting on its own, and the work is cancelled when no caller is left. The work
    /// reports progress to the flight, which passes it on to every caller's <paramref name="progress"/>.
    /// </summary>
    private async Task<T> Share<TKey, T>(Dictionary<TKey, Flight<T>> flights, TKey key,
        Func<CancellationToken, IProgress<double>, Task<T>> work, IProgress<double>? progress, CancellationToken ct)
        where TKey : notnull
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

        if (progress is not null) flight.Progress.Add(progress);
        try
        {
            return await flight.Task.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (progress is not null) flight.Progress.Remove(progress);
            lock (_gate)
            {
                if (--flight.Waiters == 0) flight.Cancel.Cancel();
            }

            throw;
        }
    }

    // Called with the lock held: joins the running flight or starts one, and counts the caller as a waiter.
    private Flight<T> Join<TKey, T>(Dictionary<TKey, Flight<T>> flights, TKey key,
        Func<CancellationToken, IProgress<double>, Task<T>> work) where TKey : notnull
    {
        if (!flights.TryGetValue(key, out var flight))
        {
            var created = flight = new Flight<T> { Task = null! };
            flights[key] = created;
            created.Task = Task.Run(async () =>
            {
                try
                {
                    return await work(created.Cancel.Token, created.Progress).ConfigureAwait(false);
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
