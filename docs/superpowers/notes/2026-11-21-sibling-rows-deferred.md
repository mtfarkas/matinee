# Sibling rows — deferred findings and manual checks

**Status:** open — 6 manual checks waiting on the owner (M1–M6); 10 review minors left unfixed (D1–D10).
Plan: `docs/superpowers/plans/2026-11-21-sibling-rows.md`. Spec: `docs/superpowers/specs/2026-11-21-sibling-rows-design.md`.

## Manual checks for the owner

- **M1 — Touch panning.** On a touch screen, swiping a row pans it, a vertical swipe that starts on a row scrolls the
  page, and tapping a card opens it. The headless tests only show that the gesture recognizer and scroll chaining are
  on (`CardRowTests.TouchPanningIsEnabled`); real touch needs hardware.
- **M2 — Long season.** Open an episode in the middle of a 100+ episode season: it is the first card. Open one near the
  end: the row is scrolled to its end and the episode is visible.
- **M3 — Arrows.** Arrows fade in on hover, hide at each end (both hidden when everything fits), and each click lands
  on a card start without skipping a card.
- **M4 — Home parity.** Home rows look as before (same cards, spacing, margins), plus arrows.
- **M5 — Return from playback.** Scroll the episode page down to the row, play a card from it, then stop. The row
  stays in place (it no longer blinks out), and the current episode is first again.
- **M6 — Re-focus after a reload (behaviour to confirm).** A reload, for example after playback, scrolls the row back to
  the current item even if you had scrolled it sideways. This is intended per the spec ("re-applies after a reload");
  confirm you want it.

## Review minors left unfixed

- **D1 — A click can do nothing on very narrow windows.**
  - Where: `src/Matinee.App/Features/Cards/RowScroll.cs:31`. The wide-card fallback uses `Math.Floor(offset / step)`
    with no epsilon.
  - User notices: when the window is narrower than one card and the row offset sits a fraction of a pixel below a
    card start (e.g. 335.9), a forward arrow click does nothing visible. The next click works.
  - Fix idea: `Math.Floor((offset + Epsilon) / step) + 1`, plus a test such as `Forward(335.9, 200, …) == 672`.
- **D2 — `RowScrollTests` covers only integer offsets.**
  - Missing cases: fractional offsets and offsets within the epsilon, Back at the clamped end (5720 → 5040), and an
    all-fit Forward (→ 0).
  - User notices: nothing.
  - Fix idea: add these cases.
- **D3 — The hover reveal and arrow placement are not fully tested.**
  - Where: `tests/Matinee.App.Tests/CardRowTests.cs`. Tests check that the arrows can be clicked on hover, but not
    the Opacity fade (it has a transition), a real hit-test click, or `ImageHeight` placement.
  - User notices: nothing.
  - Fix idea: advance the clock in a headless test and assert Opacity 1; hit-test the arrow's centre.
- **D4 — Every row has a trailing gap.**
  - Where: `src/Matinee.App/Features/Cards/CardRow.axaml:9`. Every card container has a 16 DIP right margin.
  - User notices: there is a 16 DIP gap after the last card at the scroll end. Old Home rows had none.
  - Fix idea: none needed. Alternatively, remove the margin on the last container and subtract 16 from the extent
    used in `RowScroll`.
- **D5 — `EpisodeRowCard` duplicates part of `LandscapeCard`.**
  - Where: `src/Matinee.App/Features/Cards/EpisodeRowCard.axaml:~15-30`. About 15 lines of the image block are copied
    from `LandscapeCard.axaml`.
  - User notices: nothing, until one card changes and the other doesn't.
  - Fix idea: move the image block into a shared control (e.g. `LandscapeImage`).
- **D6 — Whitespace-only overviews show an empty line.**
  - Where: `src/Matinee.App/Features/Cards/EpisodeRowCard.axaml:39`.
  - User notices: an overview that is only whitespace shows as an empty caption line, a little extra space.
  - Fix idea: a converter for `IsNullOrWhiteSpace`.
- **D7 — Overview is stored twice, and is null on most lists.**
  - Where: `src/Matinee.Jellyfin/Mapping/ItemMapper.cs:50,57`. `MediaItem.Overview` is filled for all kinds but only
    requested on the episodes list, so other lists carry null. The details path holds it twice: on
    `MediaItemDetails.Overview` and on `Item.Overview`.
  - User notices: nothing.
  - Fix idea: none needed. Code must not assume `Overview` is set outside episode lists.
- **D8 — An older details load can overwrite a newer one.**
  - Where: `src/Matinee.App/Features/Details/DetailsViewModel.cs:~184-208`. `LoadAsync` doesn't check the generation
    after `GetItemDetailsAsync`.
  - User notices: nothing today. In theory, during a Retry or Refresh while an earlier load is still in flight, the
    older result could overwrite `Details`, `Item` or `Tracks` and reset `PendingSiblings`. That gap predates the
    branch for `Details`.
  - Fix idea: return early after the details await when `generation != _generation`.
- **D9 — A season hop can briefly show old watched state.**
  - Where: `src/Matinee.App/Features/Series/SeasonViewModel.cs` (`OnceFrom`). The first load of the next season page
    reuses the previous page's last snapshot.
  - User notices: watched marks, "Continue" and episode counts can reflect that snapshot until the next reload. This is
    the same staleness `SeriesViewModel`'s cached episodes already have.
  - Fix idea: refresh user data on navigate, or don't share the snapshot when it is older than N minutes.
- **D10 — The "Now viewing" badge isn't in `CardBadges`.**
  - Where: `src/Matinee.App/Features/Cards/PosterCard.axaml` and `EpisodeRowCard.axaml`. The badge sits in each card's
    image grid; the spec wording put it in `CardBadges`.
  - User notices: nothing.
  - Fix idea: none needed. Move it only if more cards need the badge.
