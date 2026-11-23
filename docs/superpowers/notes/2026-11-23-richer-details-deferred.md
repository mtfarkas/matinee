# Richer details pages (issue #34): deferred items

**Open:** 1 manual check (owner), 6 follow-ups. Nothing blocking.

What shipped: the details call also asks for people, studios, taglines, remote trailers and the local trailer count
(the playback-sources call doesn't). The movie/episode page shows the tagline, "★ 7.4 · Critics 96% · Ends at 21:43"
(refreshed every 30 s), genres and studios, a cast & crew row (click → that person's movies and shows as a library
grid), a Trailer button (local trailer in mpv, otherwise the web trailer in the browser), and for movies a "More like
this" row fetched after the page is up. Spec: `docs/superpowers/specs/2026-11-23-richer-details-design.md`.

## Manual check

1. **Open: check against the real server (the Pi).** Tests run against a fake server and recorded JSON only.
   - A movie with metadata: the tagline, the ratings line and "Ends at" show; the time moves on after a minute or two
     on the page; with a resume point "Ends at" counts from it.
   - Cast & crew: actors first with their characters, then directors/writers ("Director, Writer" on one card for the
     same person). Photos load and look sharp; scrolling the row only fetches photos as they come on screen
     (Dashboard → Logs, or the image cache folder filling gradually).
   - Click a person: a grid titled with their name lists their movies and shows; sort and the filters work.
   - "More like this" appears for a movie (and not for an episode); clicking a poster opens that movie.
   - Trailer: on a movie with a local trailer (`Movie (2018)-trailer.mkv` next to the file, or a `trailers` folder)
     it plays in mpv from the start, and closing it returns to the page. On a movie with only a TMDB/YouTube trailer
     the browser opens on it. With neither, no button.
   - Check that Jellyfin returns `People`, `Studios`, `Taglines`, `RemoteTrailers` and `LocalTrailerCount` for
     `Items/{id}` with the `fields` the client sends (10.10+ should send them regardless).

## Follow-ups

1. **Open: clickable genres.** Needs #35's genre filter in the library grid. Once both PRs are in, turn the "Genres"
   fact (`src/Matinee.App/Features/Details/DetailsViewModel.cs`, `FillExtras`) into links that open the item's library
   filtered by that genre. The user would notice genres look like plain text.
2. **Open: no cast, trailer or similar row on the series page.** `SeriesViewModel`/`SeriesView` were left alone because
   #35 changes them this round. The user would notice a show's page has none of this while its episodes do. Fix idea:
   the series details call already goes through `GetItemDetailsAsync`, so the data is there; move the people row,
   facts and Similar into a shared piece both pages use.
3. **Open: guest stars' shows don't appear on their person page.** The grid asks for `Movie,Series` items with the
   person; a guest star is attached to episodes only (`src/Matinee.Jellyfin/JellyfinServer.cs:75`), so their show
   isn't listed. Fix idea: also ask for `Episode` and group episodes under their series, or fetch episode matches and
   map them to series ids.
4. **Open: only the first trailer.** With several local trailers the first plays; with several web ones the first
   opens (`DetailsViewModel.PlayTrailerAsync`). Fix idea: a small menu on the Trailer button when there's more than one.
5. **Open: person pages share one saved sort.** `ShellViewModel.PersonGridKey` is one key for every person, so sorting
   one person's titles by release date sorts them all that way. Probably what people want; noted in case it isn't.
6. **Open: producers and other crew are left out.** `ItemMapper.ToPeople` keeps actors, guest stars, directors and
   writers only (the producer lists are long). The user might miss a composer or creator. Fix idea: keep them after
   the writers if anyone asks.
