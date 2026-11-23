# Library browsing (issue #35) — design

**Status:** approved by the requesting session's brief (issue #35 scope); calls marked *(my call)*.

## Why

Large libraries are tedious to browse: the grid can only be sorted and narrowed to unwatched or favorites, there's no
quick way to the middle of a long A–Z list, and nothing acts on a whole show at once (play it all, shuffle it, mark the
first half watched). The server is assumed modest (a Raspberry Pi), so everything that narrows a list stays on the
server and the grid keeps paging.

## Goals

- **Filters** on library and collection grids: genre (several at once, matching *any* of them, as Jellyfin does),
  year or decade, and official rating (several at once). Server-side, so paging keeps working. Remembered per grid
  in `ui-state.json` next to the sort. The choices offered come from the server for that library or collection.
- **A–Z jump bar** on name-sorted grids: `#`, `A`…`Z` down the right edge; a click scrolls the grid to the first item
  at or after that letter, keeping every filter.
- **Play all / Shuffle** for a series, a season or a collection: a play queue the existing up-next screen, autoplay
  countdown, next-episode button, Shift+N and Windows' media "next" move through.
- **Bulk watched:** a whole season or show watched/unwatched (already there: the page's watched button; Jellyfin marks
  every episode), plus **"Mark watched up to here"** on an episode card. `UserDataHub` announces every change so cards
  and buttons stay in step.
- A one-call way to open a grid filtered by one genre (`ShellViewModel.OpenGenre`), for #34's clickable genres.

## Non-goals

