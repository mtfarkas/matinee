using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using Avalonia.Controls;

namespace Matinee.App.Platform.Windows;

/// <summary>What a window message says about the app's end.</summary>
public enum SessionSignal
{
    None,

    /// <summary>Restart Manager asks the app to close (<c>ENDSESSION_CLOSEAPP</c>): setup is about to update it.</summary>
    SetupWantsClose,

    /// <summary>Windows is shutting down, restarting or signing the user out.</summary>
    SessionEnding,
}

/// <summary>Reads <c>WM_QUERYENDSESSION</c> and <c>WM_ENDSESSION</c>. Pure, so it is tested on every platform.</summary>
public static class SessionSignals
{
    private const uint WM_QUERYENDSESSION = 0x11, WM_ENDSESSION = 0x16;
    private const nint ENDSESSION_CLOSEAPP = 0x1;

    /// <summary>
    /// <c>WM_QUERYENDSESSION</c>, or a <c>WM_ENDSESSION</c> whose <paramref name="wParam"/> says the end goes ahead:
    /// <see cref="SessionSignal.SetupWantsClose"/> with <c>ENDSESSION_CLOSEAPP</c>, else
    /// <see cref="SessionSignal.SessionEnding"/>. Anything else (an end that was cancelled too) is
    /// <see cref="SessionSignal.None"/>.
    /// </summary>
    public static SessionSignal Classify(uint msg, nint wParam, nint lParam)
    {
        // WM_QUERYENDSESSION's wParam is reserved; WM_ENDSESSION's is FALSE when the end was cancelled.
        if (msg != WM_QUERYENDSESSION && !(msg == WM_ENDSESSION && wParam != 0)) return SessionSignal.None;
        return (lParam & ENDSESSION_CLOSEAPP) != 0 ? SessionSignal.SetupWantsClose : SessionSignal.SessionEnding;
    }
}

/// <summary>
/// Watches the app's top-level windows for the end of the session and for setup's close request. Restart Manager asks
/// every top-level window (the main window, the player overlay), each with a query and then an end: the close request
/// is raised once per process however many arrive. It only listens: Avalonia's own reply to each message stands.
/// </summary>
public sealed class SessionWatcher
{
    private readonly ConditionalWeakTable<TopLevel, Win32Properties.CustomWndProcHookCallback> _hooks = [];
    private int _setupRaised;

    /// <summary>Windows is shutting down, restarting or signing out (not a close for setup).</summary>
    public bool SessionEnding { get; private set; }

    /// <summary>Setup asked the app to close, so it can update it.</summary>
    public bool ClosingForSetup { get; private set; }

    /// <summary>Raised once, on the window's (UI) thread, the first time setup asks the app to close.</summary>
    public event Action? SetupWantsClose;

    /// <summary>Listens to <paramref name="window"/>'s messages; a window already watched is left as it is.</summary>
    [SupportedOSPlatform("windows")]
    public void Attach(TopLevel window)
    {
        if (_hooks.TryGetValue(window, out _)) return;
        Win32Properties.CustomWndProcHookCallback hook = Hook;
        _hooks.Add(window, hook); // the window keeps it alive as long as its hook may be called
        Win32Properties.AddWndProcHookCallback(window, hook);
    }

    private nint Hook(nint hwnd, uint msg, nint wParam, nint lParam, ref bool handled)
    {
        OnMessage(msg, wParam, lParam);
        return 0;
    }

    internal void OnMessage(uint msg, nint wParam, nint lParam)
    {
        switch (SessionSignals.Classify(msg, wParam, lParam))
        {
            case SessionSignal.SetupWantsClose:
                ClosingForSetup = true;
                if (Interlocked.Exchange(ref _setupRaised, 1) == 0) SetupWantsClose?.Invoke();
                break;
            case SessionSignal.SessionEnding:
                SessionEnding = true;
                break;
        }
    }
}
