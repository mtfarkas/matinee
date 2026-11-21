namespace Matinee.App.Features.Player;

public enum SeekMarkKind { Chapter, Intro, Outro }

/// <summary>A mark on the progress bar, as fractions of the duration (0–1). Chapters are ticks (End == Start); intro and
/// outro segments are ranges.</summary>
public sealed record SeekMark(SeekMarkKind Kind, double Start, double End);
