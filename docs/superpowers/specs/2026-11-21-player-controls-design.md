# Player controls: next episode, pin on top, idle hide — design

Small change, three parts.

## Why

- **Next episode:** skippable end credits are often not the last part of the file, so after "Skip credits" the video
  keeps playing; the only quick way on is seeking to the end to get the "Up next" screen.
- **Pin on top:** keep the player above other windows while watching windowed.
- **Idle hide:** in a normal window the controls (and cursor) never hide; they should hide after the pointer rests, as
  in fullscreen.

## Goals / non-goals

- Goals: an icon button for the next episode at any point; a pin toggle during playback; controls and cursor hide
  after 3 s of no real pointer movement, windowed as in fullscreen.
- Non-goals: a "Next episode" text button beside "Skip credits"; remembering the pin between plays; a pin outside the
  player.
- Anti-goals: the next button jumping somewhere other than where autoplay would go; the pin staying on after the player
  closes.

## Approaches (picked: A, A, A)

1. **Next episode.** A (picked): `PlaybackSession` exposes the next episode, from the episode list it loads at start
   via `NextEpisodeResolver`, and a method to play it through `PlayEpisodeAsync`. Testable beside autoplay. B: compute
   it in `PlayerViewModel` — duplicates Core logic.
2. **Pin.** A (picked): `PlayerViewModel.IsPinned`, mirrored by `RootViewModel` and applied as `Window.Topmost` on the
   main window, the way fullscreen is; the owned overlay follows. Off when the player closes. B: Win32 `HWND_TOPMOST`
   from the overlay link — only if A doesn't carry the overlay.
3. **Idle hide.** A (picked): a pointer move counts only if its screen position changed, filtering synthetic
   `WM_MOUSEMOVE`s (suspected source: `OverlayLink.Sync` repositioning the overlay on every main-window layout pass,
   which the visible title bar keeps triggering). Confirm the cause with a temporary trace first. B: stop syncing on
   layout passes — fragile.

> **Revised during build (owner-approved), idle hide:** a trace showed no synthetic moves, and the controls did hide in
> a normal window. Built instead: only the bars' content (title, top buttons, seek bar and transport row) counts as
> "pointer over the controls"; the faded strips don't. The motion filter was not built.

## Decided

- Next: icon button (skip-to-next glyph) in the bottom bar after Forward; **Shift+N**; shown for episodes, disabled
  when there is no next episode (last episode, list not loaded yet).
- Pin: icon toggle in the top bar beside the subtitles button; hidden in fullscreen; not persisted.
- Idle hide: same 3 s delay and same "keep" rules (paused, menu open, pointer over the bars) as today.

## Left to the builder

Icon geometry; tooltip wording; whether the pin shows its "on" state by accent colour or a filled glyph.
