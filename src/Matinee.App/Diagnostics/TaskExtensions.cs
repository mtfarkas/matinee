namespace Matinee.App.Diagnostics;

/// <summary>Fire-and-forget with a backstop: a task started and not awaited still has its fault reported (the notice
/// "Something went wrong."), instead of vanishing. Cancellations are normal (a page left, a load superseded) and are
/// ignored.</summary>
public static class TaskExtensions
{
    /// <summary>Set once by the app (to <see cref="AppServices.HandleUnhandled"/>, posted to the UI thread). Null in tests
    /// that don't care: faults are then only observed.</summary>
    public static Action<Exception>? FaultReporter { get; set; }

    /// <summary>Observes <paramref name="task"/>: a fault, now or later, goes to <see cref="FaultReporter"/>.</summary>
    public static void Forget(this Task task) =>
        task.ContinueWith(static t => Report(t.Exception!), CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

    /// <summary>Reports a fault the way <see cref="Forget"/> does (an <c>async void</c> handler's leftover exception).</summary>
    public static void Report(Exception error)
    {
        var single = error is AggregateException { InnerExceptions.Count: 1 } aggregate ? aggregate.InnerExceptions[0] : error;
        if (single is OperationCanceledException) return;
        FaultReporter?.Invoke(single);
    }
}
