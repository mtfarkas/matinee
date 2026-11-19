namespace Matinee.Core.Threading;

/// <summary>
/// The synchronization context an object was created on (the UI thread in the app; none in plain unit tests, where work
/// runs inline). <see cref="Post"/> always defers, for work that must not re-enter its caller (timer ticks);
/// <see cref="Run"/> runs inline when the caller is already on the context.
/// </summary>
public sealed class UiContext
{
    private readonly SynchronizationContext? _context;

    private UiContext(SynchronizationContext? context) => _context = context;

    /// <summary>Captures <see cref="SynchronizationContext.Current"/>, which may be null.</summary>
    public static UiContext Capture() => new(SynchronizationContext.Current);

    /// <summary>Posts <paramref name="action"/> to the context; runs it inline when there is none.</summary>
    public void Post(Action action)
    {
        if (_context is null) action();
        else _context.Post(static state => ((Action)state!)(), action);
    }

    /// <summary>Runs <paramref name="action"/> inline when there's no context or the caller is on it; otherwise posts.</summary>
    public void Run(Action action)
    {
        if (_context is null || SynchronizationContext.Current == _context) action();
        else _context.Post(static state => ((Action)state!)(), action);
    }

    /// <summary><see cref="Post"/> as a delegate, for <c>Action&lt;Action&gt; post</c> parameters.</summary>
    public Action<Action> AsPost() => Post;
}
