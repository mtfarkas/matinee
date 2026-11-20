using Avalonia.Controls;
using Matinee.App.Platform;
using Matinee.Core.Settings;

namespace Matinee.App.Tests;

public class WindowPlacementRulesTests
{
    private static readonly ScreenArea Primary = new(0, 0, 1920, 1040);
    private static readonly ScreenArea Right = new(1920, 0, 2560, 1400);

    private static WindowPlacement Fit(WindowPlacement saved, params ScreenArea[] areas) =>
        WindowPlacementRules.Fit(saved, areas.Length == 0 ? [Primary] : areas, Primary);

    [Fact]
    public void OnScreenBoundsAreKept() =>
        Assert.Equal(new WindowPlacement(100, 100, 1200, 800, false), Fit(new WindowPlacement(100, 100, 1200, 800, false)));

    [Fact]
    public void BoundsOnSecondMonitorAreKept() =>
        Assert.Equal(new WindowPlacement(2000, 100, 1200, 800, false), Fit(new WindowPlacement(2000, 100, 1200, 800, false), Primary, Right));

    [Fact]
    public void BoundsOnUnpluggedMonitorMoveToPrimaryCenter() =>
        Assert.Equal(new WindowPlacement(260, 70, 1400, 900, false), Fit(new WindowPlacement(-1600, 120, 1400, 900, false)));

    [Fact]
    public void HalfVisibleWindowIsMovedFullyOnScreen() =>
        Assert.Equal(new WindowPlacement(920, 100, 1000, 700, false), Fit(new WindowPlacement(1500, 100, 1000, 700, false)));

    [Fact]
    public void BarelyVisibleTitleBarIsMoved() =>
        Assert.Equal(new WindowPlacement(460, 170, 1000, 700, false), Fit(new WindowPlacement(1860, 100, 1000, 700, false)));

    [Fact]
    public void TitleBarAboveTheScreenIsMoved() =>
        Assert.Equal(new WindowPlacement(360, 120, 1200, 800, false), Fit(new WindowPlacement(100, -500, 1200, 800, false)));

    [Fact]
    public void LargerThanPrimaryIsClamped() =>
        Assert.Equal(new WindowPlacement(0, 0, 1920, 1040, false), Fit(new WindowPlacement(0, 0, 2500, 1400, false)));

    [Fact]
    public void LargerThanPrimaryAndOffScreenIsClampedAndPlaced() =>
        Assert.Equal(new WindowPlacement(0, 0, 1920, 1040, true), Fit(new WindowPlacement(-3000, 0, 2500, 1400, true)));

    [Fact]
    public void MaximizedFlagIsKept() =>
        Assert.True(Fit(new WindowPlacement(100, 100, 1200, 800, true)).Maximized);

    [Fact]
    public void ScreenThatShrankKeepsTheWindowInside() =>
        // Saved on a 2560 px wide screen that's now 1920: kept on it, pulled in from the right edge.
        Assert.Equal(new WindowPlacement(120, 0, 1800, 1040, false), Fit(new WindowPlacement(600, 50, 1800, 1200, false)));

    [Fact]
    public void WindowOnSecondMonitorIsKeptInsideIt() =>
        Assert.Equal(new WindowPlacement(3280, 100, 1200, 800, false), Fit(new WindowPlacement(3400, 100, 1200, 800, false), Primary, Right));

    [Theory]
    [InlineData(WindowState.Maximized, WindowState.Normal, WindowState.Normal, true)]
    [InlineData(WindowState.FullScreen, WindowState.Maximized, WindowState.Maximized, true)]
    [InlineData(WindowState.FullScreen, WindowState.Normal, WindowState.Normal, false)]
    [InlineData(WindowState.Minimized, WindowState.Normal, WindowState.Maximized, true)]
    [InlineData(WindowState.Minimized, WindowState.Normal, WindowState.Normal, false)]
    [InlineData(WindowState.Normal, WindowState.Maximized, WindowState.Maximized, false)]
    public void SavedAsMaximizedFollowsTheLastShownState(WindowState current, WindowState beforeFullscreen,
        WindowState lastShown, bool expected) =>
        Assert.Equal(expected, WindowPlacementRules.SavedAsMaximized(current, beforeFullscreen, lastShown));
}
