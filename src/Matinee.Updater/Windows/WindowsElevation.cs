using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using Matinee.Update;

namespace Matinee.Updater.Windows;

/// <summary>UAC: runs an elevated copy of the updater (the <c>runas</c> verb) for the helper steps.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsElevation(string selfPath) : IElevation
{
    public bool IsElevated => Environment.IsPrivilegedProcess;

    public int? RunElevated(UpdaterArgs args)
    {
        // ShellExecute takes the arguments as one string, so they are quoted to split back exactly as given.
        var start = new ProcessStartInfo(selfPath)
        {
            UseShellExecute = true,
            Verb = "runas",
            Arguments = CommandLine.Join(args.ToArgs()),
            WorkingDirectory = Path.GetDirectoryName(selfPath) ?? "",
        };
        try
        {
            using var process = Process.Start(start)
                ?? throw new InvalidOperationException("The elevated updater didn't start.");
            process.WaitForExit();
            return process.ExitCode;
        }
        catch (Win32Exception e) when (e.NativeErrorCode == Native.ERROR_CANCELLED)
        {
            return null; // UAC was declined.
        }
    }
}
