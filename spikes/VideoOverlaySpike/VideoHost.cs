using Avalonia.Controls;
using Avalonia.Platform;

namespace VideoOverlaySpike;

/// <summary>Hosts a plain Win32 child window that mpv renders into (wid=...).</summary>
internal sealed class VideoHost : NativeControlHost
{
    public nint ChildHwnd { get; private set; }
    public event Action<nint>? ChildCreated;
    public event Action? ChildDestroying;

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        ChildHwnd = Win32.CreateWindowEx(0, "STATIC", "",
            Win32.WS_CHILD | Win32.WS_VISIBLE | Win32.WS_CLIPSIBLINGS | Win32.WS_CLIPCHILDREN,
            0, 0, 1, 1, parent.Handle, 0, Win32.GetModuleHandleW(0), 0);
        if (ChildHwnd == 0) throw new InvalidOperationException("CreateWindowEx failed");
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
