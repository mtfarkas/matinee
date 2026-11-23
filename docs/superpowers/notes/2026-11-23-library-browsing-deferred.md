# Library browsing (issue #35) — deferred

**Open:** 1 follow-up (#34 genre links), 6 manual checks against a real server, 4 minors. Spec:
`docs/superpowers/specs/2026-11-23-library-browsing-design.md`.

## Follow-ups

1. **Clickable genres on the details, series and season pages (#34).** Out of scope here because #34 is reworking
   those pages in parallel. The grid is ready: `ShellViewModel.OpenGenre(string genre)`
   (`src/Matinee.App/Features/Shell/ShellViewModel.cs`) opens every movie and show with that genre, across libraries,
   with the genre grid's remembered sort. Wire each genre chip/link to it (from the details page, through the
   `ShellViewModel` it already holds). Today the series page shows genres only inside `Meta` as joined text
   (`SeriesViewModel.Meta`), so #34's genre list is the natural place.

## Manual checks (owner, against a real Jellyfin)

1. **Filter choices.** Open a movie library, then a show library, then a collection: the Filter flyout lists that
   place's genres, years (by decade) and ratings, not the whole server's. (`Items/Filters` with `parentId`.)
2. **Several genres = any of them.** Tick two genres: the grid holds items with either, and the count drops back when
   one is unticked. Same for ratings.
3. **Year/decade on shows.** Pick a decade in a show library: shows whose *first* year is in it appear (Jellyfin
   filters series by production year, not by every year they aired). Decide whether that's what you want.
4. **A–Z.** In a name-sorted library, click "M": the top row starts with the first M title. Check a title with a
   leading article ("The Matrix" should be under M, as Jellyfin's sort name drops it), a lowercase title, an accented
   one ("Élite"), and "#" with titles starting with digits. Then reverse the order (Z→A) and click "M" again.
5. **A–Z with filters.** With Unwatched on and a genre ticked, the jump still lands on the right row.
6. **Remembered.** Restart the app: each library's filters are still set, the Filter button shows the count, and
   "Clear filters" empties them in one reload.

## Minors

1. **`Items/Filters` is Jellyfin's legacy endpoint.** `JellyfinServer.GetFilterOptionsAsync`
   (`src/Matinee.Jellyfin/JellyfinServer.cs`). It's still served by 10.10/10.11, but if a later server drops it the
   flyout shows no choices (the grid keeps working, and remembered filters still apply). Fix: fall back to
   `Items/Filters2` (genres as `{Name, Id}`) on a 404.
2. **Letters with nothing under them still jump.** Clicking "Q" in a library with no Q titles goes to the first R
   title. Harmless; greying them out would cost one extra request per letter or a full name scan.
3. **Ratings are the server's raw strings.** A library with both "PG-13" and "US-PG-13" lists both. Fix idea: group
   by the part after a country prefix, sending every matching raw value.
4. **Genre grids share year and rating filters.** All genre grids remember one sort and one year/rating choice (state
   key `"genre"`); the genre itself is always the one clicked. If per-genre memory is wanted, key by
   `"genre:" + name`.
