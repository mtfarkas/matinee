using CommunityToolkit.Mvvm.ComponentModel;

namespace Matinee.App.Navigation;

public enum RootScreen { None, Login, Shell }

/// <summary>Implemented by root content that has its own back stack (the shell).</summary>
public interface IBackNavigable
{
    /// <returns>True when it went back.</returns>
    bool TryGoBack();
}

/// <summary>Root content that holds work to stop when it's replaced (the shell's pages).</summary>
public interface IClosable
{
    void Close();
}

/// <summary>What the main window shows (login or the shell) plus a transient one-line notice.</summary>
public sealed partial class RootViewModel(
    Func<string?, ObservableObject> createLogin,
    Func<ObservableObject> createShell,
    TimeProvider time) : ObservableObject
{
    private static readonly TimeSpan NoticeDuration = TimeSpan.FromSeconds(4);
    // Captured where the root is created (the UI thread in the app). Without one (plain unit tests) work runs inline.
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private ITimer? _noticeTimer;

    [ObservableProperty]
    public partial ObservableObject? Current { get; private set; }

    [ObservableProperty]
    public partial RootScreen Screen { get; private set; }

    [ObservableProperty]
    public partial string? Notice { get; private set; }

    public void ShowLogin(string? message) => Show(RootScreen.Login, createLogin(message));

    public void ShowShell() => Show(RootScreen.Shell, createShell());

    public bool TryGoBack() => Current is IBackNavigable back && back.TryGoBack();

    /// <summary>A non-blocking message at the bottom of the window that disappears after a few seconds.</summary>
    public void ShowNotice(string message)
    {
        Notice = message;
        _noticeTimer?.Dispose();
        _noticeTimer = time.CreateTimer(_ => OnUi(() => Notice = null), null, NoticeDuration, Timeout.InfiniteTimeSpan);
    }

    // SessionGuard can trigger this from a background continuation.
    private void Show(RootScreen screen, ObservableObject content) => OnUi(() =>
    {
        (Current as IClosable)?.Close();
        Current = content;
        Screen = screen;
    });

    private void OnUi(Action action)
    {
        if (_ui is null || SynchronizationContext.Current == _ui) action();
        else _ui.Post(_ => action(), null);
    }
}
