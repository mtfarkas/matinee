using Matinee.App.Platform.Windows;

namespace Matinee.App.Tests;

public sealed class MeteredConnectionTests
{
    /// <summary>The real Network List Manager is called through the vtable (a wrong slot would crash the run, not throw),
    /// here and on a pool thread. What it answers depends on the machine, so only that it answers is checked.</summary>
    [WindowsFact]
    public async Task AsksTheNetworkListManagerWithoutCrashingOnAnyThread()
    {
        if (!OperatingSystem.IsWindows()) return;
        MeteredConnection.IsMetered();
        await Task.Run(MeteredConnection.IsMetered);
    }
}
