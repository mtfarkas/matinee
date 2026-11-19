using Matinee.Core.Threading;

namespace Matinee.Core.Tests;

public class UiContextTests
{
    private sealed class QueueContext : SynchronizationContext
    {
        public List<Action> Queued { get; } = [];
        public override void Post(SendOrPostCallback d, object? state) { lock (Queued) Queued.Add(() => d(state)); }
    }

    private static T On<T>(SynchronizationContext? context, Func<T> body)
    {
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        try { return body(); }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    [Fact]
    public void PostWithoutContextRunsInline()
    {
        var ran = false;
        On<object?>(null, () => { UiContext.Capture().Post(() => ran = true); return null; });
        Assert.True(ran);
    }

    [Fact]
    public void PostOnContextAlwaysQueues()
    {
        var context = new QueueContext();
        var ran = false;
        On<object?>(context, () => { UiContext.Capture().Post(() => ran = true); return null; });
        Assert.False(ran);
        Assert.Single(context.Queued).Invoke();
        Assert.True(ran);
    }

    [Fact]
    public void RunOnContextRunsInline()
    {
        var context = new QueueContext();
        var ran = false;
        On<object?>(context, () => { UiContext.Capture().Run(() => ran = true); return null; });
        Assert.True(ran);
        Assert.Empty(context.Queued);
    }

    [Fact]
    public async Task RunFromAnotherThreadQueues()
    {
        var context = new QueueContext();
        var ui = On(context, UiContext.Capture);
        var ran = false;
        await Task.Run(() => ui.Run(() => ran = true));
        Assert.False(ran);
        Assert.Single(context.Queued);
    }

    [Fact]
    public void AsPostPosts()
    {
        var context = new QueueContext();
        var post = On(context, () => UiContext.Capture().AsPost());
        post(() => { });
        Assert.Single(context.Queued);
    }
}
