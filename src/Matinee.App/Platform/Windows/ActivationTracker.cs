namespace Matinee.App.Platform.Windows;

/// <summary>Whether the main frame should keep painting active while the overlay takes activation (a click on it).
/// Pure: <see cref="OverlayLink"/> feeds it the window messages. The flag a click sets is consumed by the main frame's
/// deactivation that follows; when none follows (the overlay was already active), any later activation change clears
/// it, so it can never swallow a real deactivation (the frame painting active while another app is in front).</summary>
public sealed class ActivationTracker
{
    private bool _overlayTakingActivation;

    /// <summary>Overlay <c>WM_MOUSEACTIVATE</c>: a click on the overlay, about to take activation.</summary>
    public void OverlayMouseActivate() => _overlayTakingActivation = true;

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
