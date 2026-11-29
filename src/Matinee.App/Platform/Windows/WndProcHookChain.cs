using System.Runtime.CompilerServices;
using Avalonia.Controls;

namespace Matinee.App.Platform.Windows;

/// <summary>
/// All of Matinee's hooks on one window's procedure. Add hooks through <see cref="Add(TopLevel, Win32Properties.CustomWndProcHookCallback)"/>,
/// never through <see cref="Win32Properties.AddWndProcHookCallback"/>. Avalonia chains its hooks as one multicast
/// delegate: every hook runs, and the last one's return value is the answer, so a hook that only watches (returns 0)
/// overwrites the answer of a hook added before it. That's how the session watcher, which hooks the overlay as it
/// opens, turned OverlayLink's MA_NOACTIVATE into 0 and lost the overlay's clicks on the first video after launch.
/// Here every hook still sees every message, and the first hook to handle one keeps its answer.
/// </summary>
internal sealed class WndProcHookChain
{
    private static readonly ConditionalWeakTable<TopLevel, WndProcHookChain> Chains = [];

    // Replaced, never changed, on Add and Remove: Invoke runs on every message and walks it without a copy, and a hook
    // that adds or removes hooks while it runs doesn't change the walk under way.
    private Win32Properties.CustomWndProcHookCallback[] _hooks = [];

    /// <summary>Adds <paramref name="hook"/> to <paramref name="window"/>'s chain, registering the chain with Avalonia
    /// on the first hook. The window keeps the chain alive as long as its procedure may call it.</summary>
    public static void Add(TopLevel window, Win32Properties.CustomWndProcHookCallback hook)
    {
        if (!Chains.TryGetValue(window, out var chain))
        {
            chain = new WndProcHookChain();
            Chains.Add(window, chain);
            Win32Properties.AddWndProcHookCallback(window, chain.Invoke);
        }
        chain.Add(hook);
    }

    public static void Remove(TopLevel window, Win32Properties.CustomWndProcHookCallback hook)
    {
        if (Chains.TryGetValue(window, out var chain)) chain.Remove(hook);
    }

    public void Add(Win32Properties.CustomWndProcHookCallback hook) => _hooks = [.. _hooks, hook];

    public void Remove(Win32Properties.CustomWndProcHookCallback hook)
    {
        var at = Array.IndexOf(_hooks, hook);
        if (at >= 0) _hooks = [.. _hooks.AsSpan(0, at), .. _hooks.AsSpan(at + 1)];
    }

    /// <summary>Runs every hook in the order added. The answer is the first handling hook's; with none, the message goes
    /// on to Avalonia.</summary>
    public nint Invoke(nint hwnd, uint msg, nint wParam, nint lParam, ref bool handled)
    {
        nint answer = 0;
        foreach (var hook in _hooks)
        {
            var handledByThis = false;
            var result = hook(hwnd, msg, wParam, lParam, ref handledByThis);
            if (!handledByThis || handled) continue;
            handled = true;
            answer = result;
        }
        return answer;
    }
}
