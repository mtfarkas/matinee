# Volume boost above 100%

## Why
Some files are mastered quietly; at 100% they are still too soft. Like VLC, the player should be able to amplify
past 100% in software, so the user does not have to turn up the system volume (and then get blasted elsewhere).

## Goals
- Player volume goes from 0% to 150%.
- Works from the overlay slider and the Up/Down keys (step stays 5).
- The volume, boosted or not, is remembered for the next playback exactly as today.

## Non-goals
- No setting to change the ceiling; 150% is fixed.
- No normalization/compression (no `af` filters) — plain gain, which can clip at high boost, as in VLC.
- No volume OSD or other new UI beyond the slider change.

## Approaches
- **Remember the boosted volume (picked).** Simplest; same as VLC. Risk: the next file starts loud.
- Save it but start the next video at ≤100%. Avoids surprises, but a quiet series must be re-boosted every episode.
  Rejected by the user.

Ceiling: 150% (my call). VLC's slider stops at 125%; 200% clips audibly on most material.

## Design
- `Matinee.Core`: one shared constant for the maximum (e.g. `PlayerVolume.Max = 150`), used everywhere below.
- `MpvPlayer`: `volume-max` option set to 150; `SetVolume` clamps to 0–150.
- `SettingsStore`: loading clamps the saved volume to 0–150 (a saved 300 now loads as 150); `AppSettings` doc
  comment updated.
- `FakePlayer`: clamps to 0–150, matching mpv.
- Overlay slider: `Maximum` bound to 150, with a tick mark at 100 so normal level is easy to find.
- `PlayerOverlayView.axaml`: converted from Latin-1 to UTF-8 (no BOM), like the other `.axaml` files; its only
  non-ASCII character is the `×` on line 76.
- Tests: volume keys clamp at 150; settings load clamps 300 → 150 and keeps e.g. 140; mpv `SetVolume` accepts >100.

## Left to the builder
- Exact way to draw the 100% tick (Avalonia `TickFrequency`/`Ticks`, or a slider style) — whatever looks right on
  the overlay.
