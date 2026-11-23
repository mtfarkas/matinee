using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Matinee.Update;

namespace Matinee.Updater.Windows;

/// <summary>UAC: runs an elevated copy of the updater (the <c>runas</c> verb) for the helper steps.</summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class WindowsElevation(string selfPath) : IElevation
{
    /// <summary>
    /// Keep the process to wait for it, return only once it has started, and skip the zone check: setup is a
    /// downloaded exe (Mark of the Web), and without this the elevated re-launch can show a security warning before
    /// the UAC prompt (two prompts). The user already chose to run it; UAC is the one prompt that matters. No error UI
    /// from Windows (as <c>Process.Start</c> did): a failed launch is shown once, by the updater.
    /// </summary>
    internal const uint LaunchMask = Native.SEE_MASK_NOCLOSEPROCESS | Native.SEE_MASK_NOASYNC | Native.SEE_MASK_NOZONECHECKS
        | Native.SEE_MASK_FLAG_NO_UI;

    public bool IsElevated => Environment.IsPrivilegedProcess;

    public int? RunElevated(UpdaterArgs args)
    {
        try
        {
            // ShellExecute takes the arguments as one string, so they are quoted to split back exactly as given.
            return Launch(selfPath, CommandLine.Join(args.ToArgs()), Path.GetDirectoryName(selfPath) ?? "", "runas");
        }
        catch (Win32Exception e) when (e.NativeErrorCode == Native.ERROR_CANCELLED)
        {
            return null; // UAC was declined.
        }
    }

    /// <summary>Starts <paramref name="file"/> through <c>ShellExecuteEx</c> with <see cref="LaunchMask"/>, waits for it and returns its exit code.</summary>
    /// <param name="show">How its window opens; tests pass <see cref="Native.SW_HIDE"/> so a console child doesn't flash and take focus.</param>
    internal static int Launch(string file, string arguments, string directory, string verb, int show = Native.SW_SHOWNORMAL)
    {
        fixed (char* pVerb = verb, pFile = file, pArgs = arguments, pDir = directory)
        {
            var info = new Native.SHELLEXECUTEINFOW
            {
                cbSize = (uint)sizeof(Native.SHELLEXECUTEINFOW),
                fMask = LaunchMask,
                lpVerb = pVerb,
                lpFile = pFile,
                lpParameters = pArgs,
                lpDirectory = pDir,
                nShow = show,
            };
            if (!Native.ShellExecuteEx(&info)) throw new Win32Exception(Marshal.GetLastPInvokeError());
            if (info.hProcess == 0) throw new InvalidOperationException("The elevated updater didn't start.");
            try
            {
                Native.WaitForSingleObject(info.hProcess, Native.INFINITE);
                if (!Native.GetExitCodeProcess(info.hProcess, out var code)) throw new Win32Exception(Marshal.GetLastPInvokeError());
                return unchecked((int)code);
            }
            finally
            {
                Native.CloseHandle(info.hProcess);
            }
        }
    }
}
