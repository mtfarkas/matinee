# Sibling rows: seasons and episodes carousels — design

## Intent

Moving around a show today means going back to the show page (or a season page) and picking again. The owner wants a
horizontal row of **siblings** on the pages for a season and for an episode, so the next season or the next episode is
one click away:

- **Season page:** a row of all the show's seasons.
- **Episode details page:** a row of all the episodes in that episode's season.

The item the page is about is **in view when the page opens, at the left edge of the row**, even with many items before
it. The order of the row is never changed to achieve this; only the starting scroll position is set. The item is marked
with a **"Now viewing" badge**.

In the same pass, every horizontal card row in the app (the new rows and the Home rows) moves onto one shared row
control, so they all look and behave the same: same thin scroll bar, touch panning, and new **scroll arrows**.

## Goals

- Season page shows a "Seasons" row; episode page shows a row titled with the season's name ("Season 2").
- The current item is the first card visible when the page opens, unless it is too close to the end of the row to be
  first. Then the row is scrolled to its end, and the item is visible but not first.
- The current card carries a "Now viewing" badge.
- Episode cards in the row show: 16:9 thumbnail, `S2 E5 · Title` (the existing `Labels.CodeAndName` format), and the
  episode's description in smaller muted text, at most 3 lines, ending in "…" when cut.
- Season cards: the existing poster card (poster, season name, watched/favorite badges, progress), plus the episode
  count as the subtitle line ("10 episodes", "1 episode").
- Every horizontal row (new rows plus Home's Next Up, Continue Watching and Recently Added rows) uses one shared control,
  with:
  - the app's thin scroll bar (already global, see Constraints) and the existing `ItemsControl.row` spacing so the bar
    never covers titles;
  - touch panning that works on a touch screen, including a vertical swipe that starts on a row scrolling the page;
  - scroll arrows (below).
- Long seasons (hundreds of episodes) stay fast: only the cards on screen are created.

## Non-goals

- No change to the season page's existing episode grid, or to the show page's season grid.
- No change to the order of any list.
- No new server requests per card. The episode description rides on the existing episodes request.
- Library grid rows (`GridRowView`) are a different kind of row (paged grid slots) and are not converted.

## Anti-goals

- Reordering the list so the current item comes first, or rotating it. The order must stay the show's order.
- Arrows that cover the cards permanently, or a wide scroll bar that covers titles.
- A row that breaks the page: if the siblings can't be loaded, the page still works, with no row.

## Constraints (how things work today)

- Avalonia 12.1.6, Fluent theme, compiled bindings, MVVM with CommunityToolkit.
- Every `ScrollViewer` already gets the thin 4-DIP scroll bar via the global style in `Theme/Controls.axaml`
  (`ScrollViewer /template/ ScrollBar` → `ThinScrollBar` in `Theme/ScrollBars.axaml`). The new control gets it for free.
- Home rows today: `ScrollViewer.cardRow` (horizontal) wrapping `ItemsControl.row` with a horizontal `StackPanel`
  (spacing 16), in `Features/Home/HomeView.axaml`. Not virtualized.
- Cards: `PosterCard` (150 wide), `LandscapeCard` (320 wide), both bound to `MediaCardViewModel`. Badges live in
  `CardBadges` (top-right corner: favorite, watched).
- `MediaItem` (`Matinee.Core/Models/MediaItem.cs`) has no overview. List requests don't ask for it:
  `JellyfinServer.GetEpisodesAsync` uses `fields=UserData`. `ItemDto` already has `Overview`.
- `SeasonViewModel` receives a function that returns **all** of the show's episodes (shared, cached, from
  `SeriesViewModel.GetEpisodesAsync` when opened from the show page; a fresh server call when opened via
  `ShellViewModel.Open`). It filters by `SeasonNumber`.
- `DetailsViewModel` loads one item's details; it does not know the other episodes.
- After playback, `ShellViewModel.Refresh` re-runs the current page's load.

## Approaches considered

1. **Fixed-width cards in a virtualized row (chosen).** Every card in a row has the same width, so the current item's
   offset is `index × (card width + spacing)`. The row sets that horizontal offset once the items are in. The
   ScrollViewer clamps it at the end by itself. A horizontal `VirtualizingStackPanel` creates only the visible cards,
   so long seasons stay fast. The owner chose this, noting fixed widths are better UX anyway.
2. *Plain row like Home's, scrolled after layout.* Read the focused card's position after layout and scroll there.
   Least new code, but every card and thumbnail is created up front: slow on long anime seasons.
3. *Avalonia `BringIntoView`.* Scrolls only far enough to make the item visible, so it lands at the right edge. Fails
   the requirement. Dropped.

## Design

### Data

- Add `string? Overview = null` to `MediaItem` (as the last optional parameter, so existing constructions still
  compile). Map it in `ItemMapper` from `ItemDto.Overview`.
- `GetEpisodesAsync` requests `fields=UserData,Overview`. No other list request changes.
- Test fixture `episodes.json` gets an overview on at least one episode; a Jellyfin test checks the mapping.

### Shared row control: `CardRow`

A reusable control (e.g. `Features/Cards/CardRow.axaml`) that replaces the `ScrollViewer` + `ItemsControl` pair:

- Inputs: `ItemsSource`, `ItemTemplate`, `ItemWidth` (the card's fixed width), `FocusIndex` (int?, null = start at
  the beginning). Spacing 16, as today.
- Layout: horizontal `ScrollViewer` (vertical disabled) → `ItemsControl.row` with a horizontal
  `VirtualizingStackPanel`.
- **Initial scroll:** when the items arrive (or are replaced by a reload) and the row has been laid out, set the
  horizontal offset to `FocusIndex × (ItemWidth + spacing)`. Done once per load. It doesn't fight a user who has
  already scrolled during the same load. It re-applies after a reload (e.g. returning from playback), which brings
  the current item back to the left edge.
