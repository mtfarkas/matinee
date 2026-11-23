using Matinee.App.Platform.Windows;

namespace Matinee.App.Tests;

public sealed class ActivationTrackerTests
{
    private readonly ActivationTracker _tracker = new();

    [Fact]
    public void AClickOnTheOverlayNeverAsksWindowsToActivateIt()
    {
        // MA_ACTIVATE (the default answer) has Windows activate the overlay before the button-down, and throw the
        // button-down away when that activation fails, which it did on the first video after launch: buttons lit up
        // on hover but no click ever completed. Activation comes from Avalonia's SetFocus on the button-down instead.
        Assert.Equal(3, _tracker.OverlayMouseActivate()); // MA_NOACTIVATE
        Assert.Equal(3, _tracker.OverlayMouseActivate(bringForward: () => { }));
    }

    [Fact]
    public void OverlayClickKeepsMainFrameActiveOnce()
    {
        _tracker.OverlayMouseActivate();

        Assert.True(_tracker.KeepMainFrameActive(activating: false));
        Assert.False(_tracker.KeepMainFrameActive(activating: false));
    }

    [Fact]
    public void MouseActivateOnAnActiveOverlayDoesNotOutliveMainActivation()
    {
        // A click on the overlay while it's already active: no WM_NCACTIVATE follows, so nothing consumes the flag.
        _tracker.OverlayMouseActivate();
        _tracker.MainActivated();

        Assert.False(_tracker.KeepMainFrameActive(activating: false)); // a real deactivation later paints inactive
    }

    [Fact]
    public void OverlayDeactivationClearsTheFlag()
    {
        _tracker.OverlayMouseActivate();
        _tracker.OverlayDeactivated();

        Assert.False(_tracker.KeepMainFrameActive(activating: false));
    }

    [Fact]
    public void ActivatingTheFrameIsNeverIntercepted()
    {
        _tracker.OverlayMouseActivate();

        Assert.False(_tracker.KeepMainFrameActive(activating: true));
    }

    [Fact]
    public void ClickWhileAnotherAppIsInFrontStillKeepsMainFrameActive()
    {
        // Bringing Matinee forward activates the main window synchronously (WM_ACTIVATE on the same thread) before
        // Avalonia's SetFocus moves activation to the overlay (WM_NCACTIVATE(FALSE) on main).
        _tracker.OverlayMouseActivate(bringForward: () => _tracker.MainActivated());

        Assert.True(_tracker.KeepMainFrameActive(activating: false));
    }
}
