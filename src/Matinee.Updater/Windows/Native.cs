using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Runtime.Versioning;

namespace Matinee.Updater.Windows;

/// <summary>
/// The Win32 and COM declarations the Windows host uses. Native AOT: P/Invoke is source-generated
/// (<see cref="LibraryImportAttribute"/>) and COM goes through <see cref="GeneratedComInterfaceAttribute"/> interfaces
/// and <see cref="StrategyBasedComWrappers"/>, never the built-in COM marshalling.
/// </summary>
[SupportedOSPlatform("windows")]
internal static unsafe partial class Native
{
    public const int S_OK = 0, S_FALSE = 1;
    public const int ERROR_CANCELLED = 1223;
    /// <summary><c>HRESULT_FROM_WIN32(ERROR_CANCELLED)</c>: what the file dialog's Show returns when it is cancelled.</summary>
    public const int HResultCancelled = unchecked((int)0x800704C7);

    // Task dialog (commctrl.h).
    public const uint TDF_ALLOW_DIALOG_CANCELLATION = 0x0008, TDF_VERIFICATION_FLAG_CHECKED = 0x0100,
        TDF_SHOW_PROGRESS_BAR = 0x0200, TDF_CALLBACK_TIMER = 0x0800;
    public const uint TDCBF_OK_BUTTON = 0x01, TDCBF_CANCEL_BUTTON = 0x08, TDCBF_RETRY_BUTTON = 0x10, TDCBF_CLOSE_BUTTON = 0x20;
    public const int IDOK = 1, IDCANCEL = 2, IDRETRY = 4, IDCLOSE = 8;
    public const uint TDN_CREATED = 0, TDN_BUTTON_CLICKED = 2, TDN_TIMER = 4, TDN_DESTROYED = 5;
    private const uint WM_USER = 0x0400;
    public const uint TDM_CLICK_BUTTON = WM_USER + 102, TDM_SET_MARQUEE_PROGRESS_BAR = WM_USER + 103,
        TDM_SET_PROGRESS_BAR_POS = WM_USER + 106, TDM_SET_PROGRESS_BAR_MARQUEE = WM_USER + 107,
        TDM_ENABLE_BUTTON = WM_USER + 111, TDM_SET_BUTTON_ELEVATION_REQUIRED_STATE = WM_USER + 115;
    /// <summary><c>TD_WARNING_ICON</c> and <c>TD_ERROR_ICON</c>: <c>MAKEINTRESOURCEW(-1)</c> and <c>(-2)</c>.</summary>
    public const nint TD_WARNING_ICON = 0xFFFF, TD_ERROR_ICON = 0xFFFE;

    /// <summary><c>TASKDIALOGCONFIG</c>; commctrl.h declares it byte-packed (160 bytes on x64).</summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct TASKDIALOGCONFIG
    {
        public uint cbSize;
        public nint hwndParent;
        public nint hInstance;
        public uint dwFlags;
        public uint dwCommonButtons;
        public nint pszWindowTitle;
        public nint pszMainIcon;
        public nint pszMainInstruction;
        public nint pszContent;
        public uint cButtons;
        public TASKDIALOG_BUTTON* pButtons;
        public int nDefaultButton;
        public uint cRadioButtons;
        public nint pRadioButtons;
        public int nDefaultRadioButton;
        public nint pszVerificationText;
        public nint pszExpandedInformation;
        public nint pszExpandedControlText;
        public nint pszCollapsedControlText;
        public nint pszFooterIcon;
        public nint pszFooter;
        public delegate* unmanaged<nint, uint, nint, nint, nint, int> pfCallback;
        public nint lpCallbackData;
        public uint cxWidth;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct TASKDIALOG_BUTTON
    {
        public int nButtonID;
        public nint pszButtonText;
    }

    [LibraryImport("comctl32.dll")]
    public static partial int TaskDialogIndirect(TASKDIALOGCONFIG* config, int* button, int* radioButton, int* verificationChecked);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    public static partial nint SendMessage(nint hwnd, uint msg, nint wParam, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);

    // Processes.
    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool QueryFullProcessImageName(nint process, uint flags, char* name, ref int size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint handle);

    // ShellExecuteEx (WindowsElevation).
    public const uint SEE_MASK_NOCLOSEPROCESS = 0x00000040, SEE_MASK_NOASYNC = 0x00000100,
        SEE_MASK_FLAG_NO_UI = 0x00000400, SEE_MASK_NOZONECHECKS = 0x00800000;
    public const int SW_HIDE = 0, SW_SHOWNORMAL = 1;
    public const uint INFINITE = 0xFFFFFFFF;

    /// <summary><c>SHELLEXECUTEINFOW</c> (112 bytes on x64).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct SHELLEXECUTEINFOW
    {
        public uint cbSize;
        public uint fMask;
        public nint hwnd;
        public char* lpVerb;
        public char* lpFile;
        public char* lpParameters;
        public char* lpDirectory;
        public int nShow;
        public nint hInstApp;
        public nint lpIDList;
        public nint lpClass;
        public nint hkeyClass;
        public uint dwHotKey;
        public nint hIconOrMonitor;
        public nint hProcess;
    }

    [LibraryImport("shell32.dll", EntryPoint = "ShellExecuteExW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ShellExecuteEx(SHELLEXECUTEINFOW* info);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial uint WaitForSingleObject(nint handle, uint milliseconds);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetExitCodeProcess(nint process, out uint exitCode);

    // Files by handle (HandleDelete).
    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, nint security,
        uint disposition, uint flags, nint template);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true)]
    public static partial uint GetFinalPathNameByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file, char* path, uint size, uint flags);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetFileInformationByHandleEx(Microsoft.Win32.SafeHandles.SafeFileHandle file, int infoClass, void* info, uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file, int infoClass, void* info, uint size);

    /// <summary><c>FILE_BASIC_INFO</c> (40 bytes): zero times leave them as they are.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct FILE_BASIC_INFO
    {
        public long CreationTime, LastAccessTime, LastWriteTime, ChangeTime;
        public uint FileAttributes;
    }

    // COM.
    private const uint CLSCTX_INPROC_SERVER = 0x1;
    private static readonly StrategyBasedComWrappers Wrappers = new();
    public static readonly Guid CLSID_FileOpenDialog = new("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7");
    public static readonly Guid IID_IFileOpenDialog = new("d57c7288-d4ad-4768-be02-9d969532d960");
    public static readonly Guid IID_IShellItem = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");
    public static readonly Guid CLSID_ShellLink = new("00021401-0000-0000-C000-000000000046");
    public static readonly Guid IID_IShellLinkW = new("000214F9-0000-0000-C000-000000000046");

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(string path, nint bindContext, in Guid iid, out nint item);

    /// <summary>Creates the COM object and wraps it as <typeparamref name="T"/>. Release it with <see cref="Release"/>.</summary>
    public static T Create<T>(Guid clsid, Guid iid) where T : class
    {
        Marshal.ThrowExceptionForHR(CoCreateInstance(clsid, 0, CLSCTX_INPROC_SERVER, iid, out var instance));
        return Wrap<T>(instance);
    }

    /// <summary>The shell item for a file-system path. Release it with <see cref="Release"/>.</summary>
    public static IShellItem ShellItem(string path)
    {
        Marshal.ThrowExceptionForHR(SHCreateItemFromParsingName(path, 0, IID_IShellItem, out var item));
        return Wrap<IShellItem>(item);
    }

    private static T Wrap<T>(nint instance) where T : class
    {
        try
        {
            return (T)Wrappers.GetOrCreateObjectForComInstance(instance, CreateObjectFlags.UniqueInstance);
        }
        finally
        {
            Marshal.Release(instance);
        }
    }

    /// <summary>Releases the COM object now rather than when it is collected.</summary>
    public static void Release(object? comObject)
    {
        if (comObject is ComObject wrapper) wrapper.FinalRelease();
    }
}

