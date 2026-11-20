namespace Matinee.Core;

public enum LibrarySort { Name, DateAdded, ReleaseDate, Rating, Runtime }

/// <summary>How a library or collection grid is sorted and filtered. The server does both, so paging stays as it is.</summary>
public sealed record LibraryQuery(LibrarySort Sort, bool Descending, bool UnwatchedOnly, bool FavoritesOnly)
{
    public static LibraryQuery Default { get; } = new(LibrarySort.Name, false, false, false);

    /// <summary>A–Z for names; newest, highest or longest first for the rest.</summary>
    public static bool DefaultDescending(LibrarySort sort) => sort != LibrarySort.Name;
}
