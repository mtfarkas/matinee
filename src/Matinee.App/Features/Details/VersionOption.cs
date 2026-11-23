using Matinee.App.Formatting;
using Matinee.Core;

namespace Matinee.App.Features.Details;

/// <summary>One entry in the version picker: a media source of the item and how it reads.</summary>
public sealed record VersionOption(PlaybackSource Source, string Label)
{
    /// <summary>Labelled from its <see cref="PlaybackSource.Version"/>; one with nothing to describe it reads
    /// "Version 2" (by <paramref name="number"/>, from 1).</summary>
    public static VersionOption For(PlaybackSource source, int number) =>
        new(source, source.Version is { } v && Labels.Version(v) is { Length: > 0 } label ? label : $"Version {number}");

    public override string ToString() => Label;
}
