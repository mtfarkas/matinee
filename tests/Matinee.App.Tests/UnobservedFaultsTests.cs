using System.Runtime.CompilerServices;

namespace Matinee.App.Tests;

public class UnobservedFaultsTests
{
    [Fact]
    public async Task ProbeConfirmsItsControlWasFinalized()
    {
        using var probe = new UnobservedFaults("probe-control-check");

        var unobserved = await probe.AfterAsync(() => Task.CompletedTask);

        Assert.True(probe.ControlSeen);
        Assert.Empty(unobserved);
    }

    [Fact]
    public async Task ProbeSeesAnUnobservedFault()
    {
        using var probe = new UnobservedFaults("probe-sees-fault");

        var unobserved = await probe.AfterAsync(() =>
        {
            LeaveFaulted();
            return Task.CompletedTask;
        });

        Assert.Equal("probe-sees-fault work", Assert.Single(unobserved).Message);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void LeaveFaulted() => _ = Task.FromException(new InvalidOperationException("probe-sees-fault work"));
}
