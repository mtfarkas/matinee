using System.Runtime.Versioning;
using Avalonia.Controls;
using Avalonia.Platform;

namespace Matinee.App.Platform.Windows;

/// <summary>Hosts a plain Win32 child window that mpv renders into (<c>wid</c>). The headless test platform has no native
/// control host, so there the child is never created.</summary>
[SupportedOSPlatform("windows")]
public sealed class VideoHost : NativeControlHost
{
    public nint ChildHwnd { get; private set; }

    public event Action<nint>? ChildCreated;

    /// <summary>Raised before the child window is destroyed: mpv must be gone by then.</summary>
    public event Action? ChildDestroying;

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        ChildHwnd = Win32.CreateWindowEx(0, "STATIC", "",
            Win32.WS_CHILD | Win32.WS_VISIBLE | Win32.WS_CLIPSIBLINGS | Win32.WS_CLIPCHILDREN,
            0, 0, 1, 1, parent.Handle, 0, Win32.GetModuleHandleW(0), 0);
        if (ChildHwnd == 0) throw new InvalidOperationException("Couldn't create the video window.");
        ChildCreated?.Invoke(ChildHwnd);
        return new PlatformHandle(ChildHwnd, "HWND");
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        ChildDestroying?.Invoke();
        Win32.DestroyWindow(control.Handle);
        ChildHwnd = 0;
    }
}
