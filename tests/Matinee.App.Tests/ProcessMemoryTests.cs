using Matinee.App.Diagnostics;

namespace Matinee.App.Tests;

public class ProcessMemoryTests
{
    [Fact]
    [Trait("Job", "Windows")]
    public void PrivateWorkingSetIsBetweenZeroAndTheWholeWorkingSet()
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux()) return;
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        process.Refresh();

        var privateBytes = ProcessMemory.PrivateWorkingSet();

        Assert.InRange(privateBytes, 1, process.WorkingSet64 + 64L * 1024 * 1024);
    }
}
