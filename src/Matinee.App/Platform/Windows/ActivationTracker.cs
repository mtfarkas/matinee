namespace Matinee.App.Platform.Windows;

/// <summary>Whether the main frame should keep painting active while the overlay takes activation (a click on it).
/// Pure: <see cref="OverlayLink"/> feeds it the window messages. The flag a click sets is consumed by the main frame's
/// deactivation that follows; when none follows (the overlay was already active), any later activation change clears
/// it, so it can never swallow a real deactivation (the frame painting active while another app is in front).</summary>
public sealed class ActivationTracker
{
    private bool _overlayTakingActivation;

    /// <summary><c>MA_NOACTIVATE</c>: deliver the click without activating the window first.</summary>
    public const int MouseActivateNoActivate = 3;

    /// <summary>Overlay <c>WM_MOUSEACTIVATE</c>: a click on the overlay, about to take activation.
    /// <paramref name="bringForward"/> brings Matinee to the foreground when another app is in front.</summary>
    /// <returns>The answer to the message: always <see cref="MouseActivateNoActivate"/>. The default (MA_ACTIVATE, even
    /// with <c>WS_EX_NOACTIVATE</c> while Matinee is in front) has Windows activate the overlay before the button-down
    /// and discard the button-down when that activation fails, as it did on the first video after launch. The overlay
    /// then takes activation from Avalonia's SetFocus on the button-down, which can't lose the click.</returns>
    public int OverlayMouseActivate(Action? bringForward = null)
    {
        // First: bringing the main window forward activates it synchronously (MainActivated), which would clear a flag
        // set before it. The SetFocus that then moves activation to the overlay is what the flag is for.
        bringForward?.Invoke();
        _overlayTakingActivation = true;
        return MouseActivateNoActivate;
    }

    /// <summary>Main <c>WM_NCACTIVATE(wParam)</c>.</summary>
    /// <returns>True: answer TRUE without default processing (the frame stays drawn as active).</returns>
    public bool KeepMainFrameActive(bool activating)
    {
        if (activating || !_overlayTakingActivation) return false;
        _overlayTakingActivation = false;
        return true;
    }

    /// <summary>Overlay <c>WM_ACTIVATE(WA_INACTIVE)</c>.</summary>
    public void OverlayDeactivated() => _overlayTakingActivation = false;

    /// <summary>Main <c>WM_ACTIVATE</c> (active).</summary>
    public void MainActivated() => _overlayTakingActivation = false;
}
