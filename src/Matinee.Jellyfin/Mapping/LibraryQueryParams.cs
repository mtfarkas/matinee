using Matinee.Core;

namespace Matinee.Jellyfin.Mapping;

/// <summary>The sort and filter part of an Items query.</summary>
internal static class LibraryQueryParams
{
    /// <param name="kind">The library's kind; null for a collection's members.</param>
    public static string Build(LibraryKind? kind, LibraryQuery query)
    {
        var sortBy = query.Sort switch
        {
            LibrarySort.DateAdded when kind == LibraryKind.Shows => "DateLastContentAdded,SortName", // new episodes move a show up
            LibrarySort.DateAdded => "DateCreated,SortName",
            LibrarySort.ReleaseDate => "PremiereDate,SortName",
            LibrarySort.Rating => "CommunityRating,SortName",
            LibrarySort.Runtime => "Runtime,SortName",
            _ => "SortName",
        };
        var result = $"&sortBy={sortBy}&sortOrder={(query.Descending ? "Descending" : "Ascending")}";
        var filters = new List<string>(2);
        if (query.UnwatchedOnly) filters.Add("IsUnplayed");
        if (query.FavoritesOnly) filters.Add("IsFavorite");
        return filters.Count == 0 ? result : result + "&filters=" + string.Join(',', filters);
    }
}
