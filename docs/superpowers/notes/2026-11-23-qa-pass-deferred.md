# QA pass 2026-11-23 (issue #48): deferred

**Status:** 2 open (1 manual check waiting on the owner, 1 follow-up to look at).

All four reported items are fixed on `claude/qa-issues-manual-pass-1a6071`: the toolbar icons, the settings row
alignment, the captions, and track names in the player's track menu. Headless tests cover each one.

## Open

### Manual check: track menu in the real player
- **Where:** `src/Matinee.App/Features/Player/PlayerOverlayView.axaml`, the `TracksButton` flyout.
- **What:** each column is now 260 px instead of 220, and long track names wrap instead of being cut off. A headless
  test checks that a long name fits its box, but nobody has looked at the flyout itself. It wasn't rendered because the
  player overlay needs a running mpv session.
- **What the user would notice if it's wrong:** rows that look too tall or crowded with wrapped names, or a flyout too
  wide for a small player window (it's now 520 px plus padding).
- **Fix idea if it looks off:** narrow the columns, or cap each name at two lines with `MaxLines="2"` and show the full
  name in a `ToolTip.Tip`.

### Follow-up: track dropdowns on the details page
- **Where:** `src/Matinee.App/Features/Details/DetailsView.axaml:97` and `:101` (the audio and subtitle `ComboBox`es).
- **What:** these are the same `TrackOption` labels. A closed ComboBox cuts off the selected name at its own width. Not
  reported or checked in this pass.
- **What the user would notice:** a long audio or subtitle name is cut off in the closed dropdown, with no way to read
  it short of opening the list.
- **Fix idea:** add a `ToolTip.Tip` bound to the selected option's `Label`, or let the item template wrap.
