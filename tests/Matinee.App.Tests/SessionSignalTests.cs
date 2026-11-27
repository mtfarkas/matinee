using Matinee.App.Platform.Windows;

namespace Matinee.App.Tests;

public sealed class SessionSignalTests
{
    private const uint QueryEndSession = 0x11, EndSession = 0x16, Close = 0x10;
    private const nint CloseApp = 0x1, Logoff = unchecked((int)0x80000000);

    [Theory]
    [InlineData(0x11u, 0, 0x1, SessionSignal.SetupWantsClose)]
    [InlineData(0x16u, 1, 0x1, SessionSignal.SetupWantsClose)]
    [InlineData(0x11u, 0, 0x0, SessionSignal.SessionEnding)]
    [InlineData(0x11u, 0, unchecked((int)0x80000000), SessionSignal.SessionEnding)] // ENDSESSION_LOGOFF
    [InlineData(0x16u, 0, 0x1, SessionSignal.None)]  // the end was cancelled
    [InlineData(0x10u, 0, 0x0, SessionSignal.None)]  // WM_CLOSE
    public void ClassifiesSessionMessages(uint msg, int wParam, int lParam, SessionSignal expected) =>
        Assert.Equal(expected, SessionSignals.Classify(msg, wParam, lParam));

    [Fact]
    public void SetupCloseRequestIsHandledOnce()
    {
        var watcher = new SessionWatcher();
        var raised = 0;
        watcher.SetupWantsClose += () => raised++;

        // Restart Manager asks every top-level window: the main window and the player overlay, query then end.
        for (var window = 0; window < 2; window++)
        {
            watcher.OnMessage(QueryEndSession, 0, CloseApp);
            watcher.OnMessage(EndSession, 1, CloseApp);
        }

        Assert.Equal(1, raised);
        Assert.True(watcher.ClosingForSetup);
        Assert.False(watcher.SessionEnding);
    }

    [Fact]
    public void ASessionEndIsNotASetupClose()
    {
        var watcher = new SessionWatcher();
        var raised = 0;
        watcher.SetupWantsClose += () => raised++;

        watcher.OnMessage(Close, 0, 0);
        Assert.False(watcher.SessionEnding);

        watcher.OnMessage(QueryEndSession, 0, Logoff);
        watcher.OnMessage(EndSession, 1, Logoff);

        Assert.Equal(0, raised);
        Assert.True(watcher.SessionEnding);
        Assert.False(watcher.ClosingForSetup);
    }

    [Fact]
    public void ACancelledSessionEndIsForgotten()
    {
        var watcher = new SessionWatcher();

        watcher.OnMessage(QueryEndSession, 0, Logoff);
        watcher.OnMessage(EndSession, 0, Logoff); // another app refused: the session goes on

        Assert.False(watcher.SessionEnding);
    }

    /// <summary>The lifetime's own TryShutdown (the last window closed) raises ShutdownRequested too: only one the
    /// operating system started counts as the session ending.</summary>
    [Fact]
    public void OnlyAnOSShutdownRequestEndsTheSession()
    {
        var watcher = new SessionWatcher();

        watcher.OnShutdownRequested(isOSShutdown: false);
        Assert.False(watcher.SessionEnding);

        watcher.OnShutdownRequested(isOSShutdown: true);
        Assert.True(watcher.SessionEnding);
        Assert.False(watcher.ClosingForSetup);
    }

    /// <summary>A main window closed for the operating system (Restart Manager through Avalonia's own window, say) is
    /// no plain close; the user's close and the app's own shutdown are.</summary>
    [Fact]
    public void AWindowClosedForTheOSIsNotAPlainClose()
    {
        var watcher = new SessionWatcher();

        watcher.OnWindowClosing(Avalonia.Controls.WindowCloseReason.WindowClosing);
        watcher.OnWindowClosing(Avalonia.Controls.WindowCloseReason.ApplicationShutdown);
        Assert.False(watcher.SessionEnding);

        watcher.OnWindowClosing(Avalonia.Controls.WindowCloseReason.OSShutdown);
        Assert.True(watcher.SessionEnding);
        Assert.False(watcher.ClosingForSetup);
    }

    /// <summary>A test run is not a session end: a plain close must still install.</summary>
    [WindowsFact]
    public void TheSystemIsNotShuttingDownNow()
    {
        if (OperatingSystem.IsWindows()) Assert.False(SessionWatcher.IsSystemShuttingDown());
    }
}