- **Arrows:** a round chevron button over each end of the row, vertically centered on the card images.
  - Shown only while the pointer is over the row (fade in/out). Touch users swipe instead.
  - The left arrow is hidden at offset 0, the right one at the end of the extent. Both are hidden when everything fits.
  - A click pages by whole cards and **always lands with a card's start at the left edge**, even when the current
    offset is between card edges (e.g. after a touch pan or scroll-bar drag). It **never skips a card**: no card that
    was hidden or only partly visible is scrolled past without being shown in full. (Owner's requirement.)
    - Right: the first card that is not fully visible on the right becomes the first card at the left edge. If that
      would not move the row (a card wider than the viewport), go to the next card's start instead.
    - Left: the last card that is hidden or cut on the left becomes the last fully visible card. The offset is the
      smallest card start that keeps it fully in view (and at least 0).
    - The end of the extent clamps as usual; at the clamp the last card is fully visible.
- **Touch:** rely on Avalonia's built-in ScrollViewer touch panning and scroll chaining. Builder must verify in code
  (and say so in the plan) that a press on a card (the cards are `Button`s) still lets a horizontal pan start, and that
  a vertical swipe on a row scrolls the page. If either needs a setting (e.g. `IsScrollChainingEnabled`, gesture
  recognizer settings on the content presenter), set it in `CardRow`. Real-touch verification is a manual check for the
  owner.
- The pure logic (initial offset for an index, the arrow step, whether each arrow shows for an offset/extent/viewport)
  lives in a small plain class so it can be unit-tested without UI.

### "Now viewing" badge

- `MediaCardViewModel` gets `IsCurrent` (bool, set at construction for the current item).
- `CardBadges` gets a text badge "Now viewing", in the accent style, **top-left** of the image (the top-right corner
  stays favorite/watched). Shown when `IsCurrent`.

### Episode row card

- A new card, `EpisodeRowCard` (320 wide, the landscape width): same 16:9 thumbnail, badges, progress bar, hover play
  button and context menu as `LandscapeCard`; below it the title `S2 E5 · Title` (one line, ellipsis) and the overview
  (smaller muted text, `MaxLines=3`, `TextTrimming=CharacterEllipsis`, wrap). No overview → no description line.
- All cards in a row are the same width. Heights may differ (overview length); the row's height is the tallest card.

### Season page (`SeasonViewModel` / `SeasonView`)

- New `Seasons` collection of poster cards, filled from the show's seasons, with the current season marked and its index
  exposed as the row's `FocusIndex`.
- Where the seasons come from: when opened from the show page, the show's already loaded seasons (passed in by
  `SeriesViewModel`, like the episodes function is today); otherwise `Server.GetSeasonsAsync(seriesId)`.
- Episode count per season: counted from the show's episodes the page already loads, matched the same way the page
  matches its own episodes (`SeasonNumber`). Subtitle "1 episode" / "N episodes". A season with 0 shows "0 episodes".
- Row placement: under the title and buttons, above the episode grid, titled "Seasons".
- Clicking another season opens its page (pushed on the stack, like any other card). The season page handles its own
  season cards' clicks (as `SeriesViewModel` does) so the new page reuses the same cached episodes and seasons instead
  of fetching them again. The current season is found by `Id`.

### Episode details page (`DetailsViewModel` / `DetailsView`)

- For episodes with a `SeriesId` only: after the details load, fetch the show's episodes
  (`Server.GetEpisodesAsync(seriesId)`) and keep those in the same season (by `SeasonId` when both have one, else by
  `SeasonNumber`), ordered like `SeasonViewModel` orders them (number, unnumbered last).
- Cards are `EpisodeRowCard`s; the current episode marked and its index the row's `FocusIndex`.
- Row placement: under the overview, titled with the season label the page already shows (`SeasonLabel`).
- Clicking another episode opens its details page (pushed). Its play overlay plays it.

### Home page

- Next Up, Continue Watching and each Recently Added row switch to `CardRow` with no focus. They look the same as now,
  plus arrows and virtualization.

### Hiding and failure

- A row with fewer than 2 items is hidden (a row showing only the current item has no use).
- If the sibling fetch fails or is cancelled, the row stays hidden and the rest of the page is unaffected (no page error,
  no notice).

## Calls made by Claude (owner, please check)

- Badge placement: top-left of the image, since the top-right already holds favorite/watched.
- Rows with fewer than 2 items are hidden.
- A failed sibling fetch hides the row silently instead of erroring the page.
- Clicking a sibling pushes a new page (Back returns to the previous season/episode), like every other card.
- The initial scroll re-applies after a reload (e.g. after playback).
- Arrows show on hover only, with one viewport of whole cards per click.
- The episode details page makes one extra request (the show's episodes) after its details load.

## Left to the builder

- Exact control/file names, how `FocusIndex` reaches the row (property on the view model, binding), and the hook used
  to apply the initial offset after layout.
- Arrow visuals (size, icon, fade timing) within the existing theme; whether the arrow scroll animates.
- Whether arrows take keyboard focus.
- Test split: unit tests for the offset/arrow logic, sibling filtering and ordering, episode counts, `IsCurrent`, and
  the Overview mapping; view models tested as the existing App tests do.
- Fix the stale comment in `Theme/Controls.axaml` above `ItemsControl.row` ("it widens on hover": the bar no longer
  widens).

## Manual checks for the owner (after implementation)

- On a touch screen: swiping a row pans it; a vertical swipe starting on a row scrolls the page; tapping a card opens it.
- A long season (e.g. 100+ episodes): opening an episode near the middle puts it first; near the end it is visible.
