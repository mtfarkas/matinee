using CommunityToolkit.Mvvm.Input;
using Matinee.App.Features.Shell;
using Matinee.App.Navigation;

namespace Matinee.App.Features.Settings;

/// <summary>The account section of Settings (plan 4 adds the rest): who's signed in where, and sign out.</summary>
public sealed partial class AccountViewModel(ShellContext context) : PageViewModel
{
    public string ServerName => context.Account?.ServerName ?? context.ServerName;
    public string UserName => context.Account?.UserName ?? "";
    public string ServerAddress => context.Account?.ServerAddress ?? "";

    /// <summary>Revokes the token on the server (best effort), forgets the account and token, back to login.</summary>
    [RelayCommand]
    private Task SignOutAsync() => context.SignOutAsync?.Invoke() ?? Task.CompletedTask;
}
