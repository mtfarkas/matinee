using System.Runtime.CompilerServices;

namespace Matinee.App.Tests;

/// <summary>Records faults of tasks nobody observed whose message carries <c>marker</c> (the event is process-wide, so
/// other tests' faults are filtered out).</summary>
public sealed class UnobservedFaults : IDisposable
{
    private readonly string _marker;
    private readonly List<Exception> _seen = [];

    public UnobservedFaults(string marker)
    {
        _marker = marker;
        TaskScheduler.UnobservedTaskException += OnUnobserved;
    }

    /// <summary>Runs <paramref name="work"/> in a frame of its own (so no task it made stays rooted), then forces the
    /// finalizers that raise the event.</summary>
    public async Task<IReadOnlyList<Exception>> AfterAsync(Func<Task> work)
    {
        await RunUnrooted(work);
        for (var i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        lock (_seen) return _seen.ToList();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task RunUnrooted(Func<Task> work) => work();

    private void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        var matching = e.Exception.Flatten().InnerExceptions.Where(x => x.Message.Contains(_marker, StringComparison.Ordinal)).ToList();
        if (matching.Count == 0) return;
        lock (_seen) _seen.AddRange(matching);
        e.SetObserved();
    }

    public void Dispose() => TaskScheduler.UnobservedTaskException -= OnUnobserved;
}
