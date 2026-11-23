using Matinee.App.Diagnostics;

namespace Matinee.App.Tests;

public class ProcessMemoryTests
{
    [WindowsFact]
    public void PrivateWorkingSetIsBetweenZeroAndTheWholeWorkingSet()
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        process.Refresh();

        var privateBytes = ProcessMemory.PrivateWorkingSet();

        Assert.InRange(privateBytes, 1, process.WorkingSet64 + 64L * 1024 * 1024);
    }
}
