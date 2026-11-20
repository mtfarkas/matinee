using CommunityToolkit.Mvvm.ComponentModel;

namespace Matinee.App.Navigation;

/// <summary>The shell's back stack. A page keeps its state while another is pushed over it; popped and reset pages
/// are closed, which cancels their work.</summary>
public sealed class Navigator : ObservableObject
{
    private readonly Stack<PageViewModel> _stack = new();

    public PageViewModel? Current => _stack.Count > 0 ? _stack.Peek() : null;

    public bool CanGoBack => _stack.Count > 1;

    public void Push(PageViewModel page)
    {
        _stack.Push(page);
        Changed();
        page.Open();
    }

    public void GoBack()
    {
        if (!CanGoBack) return;
        _stack.Pop().Close();
        Changed();
        Current?.OnRevealed();
    }

    /// <summary>Back to the bottom page, which keeps its state (re-clicking the current rail item).</summary>
    public void PopToRoot()
    {
        if (!CanGoBack) return;
        while (_stack.Count > 1) _stack.Pop().Close();
        Changed();
        Current?.OnRevealed();
    }

    /// <summary>Closes every page (the shell is going away).</summary>
    public void Clear()
    {
        while (_stack.Count > 0) _stack.Pop().Close();
        Changed();
    }

    /// <summary>Clears the stack and shows <paramref name="root"/> (rail clicks).</summary>
    public void Reset(PageViewModel root)
    {
        while (_stack.Count > 0) _stack.Pop().Close();
        Push(root);
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(Current));
        OnPropertyChanged(nameof(CanGoBack));
    }
}
