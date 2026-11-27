using Matinee.App.Updates;
using Matinee.Update;

namespace Matinee.App.Tests;

/// <summary>
/// The real launcher, with a harmless stand-in for the setup: <c>cmd.exe</c>, which waits a moment (pinging this
/// machine) and exits with 3. Never a real setup.
/// </summary>
public sealed class SetupLauncherTests
{
    // A folder of its own, so the update lock's name is this test's alone.
    private readonly string _install = Path.Combine(Path.GetTempPath(), "matinee-launcher-" + Guid.NewGuid().ToString("N"));

    private static string Cmd => Path.Combine(Environment.SystemDirectory, "cmd.exe");

    /// <summary>Holds the lock while the "setup" runs (a second start is refused), hands back its exit code, and lets go once it has exited.</summary>
    [WindowsFact]
    public async Task HoldsTheUpdateLockUntilTheSetupExitsAndReportsItsExitCode()
    {
        if (!OperatingSystem.IsWindows()) return;
        var launcher = new SetupLauncher();

        var running = launcher.TryStart(Cmd, ["/d", "/c", "ping -n 3 127.0.0.1 >nul & exit 3"], _install);

        Assert.NotNull(running);
        Assert.True(UpdateLock.IsHeld(_install));
        Assert.Null(launcher.TryStart(Cmd, ["/d", "/c", "exit 0"], _install));
        Assert.Equal(3, await running.WaitAsync(Wait.DefaultTimeout));
        Assert.False(UpdateLock.IsHeld(_install));
    }

    /// <summary>A setup that ends at once still reports its exit code (Exited can come before Start returns), and the lock goes with it.</summary>
    [WindowsFact]
    public async Task ASetupThatEndsAtOnceStillReportsItsExitCode()
    {
        if (!OperatingSystem.IsWindows()) return;
        var launcher = new SetupLauncher();

        var running = launcher.TryStart(Cmd, ["/d", "/c", "exit 3"], _install);

        Assert.NotNull(running);
        Assert.Equal(3, await running.WaitAsync(Wait.DefaultTimeout));
        Assert.False(UpdateLock.IsHeld(_install));
        // Free again: the next start goes ahead.
        var again = launcher.TryStart(Cmd, ["/d", "/c", "exit 0"], _install);
        Assert.NotNull(again);
        Assert.Equal(0, await again.WaitAsync(Wait.DefaultTimeout));
    }

    /// <summary>A setup that can't be started leaves the lock free.</summary>
    [WindowsFact]
    public void ASetupThatWontStartLeavesTheLockFree()
    {
        if (!OperatingSystem.IsWindows()) return;

        Assert.Null(new SetupLauncher().TryStart(Path.Combine(_install, "missing-setup.exe"), [], _install));

        Assert.False(UpdateLock.IsHeld(_install));
    }
}
