using Matinee.App.Platform.Linux;

namespace Matinee.App.Tests;

public sealed class LinuxKeepAwakeTests
{
    private sealed class FakeInhibitor : IInhibitor
    {
        public int Calls;
        public int Active;
        public string? Reason;
        public bool Fail;

        public Task<IAsyncDisposable> InhibitAsync(string reason)
        {
            Calls++;
            if (Fail) throw new InvalidOperationException("no portal");
            Reason = reason;
            Active++;
            return Task.FromResult<IAsyncDisposable>(new Hold(this));
        }

        private sealed class Hold(FakeInhibitor owner) : IAsyncDisposable
        {
            public ValueTask DisposeAsync()
            {
                owner.Active--;
                return ValueTask.CompletedTask;
            }
        }
    }

    private readonly List<Exception> _logged = [];

    [Fact]
    public async Task SetTrueTwiceInhibitsOnce()
    {
        var inhibitor = new FakeInhibitor();
        var awake = new LinuxKeepAwake(inhibitor, _logged.Add);

        awake.Set(true);
        awake.Set(true);
        await awake.Idle;

        Assert.Equal(1, inhibitor.Calls);
        Assert.Equal(1, inhibitor.Active);
        Assert.Equal("Playing a video", inhibitor.Reason);
    }

    [Fact]
    public async Task SetFalseReleases()
    {
        var inhibitor = new FakeInhibitor();
        var awake = new LinuxKeepAwake(inhibitor, _logged.Add);

        awake.Set(true);
        awake.Set(false);
        await awake.Idle;

        Assert.Equal(0, inhibitor.Active);
    }

    [Fact]
    public async Task FailureIsLoggedNotThrown()
    {
        var inhibitor = new FakeInhibitor { Fail = true };
        var awake = new LinuxKeepAwake(inhibitor, _logged.Add);

        awake.Set(true);
        await awake.Idle;
        awake.Set(false);
        await awake.Idle;

        Assert.Single(_logged);
    }

    [Fact]
    public async Task FallbackUsesSecondaryWhenPrimaryFails()
    {
        var secondary = new FakeInhibitor();
        var fallback = new FallbackInhibitor(new FakeInhibitor { Fail = true }, secondary);

        await using var hold = await fallback.InhibitAsync("Playing a video");

        Assert.Equal(1, secondary.Active);
    }
}
