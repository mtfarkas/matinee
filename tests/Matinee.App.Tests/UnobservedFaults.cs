using System.Runtime.CompilerServices;

namespace Matinee.App.Tests;

/// <summary>Records faults of tasks nobody observed whose message carries <c>marker</c> (the event is process-wide, so
/// other tests' faults are filtered out). A control fault, left unobserved on purpose, proves the GC really finalized:
/// without it, "nothing seen" couldn't be told apart from "nothing collected yet".</summary>
public sealed class UnobservedFaults : IDisposable
{
    private const int MaxRounds = 10;
    private readonly string _marker;
    private readonly string _control;
    private readonly List<Exception> _seen = [];
    private bool _controlSeen;

    public UnobservedFaults(string marker)
    {
        _marker = marker;
        _control = $"{marker} control";
        TaskScheduler.UnobservedTaskException += OnUnobserved;
    }

    /// <summary>True once <see cref="AfterAsync"/> has seen its control fault finalized.</summary>
    public bool ControlSeen
    {
        get { lock (_seen) return _controlSeen; }
    }

    /// <summary>Runs <paramref name="work"/> in a frame of its own (so no task it made stays rooted), leaves the control
    /// fault unobserved, then collects until the control has been seen. Throws when it never is.</summary>
    /// <returns>The unobserved faults carrying the marker, the control excluded.</returns>
    public async Task<IReadOnlyList<Exception>> AfterAsync(Func<Task> work)
    {
        await RunUnrooted(work);
        LeaveControl();
        for (var round = 0; round < MaxRounds && !ControlSeen; round++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        if (!ControlSeen)
            throw new Xunit.Sdk.XunitException("GC didn't finalize: this run can't tell whether faults went unobserved");
        lock (_seen) return _seen.ToList();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task RunUnrooted(Func<Task> work) => work();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void LeaveControl() => _ = Task.FromException(new InvalidOperationException(_control));

    private void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        var matching = e.Exception.Flatten().InnerExceptions.Where(x => x.Message.Contains(_marker, StringComparison.Ordinal)).ToList();
        if (matching.Count == 0) return;
        lock (_seen)
        {
            foreach (var error in matching)
            {
                if (error.Message == _control) _controlSeen = true;
                else _seen.Add(error);
            }
        }
        e.SetObserved();
    }

    public void Dispose() => TaskScheduler.UnobservedTaskException -= OnUnobserved;
}
