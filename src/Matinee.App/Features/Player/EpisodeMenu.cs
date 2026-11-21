using CommunityToolkit.Mvvm.ComponentModel;
using Matinee.App.Formatting;
using Matinee.Core;

namespace Matinee.App.Features.Player;

/// <summary>A season in the episode menu. <see cref="IsExpanded"/> starts true only for the season holding the episode
/// now playing; the view toggles it, and a rebuild (new episode or refreshed list) resets it.</summary>
public sealed partial class SeasonGroup(string title, IReadOnlyList<EpisodeEntry> episodes, bool isExpanded) : ObservableObject
{
    public string Title { get; } = title;
    public IReadOnlyList<EpisodeEntry> Episodes { get; } = episodes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Rows))]
    public partial bool IsExpanded { get; set; } = isExpanded;

    /// <summary>What the view lists: the episodes while expanded, none while collapsed, so a collapsed season builds no
    /// rows and loads no thumbnails (a long series would otherwise fetch every one on the first open).</summary>
    public IReadOnlyList<EpisodeEntry> Rows => IsExpanded ? Episodes : [];
}

/// <summary>An episode row in the episode menu: thumbnail with watched/progress, "S2 E5", name and overview.</summary>
public sealed record EpisodeEntry(MediaItem Episode, bool IsCurrent)
{
    /// <summary>"S2 E5"; "E5" with no season (the "Other" group); null with no episode number (the line is then not
    /// shown).</summary>
    public string? Code { get; } = Labels.EpisodeCode(Episode) ?? (Episode.EpisodeNumber is { } n ? $"E{n}" : null);
    public bool HasCode => Code is not null;
    public string Name => Episode.Name;
    public string? Overview => Episode.Overview;
    public bool HasOverview => !string.IsNullOrWhiteSpace(Overview);
    public ImageRef? Image => Episode.Landscape ?? Episode.Backdrop;
    /// <summary>None on the current row: its resume point is from when it started, and the seek bar shows where it is.</summary>
    public double? Progress { get; } = IsCurrent ? null : Labels.Progress(Episode);
    public bool HasProgress => Progress is not null;
    public bool Played => Episode.Played;
}

public static class EpisodeMenuBuilder
{
    /// <summary>Seasons in order (Specials first, numbered seasons ascending, "Other" for no season last), each by
    /// episode number with unnumbered episodes last. Only the current episode's season starts expanded, except that a
    /// season found in <paramref name="keepExpansionFrom"/> (the menu this one replaces, after a list refresh for the
    /// same episode) keeps whatever the user left it at.</summary>
    public static IReadOnlyList<SeasonGroup> Build(IReadOnlyList<MediaItem> episodes, string currentId,
        IReadOnlyList<SeasonGroup>? keepExpansionFrom = null)
    {
        var kept = keepExpansionFrom?.ToDictionary(g => g.Title, g => g.IsExpanded) ?? [];
        return episodes
            .GroupBy(e => e.SeasonNumber)
            .OrderBy(g => g.Key is null).ThenBy(g => g.Key)
            .Select(g =>
            {
                var title = g.Key switch { null => "Other", 0 => "Specials", { } n => $"Season {n}" };
                return new SeasonGroup(
                    title,
                    g.OrderBy(e => e.EpisodeNumber is null).ThenBy(e => e.EpisodeNumber)
                        .Select(e => new EpisodeEntry(e, e.Id == currentId))
                        .ToList(),
                    kept.TryGetValue(title, out var expanded) ? expanded : g.Any(e => e.Id == currentId));
            })
            .ToList();
    }
}
