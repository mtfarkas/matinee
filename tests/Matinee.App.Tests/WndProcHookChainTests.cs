using Avalonia.Controls;
using Matinee.App.Platform.Windows;

namespace Matinee.App.Tests;

public sealed class WndProcHookChainTests
{
    private const uint WmMouseActivate = 0x0021;
    private const nint MaNoActivate = 3;

    private readonly WndProcHookChain _chain = new();

    private nint Send(uint msg, out bool handled)
    {
        handled = false;
        return _chain.Invoke(0, msg, 0, 0, ref handled);
    }

    private static nint Answer(nint value, ref bool handled)
    {
        handled = true;
        return value;
    }

    [Fact]
    public void AHookAddedLaterDoesNotOverwriteAnAnswer()
    {
        // The overlay answers MA_NOACTIVATE. The session watcher hooks every window as it opens, after OverlayLink, and
        // returns 0 from every message. Chained by Avalonia alone, the last hook's 0 was the answer, so Windows
        // activated the overlay on the click and, on the first video after launch, threw the button-down away.
        _chain.Add((nint _, uint msg, nint _, nint _, ref bool handled) =>
            msg == WmMouseActivate ? Answer(MaNoActivate, ref handled) : 0);
        _chain.Add((nint _, uint _, nint _, nint _, ref bool _) => 0);

        var answer = Send(WmMouseActivate, out var handled);

        Assert.True(handled);
        Assert.Equal(MaNoActivate, answer);
    }

    [Fact]
    public void EveryHookSeesTheMessageAfterOneHandlesIt()
    {
        var seen = new List<string>();
        _chain.Add((nint _, uint _, nint _, nint _, ref bool handled) => { seen.Add("first"); return Answer(1, ref handled); });
        _chain.Add((nint _, uint _, nint _, nint _, ref bool _) => { seen.Add("observer"); return 0; });

        Send(WmMouseActivate, out _);

        Assert.Equal(["first", "observer"], seen);
    }

    [Fact]
    public void TheFirstHookToHandleAMessageKeepsItsAnswer()
    {
        _chain.Add((nint _, uint _, nint _, nint _, ref bool handled) => Answer(1, ref handled));
        _chain.Add((nint _, uint _, nint _, nint _, ref bool handled) => Answer(2, ref handled));

        Assert.Equal(1, Send(WmMouseActivate, out var handled));
        Assert.True(handled);
    }

    [Fact]
    public void AMessageNoHookHandlesGoesOnToAvalonia()
    {
        _chain.Add((nint _, uint _, nint _, nint _, ref bool _) => 7);

        Assert.Equal(0, Send(WmMouseActivate, out var handled));
        Assert.False(handled);
    }

    [Fact]
    public void ARemovedHookIsNoLongerCalled()
    {
        var calls = 0;
        Win32Properties.CustomWndProcHookCallback hook =
            (nint _, uint _, nint _, nint _, ref bool _) => { calls++; return 0; };
        _chain.Add(hook);
        _chain.Remove(hook);

        Send(WmMouseActivate, out _);

        Assert.Equal(0, calls);
    }

    [Fact]
    public void AHookCanRemoveItselfWhileItRuns()
    {
        var after = 0;
        Win32Properties.CustomWndProcHookCallback? self = null;
        self = (nint _, uint _, nint _, nint _, ref bool _) => { _chain.Remove(self!); return 0; };
        _chain.Add(self);
        _chain.Add((nint _, uint _, nint _, nint _, ref bool _) => { after++; return 0; });

        Send(WmMouseActivate, out _);

        Assert.Equal(1, after);
    }
}
