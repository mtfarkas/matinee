using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Matinee.Update;

namespace Matinee.App.Updates;

/// <summary>The name of the mutex that lets one update run per install folder.</summary>
internal static class UpdateMutex
{
    /// <summary><c>Local\Matinee.Update.&lt;16 hex&gt;</c>, from the SHA-256 of the lower-cased full path.</summary>
    public static string NameFor(string installFolder)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installFolder)).ToLowerInvariant();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(full));
        return @"Local\Matinee.Update." + Convert.ToHexStringLower(hash.AsSpan(0, 8));
    }
}

/// <summary>
/// Copies the updater out of the install folder (so the folder can be swapped while it runs) and starts the copy. The
/// per-folder mutex is held until that process exits, so a second window can't start a second update.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class UpdaterLauncher(string tempPath) : IUpdaterLauncher
{
    public const string UpdaterExe = "Matinee.Updater.exe";

    public bool TryLaunch(UpdaterArgs args, string installFolder)
    {
        // Created without taking ownership, so no thread has to be kept to release it: the name stays taken while
        // this handle is open, and the OS closes it if the app exits first.
        Mutex? mutex = null;
        string? copyFolder = null;
        var handedOver = false;
        try
        {
            mutex = new Mutex(false, UpdateMutex.NameFor(installFolder), out var created);
            if (!created) return false;

            copyFolder = Path.Combine(tempPath, "Matinee-updater-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(copyFolder);
            var exe = Path.Combine(copyFolder, UpdaterExe);
            File.Copy(Path.Combine(installFolder, UpdaterExe), exe);

            var info = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = copyFolder };
            foreach (var arg in args.ToArgs()) info.ArgumentList.Add(arg);

            var process = Process.Start(info);
            if (process is null) return false;

            // From here the updater process owns the mutex and its folder: they go when it exits.
            handedOver = true;
            var held = mutex;
            process.EnableRaisingEvents = true;
            process.Exited += (_, _) =>
            {
                held.Dispose();
                process.Dispose();
            };
            if (process.HasExited) held.Dispose();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException
                                      or System.ComponentModel.Win32Exception or WaitHandleCannotBeOpenedException)
        {
            // Including a mutex another (elevated) session created that this one may not open: no update from here.
            return false;
        }
        finally
        {
            if (!handedOver)
            {
                mutex?.Dispose();
                if (copyFolder is not null)
                {
                    try { Directory.Delete(copyFolder, recursive: true); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                }
            }
        }
    }
}
