using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.Versioning;
using Matinee.Update;

namespace Matinee.App.Updates;

/// <summary>Builds the real update service for this machine: the default (or <c>MATINEE_UPDATE_SOURCE</c>) release source, the trusted key and the running install.</summary>
public static class UpdateServiceFactory
{
    public const string SourceVariable = "MATINEE_UPDATE_SOURCE";
    public const string Platform = "win-x64";

    /// <summary>How long Matinee, closing, waits for the setup it started on close to hold its own mutex.</summary>
    internal static readonly TimeSpan SetupTakeOverLimit = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan SetupTakeOverPoll = TimeSpan.FromMilliseconds(25);

    /// <returns>Null when this isn't Windows or the running version isn't a release version (nothing to compare with).</returns>
    public static UpdateService? CreateForCurrentUser(string dataDirectory, TimeProvider time, Action<string, Exception> log)
    {
        if (!OperatingSystem.IsWindows()) return null;
        return Create(dataDirectory, time, log);
    }

    [SupportedOSPlatform("windows")]
    private static UpdateService? Create(string dataDirectory, TimeProvider time, Action<string, Exception> log)
    {
        var informational = typeof(UpdateServiceFactory).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion.Split('+')[0];
        if (!AppVersion.TryParse(informational, out var current)) return null;

        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        var source = UpdateSources.Resolve(Environment.GetEnvironmentVariable(SourceVariable), http);
        var tempPath = Path.GetTempPath();
        return new UpdateService(new UpdateChecker(source, TrustedKey.Pem), source, current, Platform,
            AppContext.BaseDirectory, dataDirectory, tempPath, new InnoInstallRecords(), new SetupLauncher(), OtherInstancesRunning, time, log,
            () => MutexExists(InstallerIdentity.UninstallingMutex),
            running => _ = WaitForSetupToTakeOver(running, () => MutexExists(InstallerIdentity.SetupMutex), SetupTakeOverLimit),
            () => MutexExists(InstallerIdentity.SetupMutex));
    }

    /// <summary>
    /// Matinee is closing and has just started its on-close setup: waits until that setup holds its
    /// <see cref="InstallerIdentity.SetupMutex"/> (<paramref name="setupRunning"/>), the setup has ended, or
    /// <paramref name="limit"/> has passed. Until setup holds it, Matinee's own <see cref="InstallerIdentity.RunningMutex"/>
    /// is all that makes an uninstaller started meanwhile wait. Matinee never creates the setup's mutex itself (setup
    /// would then refuse to run). True once setup holds it.
    /// </summary>
    internal static bool WaitForSetupToTakeOver(Task<int> running, Func<bool> setupRunning, TimeSpan limit)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            if (setupRunning()) return true;
            if (running.IsCompleted || clock.Elapsed >= limit) return false;
            // Wakes early when the setup ends.
            ((IAsyncResult)running).AsyncWaitHandle.WaitOne(SetupTakeOverPoll);
        }
    }

    /// <summary>
    /// True while a mutex of this name exists (the uninstaller's or setup's). One that exists but can't be opened (an
    /// elevated uninstaller's or setup's) counts.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static bool MutexExists(string name)
    {
        try
        {
            if (!Mutex.TryOpenExisting(name, out var existing)) return false;
            existing.Dispose();
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or WaitHandleCannotBeOpenedException or IOException)
        {
            return true;
        }
    }

    /// <summary>True when another Matinee.exe from this same file is running (another window of this install).</summary>
    [SupportedOSPlatform("windows")]
    private static bool OtherInstancesRunning()
    {
        var self = Environment.ProcessPath;
        var processes = Process.GetProcessesByName("Matinee");
        try
        {
            foreach (var process in processes)
            {
                if (process.Id == Environment.ProcessId) continue;
                try
                {
                    if (string.Equals(process.MainModule?.FileName, self, StringComparison.OrdinalIgnoreCase)) return true;
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    // Gone already, or another user's (elevated) process we may not read: not one of ours to wait for.
                }
            }

            return false;
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }
}
