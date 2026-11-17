namespace Matinee.Core.Playback;

public enum ResumeChoice { Resume, StartOver }

/// <summary>Everything the player needs to start: the item, its direct-play source, the tracks to select and where to start.</summary>
public sealed record PlayRequest(MediaItem Item, PlaybackSource Source, TrackSelection Tracks, TimeSpan StartPosition);
