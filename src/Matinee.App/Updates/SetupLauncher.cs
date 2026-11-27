using System.Diagnostics;
using System.Runtime.Versioning;
using Matinee.Update;

namespace Matinee.App.Updates;

/// <summary>
/// Starts a staged setup exe where it lies, unelevated (setup raises its own UAC prompt when it needs one, so it keeps
/// the user who clicked as its original user). Matinee keeps the per-folder <see cref="UpdateLock"/> name open until
/// that process exits, or until Matinee does (the handle is Matinee's: setup closing Matinee releases it), so a second
/// window can't start a second setup for the same install while both run.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SetupLauncher : ISetupLauncher
{
    public Task<int>? TryStart(string setup, IReadOnlyList<string> args, string installFolder)
    {
        // Created without taking ownership, so no thread has to be kept to release it: the name stays taken while
        // this handle is open, and the OS closes it if the app exits first.
        Mutex? mutex = null;
        Process? process = null;
        var handedOver = false;
        try
        {
            mutex = new Mutex(false, UpdateLock.NameFor(installFolder), out var created);
            if (!created) return null;

            var info = new ProcessStartInfo(setup)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(setup)!,
            };
            foreach (var arg in args) info.ArgumentList.Add(arg);

            var exited = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            var held = mutex;
            var started = process = new Process { StartInfo = info, EnableRaisingEvents = true };
            // Raised once the process has gone, even when that is before Start returns.
            started.Exited += (_, _) =>
            {
                var code = started.ExitCode;
                held.Dispose();
                started.Dispose();
                exited.TrySetResult(code);
            };
            if (!started.Start()) return null;

            // From here the Exited handler disposes the handle: the name goes when the setup exits, or with Matinee.
            handedOver = true;
            return exited.Task;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException
                                      or System.ComponentModel.Win32Exception or WaitHandleCannotBeOpenedException)
        {
            // Including a mutex another (elevated) session created that this one may not open: no update from here.
            return null;
        }
        finally
        {
            if (!handedOver)
            {
                process?.Dispose();
                mutex?.Dispose();
            }
        }
    }
}