- Clickable genres on the details page (#34, built in parallel). The wiring is a follow-up in the deferred note.
- Tags, studios, people, resolution/HDR filters; a "Play all" on whole libraries; a queue editor or "play next".
- Previous-in-queue (the media "previous" key keeps restarting the video, as today).

## Split

Too much for one review, so two PRs *(my call)*, the second stacked on the first:

1. **Filters, A–Z, genre grid** — "Part of #35".
2. **Play queue and bulk watched** — "Closes #35".

## Approaches considered

**Filters**

1. **Extend `LibraryQuery` and `LibraryQueryParams`** *(chosen)*. `genres=a|b`, `years=1990,…,1999`,
   `officialRatings=PG|R` on the same `Items` call. Values from `GET Items/Filters?userId&parentId&includeItemTypes`
   (genres, official ratings, years for that parent). One extra small call when a grid opens; nothing changes for paging.
2. **`Items/Filters2` + genre ids.** Gives ids, but ids differ per server and would be what's remembered, so a renamed
   or merged genre silently stops matching. Names are what the user sees; keep names.
3. **Client-side filtering of loaded pages.** Breaks paging and counts. Rejected.

**A–Z**

1. **Count, then scroll** *(chosen)*. The jump asks the server how many items sort before the letter (same query plus
   `nameLessThan=<letter>`, one item requested, read `TotalRecordCount`) and scrolls to that index. The grid stays the
   whole list, so scrolling on past the letter works, and there's no new state to remember.
2. **`nameStartsWith` filter.** Turns the grid into one letter's items; scrolling on doesn't reach "B". Worse for
   browsing, and it's another filter to explain.

**Play queue**

1. **`PlayQueue` on `PlayRequest`; `PlaybackSession` asks the queue for "next"** *(chosen)*. Every next path (end
   screen, countdown, next button, Shift+N, media next) already goes through `PlaybackSession.NextEpisode` or the end
   handler, so one change covers them. The in-player episode menu stays the show's episodes; picking one that's in the
   queue continues the queue from there, picking one that isn't drops the queue and plays on in aired order.
2. **A separate queue player.** Duplicates the session's reporting, countdown and switching. Rejected.

**Mark watched up to here**

1. **Hub announces a batch, server calls run one by one** *(chosen)*. `UserDataHub.SetPlayedAsync(IReadOnlyList<…>)`
   announces every item at once, then calls the server sequentially (kind to a Pi); on a failure the items not yet
   done are put back and the error rethrown. Jellyfin has no batch "played" endpoint.

## Design

### Filters (PR 1)

- `LibraryQuery` gains `Genres` and `OfficialRatings` (`IReadOnlyList<string>`, empty = any) and `Years`
  (`YearRange?`, `From..To` inclusive: a single year or a decade). Value equality over the lists *(my call)*.
  `NameLessThan` (`string?`) is only for the A–Z count and is never saved.
- `LibraryFilterOptions(Genres, OfficialRatings, Years)` from new `IMediaServer.GetFilterOptionsAsync(parentId,
  includeItemTypes kind, ct)`. Genres and ratings sorted as the server sends (alphabetical); years descending.
- `UiState`: `LibraryQueryFile` gains nullable `Genres`, `OfficialRatings`, `YearFrom`, `YearTo`; older files read as
  "no filter".
- Toolbar: a **Filter** button (badge with the number of active filters) opening a flyout with three sections —
  Genre (checkboxes), Year (a list: "Any", each decade "2010s" then its years), Rating (checkboxes) — and "Clear
  filters". Each change reloads the grid from the top, as the existing toggles do *(my call: no Apply button)*.
  The options load when the grid opens; if that call fails the button still works for clearing, and opening the
  flyout retries.
- A remembered value the server no longer has (genre renamed) still filters and shows checked at the top of its list
  so it can be cleared *(my call)*.
- Empty message: "Nothing matches these filters." when any filter is on.
- `ShellViewModel.OpenGenre(string genre)`: a grid titled with the genre across every library (movies and shows),
  sorted as that grid was last, with only that genre selected. New `IMediaServer.GetItemsAsync(query, …)` with no
  parent. Its state key is `"genre"` (sort and other filters shared by genre grids; the genre set on open wins).

### A–Z (PR 1)

- `LibraryViewModel.Letters` (`#`, `A`–`Z`), shown only when `Sort == Name`. `JumpToAsync(letter)`: `#` (digits and symbols,
  which sort before "a") → index 0 ascending, and "after `#`" is "a" for the descending sum; otherwise count items with `nameLessThan=<lowercase letter>` (Jellyfin's sort names are
  lowercase). Ascending: index = that count. Descending (Z→A): index = `Count - countBefore(letter + 1)` (the items
  sorting at or after the next letter come first), clamped to the list. Raises `ScrollToIndex(index)`; the view turns it into the row and scrolls
  that row to the top using a realized row's height.
- A failed count does nothing visible (logged); it's a convenience.

### Play queue (PR 2)

- `Matinee.Core.Playback.PlayQueue(IReadOnlyList<MediaItem> Items)` with `After(id)`, `Contains(id)`. Built by
  `PlayQueues`: `Series(episodes, shuffle, rng)` (aired order, unplaced specials left out, as autoplay does),
  `Season(episodes, seasonNumber, shuffle, rng)` (`AiredOrder.Season`), `Shuffle` (Fisher–Yates).
- `PlayRequest` gains `PlayQueue? Queue`. `PlaybackSession` keeps the queue from the first request; `NextEpisode` and
  the end handler use `queue.After(current)` when the current item is in the queue, otherwise `NextEpisodeResolver`.
  `PlayEpisodeAsync` with an item not in the queue drops the queue.
- Queued items play from their resume point like any card play *(my call)*; versions follow "like the previous one".
- Buttons: **Play all** and **Shuffle** on the series page and season page; on a collection page they play the grid's
  current list (its sort and filters apply) with each show expanded into its episodes in aired order. The collection
  queue pages through the grid's query (100 per page) before starting.
- Player: the next button, Shift+N and media next go to the next queued item; the up-next title shows a movie's name
  when the next item is a movie.

### Bulk watched (PR 2)

- `UserDataHub.SetPlayedAsync(IReadOnlyList<MediaItem> items, bool played)`.
- Episode cards on the season page get **"Mark watched up to here"**: every episode of the show in aired order up to
  and including this one (unplaced specials left out), only those not yet watched *(my call: across earlier seasons
  too — "I've seen up to S3E5" is the use)*. Season and series watched buttons stay as they are.
- The season page's Continue button follows the change.

## Left to the builder

Flyout layout details, icon choice, test structure.
