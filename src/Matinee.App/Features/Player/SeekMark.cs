using Matinee.Core;

namespace Matinee.App.Features.Player;

public enum SeekMarkKind { Chapter, Intro, Outro }

/// <summary>A mark on the progress bar, as fractions of the duration (0–1). Chapters are ticks (End == Start); intro and
/// outro segments are ranges.</summary>
public sealed record SeekMark(SeekMarkKind Kind, double Start, double End);

/// <summary>A season in the episode menu.</summary>
public sealed record SeasonGroup(string Title, IReadOnlyList<EpisodeEntry> Episodes);

/// <summary>An episode in the episode menu. <see cref="Label"/> is "E5 · The Trial".</summary>
public sealed record EpisodeEntry(MediaItem Episode, string Label, bool IsCurrent);
