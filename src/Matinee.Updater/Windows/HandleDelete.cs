using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Matinee.Updater.Windows;

/// <summary>
/// Deletes files inside one folder through handles, for the elevated <c>remove-files</c> step: each file is opened
/// without following links, its real path is read from the handle, and it is deleted through that same handle only if
/// that path is inside the folder's. Whatever happens to the path in between (a subfolder swapped for a junction), the
/// file deleted is the file checked. The folder itself is held open without delete sharing, so it can't be renamed or
/// replaced while the files go; dispose this before removing the folder.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed unsafe class HandleDelete : IDisposable
{
    public enum Outcome { Deleted, Gone, Outside, Failed }

    private const uint DELETE = 0x00010000, FILE_READ_ATTRIBUTES = 0x80, FILE_WRITE_ATTRIBUTES = 0x100;
    private const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2, FILE_SHARE_DELETE = 4;
    private const uint OPEN_EXISTING = 3;
    private const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000, FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;
    private const uint FILE_ATTRIBUTE_READONLY = 0x1, FILE_ATTRIBUTE_NORMAL = 0x80, FILE_ATTRIBUTE_REPARSE_POINT = 0x400;
    private const int FileBasicInfo = 0, FileDispositionInfo = 4, FileDispositionInfoEx = 21;
    private const uint FILE_DISPOSITION_FLAG_DELETE = 0x1, FILE_DISPOSITION_FLAG_POSIX_SEMANTICS = 0x2,
        FILE_DISPOSITION_FLAG_IGNORE_READONLY_ATTRIBUTE = 0x10;
    private const int ERROR_FILE_NOT_FOUND = 2, ERROR_PATH_NOT_FOUND = 3, ERROR_NOT_SUPPORTED = 50, ERROR_INVALID_PARAMETER = 87;

    private readonly SafeFileHandle _folder;
    private readonly string _inside;

    private HandleDelete(SafeFileHandle folder, string realPath)
    {
        _folder = folder;
        _inside = realPath.TrimEnd('\\') + '\\';
    }

    /// <summary>Opens <paramref name="folder"/> and holds it; null if it can't be opened or is itself a link.</summary>
    public static HandleDelete? Open(string folder)
    {
        var handle = Native.CreateFile(folder, FILE_READ_ATTRIBUTES, FILE_SHARE_READ | FILE_SHARE_WRITE, 0, OPEN_EXISTING,
            FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, 0);
        if (handle.IsInvalid || !TryAttributes(handle, out var info) || (info.FileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0
            || RealPath(handle) is not { } real)
        {
            handle.Dispose();
            return null;
        }
        return new HandleDelete(handle, real);
    }

    /// <summary>Deletes <paramref name="file"/> if it is a file (or a link, never followed) really inside the folder.</summary>
    public Outcome Delete(string file)
    {
        using var handle = Native.CreateFile(file, DELETE | FILE_READ_ATTRIBUTES | FILE_WRITE_ATTRIBUTES,
            FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, 0, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT, 0);
        if (handle.IsInvalid)
            return Marshal.GetLastPInvokeError() is ERROR_FILE_NOT_FOUND or ERROR_PATH_NOT_FOUND ? Outcome.Gone : Outcome.Failed;

        if (RealPath(handle) is not { } real || !real.StartsWith(_inside, StringComparison.OrdinalIgnoreCase)) return Outcome.Outside;

        // POSIX semantics, as DeleteFile uses: the name goes at once even if another program (a scanner) holds the
        // file open, so its folder can be removed after. Read-only is ignored, so no attribute is ever changed (a
        // hard link's attributes are those of a file that may be outside the folder).
        var flags = FILE_DISPOSITION_FLAG_DELETE | FILE_DISPOSITION_FLAG_POSIX_SEMANTICS | FILE_DISPOSITION_FLAG_IGNORE_READONLY_ATTRIBUTE;
        if (Native.SetFileInformationByHandle(handle, FileDispositionInfoEx, &flags, sizeof(uint))) return Outcome.Deleted;
        if (Marshal.GetLastPInvokeError() is not (ERROR_INVALID_PARAMETER or ERROR_NOT_SUPPORTED)) return Outcome.Failed;

        // Older Windows or a file system without it: the classic delete. A read-only file can't be deleted: clear the attribute through the same handle first.
        if (!TryAttributes(handle, out var info)) return Outcome.Failed;
        if ((info.FileAttributes & FILE_ATTRIBUTE_READONLY) != 0)
        {
            // Zero times mean "leave as is"; zero attributes too, so a file with no others left gets NORMAL.
            var rest = info.FileAttributes & ~FILE_ATTRIBUTE_READONLY;
            var cleared = new Native.FILE_BASIC_INFO { FileAttributes = rest == 0 ? FILE_ATTRIBUTE_NORMAL : rest };
            if (!Native.SetFileInformationByHandle(handle, FileBasicInfo, &cleared, (uint)sizeof(Native.FILE_BASIC_INFO)))
                return Outcome.Failed;
        }

        byte delete = 1; // FILE_DISPOSITION_INFO { BOOLEAN DeleteFile }
        return Native.SetFileInformationByHandle(handle, FileDispositionInfo, &delete, 1) ? Outcome.Deleted : Outcome.Failed;
    }

    public void Dispose() => _folder.Dispose();

    private static bool TryAttributes(SafeFileHandle handle, out Native.FILE_BASIC_INFO info)
    {
        fixed (Native.FILE_BASIC_INFO* p = &info)
            return Native.GetFileInformationByHandleEx(handle, FileBasicInfo, p, (uint)sizeof(Native.FILE_BASIC_INFO));
    }

    /// <summary>The handle's real path (links resolved, <c>\\?\C:\…</c>), or null.</summary>
    private static string? RealPath(SafeFileHandle handle)
    {
        var size = 512u;
        while (true)
        {
            var buffer = new char[size];
            uint length;
            fixed (char* p = buffer) length = Native.GetFinalPathNameByHandle(handle, p, size, 0);
            if (length == 0) return null;
            if (length < size) return new string(buffer, 0, (int)length);
            size = length + 1;
        }
    }
}
