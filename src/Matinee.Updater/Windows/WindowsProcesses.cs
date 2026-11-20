using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using static Matinee.Updater.Windows.Native;

namespace Matinee.Updater.Windows;

/// <summary>Processes on Windows. Everything is started with <c>UseShellExecute = false</c> from this (unelevated) process, so never elevated.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsProcesses : IProcesses
{
    public bool WaitForExit(int pid, TimeSpan timeout)
    {
        Process process;
        try
        {
            process = Process.GetProcessById(pid);
        }
        catch (ArgumentException)
        {
            return true; // Not running.
        }
        using (process)
        {
            try
            {
                return process.WaitForExit(timeout);
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException)
            {
                // Can't be waited on: still running, as far as we can tell, unless it has gone already.
                return HasExited(process);
            }
        }
    }

    public IReadOnlyList<int> RunningFrom(string folder, string exeName)
    {
        var exe = Path.Combine(UpdateFlow.FullPath(folder), exeName);
        var found = new List<int>();
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exeName)))
        {
            using (process)
            {
                // A process that has exited can still be listed while something holds a handle to it: not running.
                if (HasExited(process)) continue;
                if (ImagePath(process.Id) is { } path && string.Equals(FullPathOrSelf(path), exe, StringComparison.OrdinalIgnoreCase))
                    found.Add(process.Id);
            }
        }
        return found;
    }

    public LaunchOutcome StartAndWatch(string exe, TimeSpan watch)
    {
        Process? process;
        try
        {
            process = Process.Start(new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exe) ?? "",
            });
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException)
        {
            return LaunchOutcome.Failed;
        }
        if (process is null) return LaunchOutcome.Failed;
        using (process)
        {
            if (!process.WaitForExit(watch)) return LaunchOutcome.Started;
            return process.ExitCode == 0 ? LaunchOutcome.Started : LaunchOutcome.Failed;
        }
    }

    public void Start(string exe, IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(exe) { UseShellExecute = false };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        Process.Start(start)?.Dispose();
    }

    /// <summary>
    /// The process's exe, or null if it can't be read. <c>QueryFullProcessImageName</c> needs only limited query
    /// rights, so it also reads a Matinee that runs elevated; a process that denies even that is skipped.
    /// </summary>
    private static unsafe string? ImagePath(int pid)
    {
        var handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (handle == 0) return null;
        try
        {
            const int Capacity = 32768;
            var buffer = new char[Capacity];
            var size = Capacity;
            fixed (char* name = buffer)
            {
                return QueryFullProcessImageName(handle, 0, name, ref size) ? new string(name, 0, size) : null;
            }
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static string FullPathOrSelf(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }

    private static bool HasExited(Process process)
    {
        try
        {
            return process.HasExited;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
