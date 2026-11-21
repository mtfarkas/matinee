# Player episode menu: collapsible seasons, rich rows — design

Small change.

## Why

The Episodes flyout in the player's top bar is a plain text list ("E5 · Name" under season captions). It should be
visually richer and more useful while watching: easy to see where you are, what each episode is, and what you've
already watched.

## Goals / non-goals

- Goals:
  - Each season is a collapsible section labelled with its title (Season 1, Season 2, Specials, Other). Only the
    current episode's season starts expanded.
  - Each episode row: small 16:9 thumbnail, episode code, name, and the overview cut to 2 lines with an ellipsis.
  - The current episode carries a "Now playing" badge.
  - When the menu opens, it is scrolled so the current episode is in view.
  - Watched check and a thin progress bar on the thumbnail, as on cards. They stay correct across episode changes
    within one sitting.
- Non-goals: context menus on rows (mark watched / favorite); remembering which seasons were expanded between opens or
  episodes; season posters; any change to the season or details pages.
- Anti-goals: the menu showing stale watched/progress state after a binge; extra server requests on every menu open;
  a slow or failed refresh emptying the menu or breaking autoplay.

## Approaches (picked: A)

How the watched/progress marks stay right. The session fetches the series' episode list once, at the first start.

- **A (picked): refetch on each episode start.** `PlaybackSession.StartAsync` fetches the episode list on every start
  of an episode, not just the first. Both callers of `StartAsync` on an episode switch (`PlayEpisodeAsync`, and
  autoplay through it) already await the reporter's Stopped report first, so the server has the previous episode's
  final position. One small request per episode change; no app-side watched rules.
- B: fetch once, then patch entries locally (last position on leave, `UserDataHub` changes). No extra requests, but
  re-implements the server's "counts as watched" threshold in the app.
- C: refetch on every menu open. Always fresh, but the menu either reshuffles after opening or waits on the network,
  and that fights scroll-to-current.

## Decided

- **Refresh (Core, `PlaybackSession`):** every episode start refetches. Until the new list arrives, `Episodes` keeps
  the previous list (the menu, the next button and `NextEpisode` don't blink empty). A failed refetch keeps the
  previous list. A refetch that finishes after a newer start has begun is dropped. The episodes task that
  `OnEndedAsync` awaits for autoplay is the current start's fetch.
- **Rows:** thumbnail about 120×68 (the item's `Landscape`, else `Backdrop`, else the placeholder icon, as on cards),
  loaded with `RemoteImage` at a small decode width. To the right: a caption line with the code ("S2 E5", via
  `Labels.EpisodeCode`; for episodes without both numbers, the line is dropped), the name on one line with an
  ellipsis, then the overview with at most 2 lines and an ellipsis (hidden when empty). Clicking a row plays that
  episode, as today.
- **Current episode:** the "Now playing" badge, in the existing `nowViewing` badge style, on the thumbnail. The row
  gets an accent tint as well.
- **Watched/progress:** the watched check in the thumbnail's top-right corner and the thin progress bar along its
  bottom, the same visuals and rules (`Labels.Progress`, `Played`) as cards.
- **Seasons:** grouping and order as today (numbered seasons ascending, Specials = season 0, "Other" for no season,
  last). Each group is collapsible, with its title as the header. It is expanded on open only if it holds the current
  episode. Expansion state lives on the group and resets when the menu is rebuilt (episode change or list refresh).
- **Scroll:** on the flyout's open, the current episode's row is brought into view (near the top, not flush against
  the edge).
- **Flyout:** about 460 wide (from 340), same max height (480), same placement.

## Left to the builder

- Control choice for the collapsible sections (`Expander` restyled for the dark overlay, or a toggle header). It must
  look at home on the video overlay, not like a default Fluent expander.
- Exact spacing, the thumbnail size within ±10%, the row hover style, and the header chevron.
- How the template reaches the current row to scroll it (a container lookup after layout, or a named element).
- Tests: Core tests for the refetch (refetch on each start, previous list kept on failure, stale result dropped,
  autoplay uses the fresh list); view-model tests for menu building (expanded flag, code line, current flag).