[GeneratedComInterface]
[Guid("b4db1657-70d7-485e-8e3e-6fcb5a5c1802")]
internal partial interface IModalWindow
{
    [PreserveSig]
    int Show(nint owner);
}

/// <summary><c>IFileDialog</c>, every method in vtable order; only the ones the folder picker calls have real types.</summary>
[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("42f85136-db7e-439c-85f1-e4075d135fc8")]
internal partial interface IFileDialog : IModalWindow
{
    void SetFileTypes(uint count, nint filterSpec);
    void SetFileTypeIndex(uint index);
    uint GetFileTypeIndex();
    uint Advise(nint events);
    void Unadvise(uint cookie);
    void SetOptions(uint options);
    uint GetOptions();
    void SetDefaultFolder(IShellItem folder);
    void SetFolder(IShellItem folder);
    IShellItem GetFolder();
    IShellItem GetCurrentSelection();
    void SetFileName(string name);
    nint GetFileName();
    void SetTitle(string title);
    void SetOkButtonLabel(string text);
    void SetFileNameLabel(string label);
    IShellItem GetResult();
    void AddPlace(IShellItem item, int place);
    void SetDefaultExtension(string extension);
    void Close(int hr);
    void SetClientGuid(in Guid guid);
    void ClearClientData();
    void SetFilter(nint filter);
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("d57c7288-d4ad-4768-be02-9d969532d960")]
internal partial interface IFileOpenDialog : IFileDialog
{
    nint GetResults();
    nint GetSelectedItems();
}

[GeneratedComInterface]
[Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
internal partial interface IShellItem
{
    nint BindToHandler(nint bindContext, in Guid handler, in Guid iid);
    IShellItem GetParent();
    /// <summary>A string the caller frees with <c>CoTaskMemFree</c>.</summary>
    nint GetDisplayName(uint form);
    uint GetAttributes(uint mask);
    int Compare(IShellItem other, uint hint);
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("000214F9-0000-0000-C000-000000000046")]
internal partial interface IShellLinkW
{
    void GetPath(nint file, int size, nint findData, uint flags);
    nint GetIDList();
    void SetIDList(nint idList);
    void GetDescription(nint name, int size);
    void SetDescription(string name);
    void GetWorkingDirectory(nint dir, int size);
    void SetWorkingDirectory(string dir);
    void GetArguments(nint args, int size);
    void SetArguments(string args);
    ushort GetHotkey();
    void SetHotkey(ushort hotkey);
    int GetShowCmd();
    void SetShowCmd(int showCmd);
    void GetIconLocation(nint iconPath, int size, out int icon);
    void SetIconLocation(string iconPath, int icon);
    void SetRelativePath(string relativePath, uint reserved);
    void Resolve(nint hwnd, uint flags);
    void SetPath(string file);
}

[GeneratedComInterface]
[Guid("0000010c-0000-0000-C000-000000000046")]
internal partial interface IPersist
{
    Guid GetClassID();
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("0000010b-0000-0000-C000-000000000046")]
internal partial interface IPersistFile : IPersist
{
    [PreserveSig]
    int IsDirty();
    void Load(string fileName, uint mode);
    void Save(string fileName, int remember);
    void SaveCompleted(string fileName);
    nint GetCurFile();
}
