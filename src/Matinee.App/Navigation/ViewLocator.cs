using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Matinee.App.Navigation;

/// <summary>Maps view models to views with a plain switch: no reflection, no naming conventions, trim-safe.
/// Every screen task adds its pair here.</summary>
public sealed class ViewLocator : IDataTemplate
{
    public static Control Create(object viewModel) => viewModel switch
    {
        Features.Login.LoginViewModel => new Features.Login.LoginView(),
        Features.Shell.ShellViewModel => new Features.Shell.ShellView(),
        Features.Home.HomeViewModel => new Features.Home.HomeView(),
        Features.Library.LibraryViewModel => new Features.Library.LibraryView(),
        Features.Series.SeriesViewModel => new Features.Series.SeriesView(),
        Features.Series.SeasonViewModel => new Features.Series.SeasonView(),
        Features.Details.DetailsViewModel => new Features.Details.DetailsView(),
        Features.Search.SearchViewModel => new Features.Search.SearchView(),
        Features.Settings.AccountViewModel => new Features.Settings.AccountView(),
        Features.Shell.PlaceholderPageViewModel page => Placeholder(page.Title, "Coming soon"),
        PlaceholderScreenViewModel placeholder => Placeholder(placeholder.Title, placeholder.Message),
        _ => Placeholder(viewModel.GetType().Name, "No view registered."),
    };

    public Control? Build(object? param) => param is null ? null : Create(param);

    public bool Match(object? data) => data is ObservableObject;

    private static Control Placeholder(string title, string? message) => new StackPanel
    {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        Spacing = 8,
        Children =
        {
            new TextBlock { Text = title, Classes = { "display" } },
            new TextBlock { Text = message ?? "", Classes = { "caption" } },
        },
    };
}
