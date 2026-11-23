# Library browsing (issue #35) — deferred

**Open:** 1 follow-up (#34 genre links), 11 manual checks against a real server, 8 minors. Spec:
`docs/superpowers/specs/2026-11-23-library-browsing-design.md`. Items 7–11 and minors 5–8 come from the second PR
(play queue and bulk watched).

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
7. **Play all on a show.** Starts at S1E1 (resuming it if half-watched), and autoplay goes on in aired order across
   seasons, with placed specials where they aired. Shift+N, the player's next button, the media flyout's "next" and
   a headset's next button all go to the next queued episode.
8. **Shuffle.** On a season and on a show: episodes come in a random order and autoplay keeps following it. Open the
   player's episode menu and pick an episode: the shuffle continues from that episode's place in it. Pick one from
   a season you didn't shuffle (on a season shuffle): the shuffle is dropped and aired order resumes.
9. **Collection Play all / Shuffle.** On a collection with movies and a show: movies play one after another, the
   show's episodes play in order in its place, and the collection's sort and Unwatched/Favorites/genre filters
   decide what's in the list. Check the wait before the first item starts on a big collection.
10. **Mark watched up to here.** Right-click S2E3 on its season page, choose it: S1 and S2E1–E3 turn watched on the
    server (check in the web app), Continue moves to S2E4, and going back to the show page shows season 1 watched.
11. **Reports.** After a queued switch, the server's "Now playing" (Dashboard) shows the new item and the old one
    is marked as stopped where you left it.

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
5. **Up-next title in a mixed queue.** `PlayerViewModel` builds `UpNextTitle` with `Labels.CodeAndName`, so an
   episode of another show in a collection queue shows "S1 E1 · Title" without the show's name, and the next button's
   tooltip still says "next episode" when the next item is a movie (`src/Matinee.App/Features/Player/`). Fix: include
   the series name when it differs from the current item's, and say "Next" for movies.
6. **No "previous" in a queue.** The media previous key still restarts the current video (as before). A real
   previous would need `PlayQueue.Before` and a back-navigation command in `PlaybackSession`.
7. **Collection queue is built before playing.** `LibraryViewModel.QueueItemsAsync` pages the whole list (100 at a
   time) and fetches every show's episodes before the first item starts, with no progress shown. Fine for normal
   collections; a 50-show collection on a Pi could take several seconds. Fix idea: start the first item as soon as
   it's known and fill the queue in the background.
8. **Mark watched up to here is one request per episode.** Jellyfin has no batch "played" call, so marking S5E10 on
   a long show sends dozens of requests one after another (`UserDataHub.SetPlayedAsync(IReadOnlyList<MediaItem>, …)`).
   The UI updates at once; a failure part-way puts back only what wasn't done. The series page underneath now
   reloads when you come back after any watched change (`SeriesViewModel.OnRevealed`), which also refreshes the
   episode list it shares with season pages. There's no "Mark unwatched from here"; add it if asked.
