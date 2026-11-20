using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using static Matinee.Updater.Windows.Native;

namespace Matinee.Updater.Windows;

/// <summary>The shell's folder picker (<c>IFileOpenDialog</c> with <c>FOS_PICKFOLDERS</c>).</summary>
[SupportedOSPlatform("windows")]
internal static class FolderPicker
{
    private const uint FOS_NOCHANGEDIR = 0x8, FOS_PICKFOLDERS = 0x20, FOS_FORCEFILESYSTEM = 0x40;
    private const uint SIGDN_FILESYSPATH = 0x80058000;

    /// <summary>The folder picked, or null if the picker was cancelled. It opens at <paramref name="start"/>, or the nearest folder above it that exists.</summary>
    public static string? Pick(string start)
    {
        var dialog = Create<IFileOpenDialog>(CLSID_FileOpenDialog, IID_IFileOpenDialog);
        try
        {
            dialog.SetOptions(dialog.GetOptions() | FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_NOCHANGEDIR);
            dialog.SetTitle("Choose where to install Matinee");
            OpenAt(dialog, start);

            var shown = dialog.Show(0);
            if (shown == HResultCancelled) return null;
            Marshal.ThrowExceptionForHR(shown);

            var item = dialog.GetResult();
            try
            {
                return FileSystemPath(item);
            }
            finally
            {
                Release(item);
            }
        }
        finally
        {
            Release(dialog);
        }
    }

    /// <summary>The shell item's file-system path.</summary>
    internal static string? FileSystemPath(IShellItem item)
    {
        var name = item.GetDisplayName(SIGDN_FILESYSPATH);
        try
        {
            return Marshal.PtrToStringUni(name);
        }
        finally
        {
            Marshal.FreeCoTaskMem(name);
        }
    }

    private static void OpenAt(IFileOpenDialog dialog, string start)
    {
        try
        {
            var folder = start;
            while (!Directory.Exists(folder)) folder = Path.GetDirectoryName(folder) ?? throw new DirectoryNotFoundException();
            var item = ShellItem(folder);
            try
            {
                dialog.SetFolder(item);
            }
            finally
            {
                Release(item);
            }
        }
        catch (Exception e) when (e is IOException or ArgumentException or COMException)
        {
            // The picker opens where it last was instead.
        }
    }
}
