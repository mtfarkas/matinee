using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Matinee.App.Features.Cards;
using Matinee.App.Features.Shell;
using Matinee.Core;

namespace Matinee.App.Features.Home;

public sealed record HomeRow(string Title, IReadOnlyList<MediaCardViewModel> Items);

/// <summary>Next Up, Continue Watching, then "Recently added" per library. All requests start together; empty rows
/// are hidden.</summary>
public sealed partial class HomeViewModel(ShellContext context, ShellViewModel shell) : ServerPageViewModel(context)
{
    private const int NextUpLimit = 12, ResumeLimit = 12, LatestLimit = 16;

    public ObservableCollection<MediaCardViewModel> NextUp { get; } = [];
    public ObservableCollection<MediaCardViewModel> ContinueWatching { get; } = [];
    public ObservableCollection<HomeRow> RecentlyAdded { get; } = [];

    [ObservableProperty]
    public partial bool HasNextUp { get; private set; }

    [ObservableProperty]
    public partial bool HasContinueWatching { get; private set; }

    protected override async Task LoadAsync(CancellationToken ct)
    {
        var nextUp = Server.GetNextUpAsync(NextUpLimit, ct);
        var resume = Server.GetResumeAsync(ResumeLimit, ct);
        var libraries = shell.GetLibrariesAsync(ct);

        var latest = (await libraries).Select(async library =>
            (library, items: await Server.GetLatestAsync(library.Id, LatestLimit, ct))).ToList();
        await Task.WhenAll(nextUp, resume, Task.WhenAll(latest));

        Replace(NextUp, (await nextUp).Select(i => new MediaCardViewModel(i, CardShape.Landscape, shell)));
        Replace(ContinueWatching, (await resume).Select(i => new MediaCardViewModel(i, CardShape.Landscape, shell)));
        Replace(RecentlyAdded, latest
            .Select(t => t.Result)
            .Where(t => t.items.Count > 0)
            .Select(t => new HomeRow($"Recently added in {t.library.Name}",
                t.items.Select(i => new MediaCardViewModel(i, CardShape.Poster, shell)).ToList())));
        HasNextUp = NextUp.Count > 0;
        HasContinueWatching = ContinueWatching.Count > 0;
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items) target.Add(item);
    }
}
