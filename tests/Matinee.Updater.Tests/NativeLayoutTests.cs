using System.Runtime.CompilerServices;
using Matinee.Updater.Windows;

namespace Matinee.Updater.Tests;

[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class NativeLayoutTests
{
    /// <summary>commctrl.h byte-packs these; a wrong size makes TaskDialogIndirect fail with E_INVALIDARG.</summary>
    [WindowsFact]
    public void TaskDialogStructsHaveTheirX64Sizes()
    {
        if (IntPtr.Size != 8) return;

        Assert.Equal(160, Unsafe.SizeOf<Native.TASKDIALOGCONFIG>());
        Assert.Equal(12, Unsafe.SizeOf<Native.TASKDIALOG_BUTTON>());
    }

    /// <summary>ShellExecuteEx checks cbSize; SetFileInformationByHandle checks the buffer size.</summary>
    [WindowsFact]
    public void ShellAndFileStructsHaveTheirX64Sizes()
    {
        if (IntPtr.Size != 8) return;

        Assert.Equal(112, Unsafe.SizeOf<Native.SHELLEXECUTEINFOW>());
        Assert.Equal(40, Unsafe.SizeOf<Native.FILE_BASIC_INFO>());
    }
}
