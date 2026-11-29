# QA pass 2026-11-23 (issue #48): deferred

**Status:** 2 open: why the first click-activation fails (the bug itself is fixed), and the owner's manual check of the
v0.12.0 regression fix (2026-11-29).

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

## Open

### Manual check: the first-video click fix of 2026-11-29 (regression since v0.12.0)
- **Where:** `src/Matinee.App/Platform/Windows/WndProcHookChain.cs`, and its callers `OverlayLink`, `SessionSignals`
  (`SessionWatcher.Attach`) and `ThumbBar`.
- **The bug:** the PR #49 bug was back in v0.12.0 to v0.12.2: buttons lit up on hover, no click completed on the first
  video after launch.
- **Why:** `e7063de` (install on close) hooks every window as it opens, the overlay included, through
  `Win32Properties.AddWndProcHookCallback`. Avalonia chains hooks as one multicast delegate: every hook runs, and the
  last one's return value is the answer. The session watcher's hook runs after OverlayLink's and returns 0, so
  OverlayLink's MA_NOACTIVATE became 0 and Windows activated the overlay on the click again. A trace in a dev build
  showed the PR #49 pattern exactly: `WM_MOUSEACTIVATE`, `WM_NCACTIVATE(FALSE)` to the main window, no
  `WM_LBUTTONDOWN`.
- **Fixed by:** `WndProcHookChain`: one Avalonia hook per window that runs Matinee's hooks in order, every one on every
  message, and keeps the first handling hook's answer. Every Matinee hook goes through it. Tests:
  `WndProcHookChainTests`. Checked in a dev build with Sol Levante: the first click on pause paused, space resumed, and
  the next click paused again. The trace showed the button-down arriving first, then activation from SetFocus.
- **Still to check (owner):** clicking the video while another app is in front brings Matinee forward and keys reach the
  player (Claude's computer use was granted Matinee only, so it couldn't put another app in front); the controls on a
  second video; the taskbar thumbnail buttons and the media flyout still work (`ThumbBar` now goes through the chain).
- **Side note:** the same multicast rule could also have overwritten OverlayLink's `WM_NCACTIVATE` answer on the main
  window (TRUE, so the frame stays drawn active) with ThumbBar's, depending on which was added last. The chain covers
  that as well.


### Why the overlay's click-activation failed on the first video after launch
- **Where:** `src/Matinee.App/Platform/Windows/OverlayLink.cs` (`OverlayWndProc`, `WM_MOUSEACTIVATE`),
  `src/Matinee.App/Platform/Windows/ActivationTracker.cs` (`OverlayMouseActivate`).
- **The bug (fixed in PR #49):** on the first video after launch, no overlay control worked. Buttons lit up on hover but
  no click completed. Backing out and playing again fixed it until the next launch.
- **What the traces showed:** the overlay left `WM_MOUSEACTIVATE` to the default handling, which answers MA_ACTIVATE.
  That answer stands even with `WS_EX_NOACTIVATE`, because Matinee is already in front. Windows tried to activate the
  overlay before each button-down. On the first video that activation failed partway: the main window got
  `WM_NCACTIVATE(FALSE)` but no `WM_ACTIVATE` followed. Windows then discarded the `WM_LBUTTONDOWN`, and only the
  `WM_LBUTTONUP` reached the overlay. On later videos the same activation succeeded. The overlay's window style was the
  same both times, and the messages carried no touch markers.
- **Fixed by:** answering `MA_NOACTIVATE`, so the button-down is always delivered and the overlay takes activation from
  Avalonia's `SetFocus` on the button-down, as `OverlayLink` already assumed. The owner checked it in a dev build: the
  controls work on the first video, keys still reach the player, and clicking back from another app brings Matinee
  forward. Test: `ActivationTrackerTests.AClickOnTheOverlayNeverAsksWindowsToActivateIt`.
- **Still unknown:** why the first activation fails. Since nothing relies on click-activation any more, the user sees
  nothing. It would matter only if something later relies on the overlay activating on a click, or if
  `SetFocus` starts failing the same way, which would leave keys with the main window. They still reach the player
  through its own handler.
- **Idea if it comes back:** log `WM_ACTIVATE`, `WM_NCACTIVATE` and `GetLastError` around the overlay's first
  activation. Compare with whatever first-launch setup touches activation (the system media controls, the taskbar
  buttons, mpv creating its window on its own thread).
