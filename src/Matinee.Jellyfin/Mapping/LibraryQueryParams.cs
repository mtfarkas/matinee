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
        if (filters.Count > 0) result += "&filters=" + string.Join(',', filters);
        // Jellyfin reads genres and ratings as pipe-separated lists (names may hold commas), years as comma-separated.
        if (query.Genres.Count > 0) result += "&genres=" + Uri.EscapeDataString(string.Join('|', query.Genres));
        if (query.OfficialRatings.Count > 0) result += "&officialRatings=" + Uri.EscapeDataString(string.Join('|', query.OfficialRatings));
        if (query.Years is { } years) result += "&years=" + string.Join(',', years.Years);
        if (query.NameLessThan is { } before) result += "&nameLessThan=" + Uri.EscapeDataString(before);
        return result;
    }
}
