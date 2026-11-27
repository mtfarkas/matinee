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
            AppContext.BaseDirectory, dataDirectory, tempPath, new InnoInstallRecords(), new SetupLauncher(), OtherInstancesRunning, time, log, Uninstalling);
    }

    /// <summary>
    /// True while Matinee's uninstaller runs (its <see cref="InstallerIdentity.UninstallingMutex"/> exists). One that
    /// exists but can't be opened (an elevated uninstaller's) counts.
    /// </summary>
    [SupportedOSPlatform("windows")]
    private static bool Uninstalling()
    {
        try
        {
            if (!Mutex.TryOpenExisting(InstallerIdentity.UninstallingMutex, out var existing)) return false;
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
