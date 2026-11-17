namespace Matinee.Core;

public sealed record Chapter(string? Name, TimeSpan Start);

public enum SegmentKind { Intro, Outro }

public sealed record SkipSegment(SegmentKind Kind, TimeSpan Start, TimeSpan End);
