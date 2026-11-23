using System.Runtime.InteropServices;
using Matinee.Updater.Windows;

namespace Matinee.Updater.Tests;

/// <summary>
/// The Windows host against the real system, without showing anything (the generated COM interfaces: a method declared
/// out of vtable order calls the wrong slot). Windows only; elsewhere these return at once.
/// </summary>
[Trait("Job", "Windows")]
public sealed class WindowsHostTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "matinee-wh-" + Guid.NewGuid().ToString("N"), "Zoë's folder");

    public WindowsHostTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_dir)!, true);

    [Fact]
    public void AShortcutIsWrittenAndPointsAtTheExe()
    {
        if (!OperatingSystem.IsWindows()) return;
        var exe = Path.Combine(_dir, "Matinee.exe");
        File.WriteAllBytes(exe, []);
        var lnk = Path.Combine(_dir, "Links", "Matinee.lnk");

        WindowsShell.CreateShortcut(lnk, exe, _dir);
        WindowsShell.CreateShortcut(lnk, exe, _dir); // Replaces it.

        var link = Native.Create<IShellLinkW>(Native.CLSID_ShellLink, Native.IID_IShellLinkW);
        try
        {
            ((IPersistFile)link).Load(lnk, 0);
            var buffer = Marshal.AllocHGlobal(260 * 2 * 4);
            try
            {
                link.GetPath(buffer, 260 * 4, 0, 0);
                Assert.Equal(exe, Marshal.PtrToStringUni(buffer), ignoreCase: true);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        finally
        {
            Native.Release(link);
        }
    }

    [Fact]
    public void TheFolderPickerTakesItsOptionsAndStartFolder()
    {
        if (!OperatingSystem.IsWindows()) return;
        const uint PickFolders = 0x20;

        var dialog = Native.Create<IFileOpenDialog>(Native.CLSID_FileOpenDialog, Native.IID_IFileOpenDialog);
        try
        {
            dialog.SetOptions(dialog.GetOptions() | PickFolders);
            Assert.Equal(PickFolders, dialog.GetOptions() & PickFolders);
            dialog.SetTitle("Choose where to install Matinee");

            var start = Native.ShellItem(_dir);
            dialog.SetFolder(start);
            Native.Release(start);
            var folder = dialog.GetFolder();
            try
            {
                Assert.Equal(_dir, FolderPicker.FileSystemPath(folder), ignoreCase: true);
            }
            finally
            {
                Native.Release(folder);
            }
        }
        finally
        {
            Native.Release(dialog);
        }
    }

    [Fact]
    public void RunningFromFindsThisProcessWhateverTheCase()
    {
        if (!OperatingSystem.IsWindows()) return;
        var self = Environment.ProcessPath!;

        var found = new WindowsProcesses().RunningFrom(Path.GetDirectoryName(self)!.ToUpperInvariant() + "\\",
            Path.GetFileName(self).ToLowerInvariant());

        Assert.Contains(Environment.ProcessId, found);
        Assert.Empty(new WindowsProcesses().RunningFrom(_dir, Path.GetFileName(self)));
    }
}

/// <summary>Item 19: the elevation's launch is ShellExecuteEx without the zone check (no security warning before UAC).</summary>
public sealed class WindowsElevationTests
{
    [Fact]
    public void TheLaunchSkipsTheZoneCheckAndKeepsTheProcess()
    {
        if (!OperatingSystem.IsWindows()) return;

        Assert.NotEqual(0u, WindowsElevation.LaunchMask & Native.SEE_MASK_NOZONECHECKS);
        Assert.NotEqual(0u, WindowsElevation.LaunchMask & Native.SEE_MASK_NOCLOSEPROCESS);
        Assert.NotEqual(0u, WindowsElevation.LaunchMask & Native.SEE_MASK_FLAG_NO_UI); // the updater shows the error, once
    }

    [Fact]
    public void TheLaunchWaitsAndReturnsTheExitCode()
    {
        if (!OperatingSystem.IsWindows()) return;
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");

        // The same code path as runas, with the open verb (no UAC prompt in a test) and hidden (no console window
        // flashing up and stealing focus while the tests run).
        var code = WindowsElevation.Launch(cmd, "/c exit 7", Environment.SystemDirectory, "open", Native.SW_HIDE);

        Assert.Equal(7, code);
    }
}
