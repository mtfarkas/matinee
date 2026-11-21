using Matinee.App.Formatting;
using Matinee.Core;

namespace Matinee.App.Features.Player;

/// <summary>A season in the episode menu. <see cref="IsExpanded"/> starts true only for the season holding the episode
/// now playing; the view toggles it, and a rebuild (new episode or refreshed list) resets it.</summary>
public sealed class SeasonGroup(string title, IReadOnlyList<EpisodeEntry> episodes, bool isExpanded)
{
    public string Title { get; } = title;
    public IReadOnlyList<EpisodeEntry> Episodes { get; } = episodes;
    public bool IsExpanded { get; set; } = isExpanded;
}

/// <summary>An episode row in the episode menu: thumbnail with watched/progress, "S2 E5", name and overview.</summary>
public sealed record EpisodeEntry(MediaItem Episode, bool IsCurrent)
{
    /// <summary>"S2 E5", or null without both numbers (the line is then not shown).</summary>
    public string? Code { get; } = Labels.EpisodeCode(Episode);
    public bool HasCode => Code is not null;
    public string Name => Episode.Name;
    public string? Overview => Episode.Overview;
    public bool HasOverview => !string.IsNullOrWhiteSpace(Overview);
    public ImageRef? Image => Episode.Landscape ?? Episode.Backdrop;
    public double? Progress { get; } = Labels.Progress(Episode);
    public bool HasProgress => Progress is not null;
    public bool Played => Episode.Played;
}

public static class EpisodeMenuBuilder
{
    /// <summary>Seasons in order (Specials first, numbered seasons ascending, "Other" for no season last), each by
    /// episode number with unnumbered episodes last.</summary>
    public static IReadOnlyList<SeasonGroup> Build(IReadOnlyList<MediaItem> episodes, string currentId) =>
        episodes
            .GroupBy(e => e.SeasonNumber)
            .OrderBy(g => g.Key is null).ThenBy(g => g.Key)
            .Select(g => new SeasonGroup(
                g.Key switch { null => "Other", 0 => "Specials", { } n => $"Season {n}" },
                g.OrderBy(e => e.EpisodeNumber is null).ThenBy(e => e.EpisodeNumber)
                    .Select(e => new EpisodeEntry(e, e.Id == currentId))
                    .ToList(),
                g.Any(e => e.Id == currentId)))
            .ToList();
}
