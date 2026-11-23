# Richer details pages (issue #34) — design

**Status:** approved by the requesting session's brief (issue #34 scope); calls marked *(my call)*.

## Why

A movie's or episode's page shows the overview, year, genres (not even on screen) and official rating. Jellyfin has
the cast, ratings, trailers and similar titles, and a modest server can give most of them in the call the page already
makes.

## Goals

- **Cast & crew:** a row of people with photos (resized, cached like every image). Clicking one opens a grid of their
  titles in the library.
- **More info:** community rating, critic rating, an "Ends at" time, the tagline, studios (and genres, which the model
  already had).
- **Trailers:** a Trailer button. A local trailer plays in the existing player; with none, a remote (YouTube) trailer
  opens in the default browser.
- **More like this:** a poster row of similar titles (movies).

## Non-goals

- Clickable genres: they need #35's genre filter. Follow-up once both PRs land.
- Cast, similar and trailers on the series page (that page is #35's area this round) *(my call)*.
- Picking among several trailers: the first local one plays, otherwise the first remote one opens *(my call)*.

## Requests (the server is a Pi)

- People, studios, taglines, ratings, remote trailers and the local trailer count come in the **details call** (more
  `fields`). The playback-sources call keeps its shorter field list.
- **Similar** is one extra request, made after the page is on screen, for movies only, with `limit=12`. A failure hides
  the row.
- **Local trailers** are fetched only when Trailer is clicked, and only when the details said there is one.
- **People's photos** are `Primary` images of the person item, resized like every other image. The row is virtualized,
  so only the photos on screen are requested.
- **A person's titles** are a normal paged grid: `Items?personIds=…&recursive=true&includeItemTypes=Movie,Series`, with
  the library toolbar's sort and filters.

## Design

- `Matinee.Core`: `Person(Id, Name, PersonKind, Role, Photo)`. `MediaItemDetails` gains init-only `Tagline`,
  `CommunityRating`, `CriticRating`, `Studios`, `People`, `LocalTrailerCount`, `RemoteTrailers`. `IMediaServer` gains
  `GetPersonItemsAsync`, `GetSimilarAsync`, `GetLocalTrailersAsync`.
- `Matinee.Jellyfin` mapper: cast (actors, guest stars) first in the server's order with their character as the role,
  then directors and writers, one card per person with their jobs joined ("Director, Writer"). Producers and other crew
  are left out *(my call: those lists are long and rarely what anyone clicks)*. People without an id or name are
  dropped. Remote trailers keep only absolute `http`/`https` URLs, since the URL comes from server metadata and is
  handed to the shell.
- `Matinee.App`:
  - `PersonCardViewModel` and a `PersonCard` (2:3 photo, name, role) in a `CardRow`.
  - `ShellViewModel.OpenPerson` pushes the existing `LibraryViewModel` over `GetPersonItemsAsync` (one shared saved
    sort for all person pages).
  - `DetailsViewModel`: `People`, `Tagline`, `InfoLine` ("★ 7.4 · Critics 96% · Ends at 21:43"), `Facts` (Genres,
    Studio), `HasTrailer` / `PlayTrailerCommand`, `Similar` (poster cards that follow watched/favorite changes).
  - "Ends at" is now + time left (runtime, or runtime − resume position), from `ShellContext.Time`, refreshed every
    30 s while the page is open.
  - `ShellContext.OpenUrl` opens a link in the default browser (`Process.Start` with shell execute in the app; tests
    record it).

## Left to the builder

Card sizes, the star glyph, where the facts sit (under the overview).
