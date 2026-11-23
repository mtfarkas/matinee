# QA pass 2026-11-23 (issue #48): deferred

**Status:** nothing open.

All four reported items are fixed on `claude/qa-issues-manual-pass-1a6071` (PR #49): the toolbar icons, the settings
row alignment, the captions, and track names in the player's track menu. Headless tests cover each one.

## Done

### Manual check: track menu in the real player
- **Where:** `src/Matinee.App/Features/Player/PlayerOverlayView.axaml`, the `TracksButton` flyout.
- **What was found:** the owner's check showed the wider menu (2 × 260 px) went past Fluent's 456 px flyout cap. The
  menu opened with a sideways scroll and half of the audio column out of view.
- **Fixed:** in PR #49's second commit. A `FlyoutPresenter.tracks` style raises the cap to 600 and turns off sideways
  scroll. `TrackMenuShowsLongTrackNamesInFull` now checks that nothing scrolls sideways.

### Filter icon looked wrong
- **Where:** `src/Matinee.App/Theme/Icons.axaml` (`IconFilter`), `src/Matinee.App/Features/Library/LibraryView.axaml`.
- **What was found:** once the icon drew at all, it was too big, its lines were too far apart, and it sat 2.75 px above
  the label's centre. A toolbar Path stretches its geometry to an 18×18 box and pins it top-left, and the lines are
  wider than they are tall.
- **Fixed:** in PR #49's second commit. Tighter lines, drawn in their own 14×9 box and centred on the label.
  Covered by `FilterIconSitsCentredOnItsLabel`.

### Follow-up: track dropdowns on the details page
- **Where:** `src/Matinee.App/Features/Details/DetailsView.axaml:97` and `:101`.
- **Closed, no change:** the owner checked them. The open dropdown sizes to the longest name, and the closed one reads
  fine.
