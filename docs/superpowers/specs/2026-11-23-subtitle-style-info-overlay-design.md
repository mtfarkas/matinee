# Subtitle styling and the playback info overlay (issue #37) — design

## Subtitle styling

A new `SubtitleStyle` record in `Matinee.Core.Settings`, held as one member of `AppSettings` (`SubtitleStyle`) so the
file, equality and the store each gain one line. `SubtitleScale` stays where it is (its slider stays in the existing
Subtitles card).

| Member | Default | Range / validation | mpv option |
|---|---|---|---|
| `Font` | `sans-serif` | trimmed, at most 100 chars, empty → default | `sub-font` |
| `TextColor` | `#FFFFFF` | `#RRGGBB` or `#AARRGGBB`, upper-cased; anything else → default | `sub-color` |
| `OutlineColor` | `#000000` | as above | `sub-outline-color` |
| `OutlineSize` | 1.65 | 0–6, finite | `sub-outline-size` |
| `ShadowOffset` | 0 | 0–4, finite | `sub-shadow-offset` |
| `BackgroundBox` | off | — | `sub-border-style` = `background-box` / `outline-and-shadow` |
| `Position` | 100 | 0–100, finite (100 = bottom) | `sub-pos` |
| `OverrideEmbedded` | off | — | `sub-ass-override` = `force` / `scale` |

The defaults are the pinned libmpv's own defaults (0.42, read from `option-info/<name>/default-value`), so a user who
never touches the section sees exactly what they saw before; `scale` is mpv's default for `sub-ass-override`, which is
what "leave ASS alone" means today (ASS keeps its styles, `sub-scale` still applies). The box and shadow colour is
mpv's default `sub-back-color` (`#AF000000`): not a setting.

`SettingsFile` stores the style as a nullable nested object whose members are nullable too (sparse, like the rest), and
`ToSettings` clamps and validates each one. `SubtitleOptions.For(style, scale)` in `Matinee.Mpv` returns the
`(name, value)` pairs (invariant culture), and `MpvPlayer.Configure` sets them; `PlayerOptions` carries the style.
A Mpv test checks every mapped option exists in the pinned libmpv and the defaults match mpv's.

**Live while playing:** not done. The Settings page isn't reachable while the player is open (it says "Changes apply
from the next video"), so live application would need a new in-player style UI. Recorded in the deferred note.

**Settings UI:** a new "Subtitle style" card under the existing Subtitles card (nothing existing moves): font (system
fonts, the saved one kept if missing), text colour and outline colour (named presets; a hand-edited colour shows as
"Custom"), outline and shadow sliders, background box toggle, vertical position slider, override toggle, and a preview:
a 16:9 dark strip with a sample line drawn the way libass draws it (font size 38 × scale at 720 lines, outline as a
stroked text geometry, shadow offset, box, `sub-pos`). The card's logic lives in its own `SubtitleStyleSettings`
view model exposed by `SettingsViewModel`.

## Playback info overlay

- `PlaybackStats` (Core record, all members nullable) and `IPlayer.ReadStats()`, a default interface method returning
  `PlaybackStats.Empty` (fakes need no change). `MpvPlayer.ReadStats()` reads: `file-format`, `video-format`,
  `video-params/w|h|gamma|primaries`, `container-fps`, `estimated-vf-fps`, `hwdec-current`, `frame-drop-count`,
  `decoder-frame-drop-count`, `vo-delayed-frame-count`, `audio-codec-name`, `audio-params/channel-count`,
  `audio-params/hr-channels`, `video-bitrate`, `audio-bitrate`. Cache comes from `PlayerState` (already observed).
- `PlaybackInfo.Lines(stats, state, source)` formats label/value lines: Source (version label from #39's
  `Labels.Version`), Container, Video (codec · W×H · fps), HDR (server's `VideoRange`, else mpv gamma pq/hlg, else SDR),
  Decoder (Hardware (d3d11va) / Software), Frames (dropped, decoder-dropped, delayed), Audio (codec · layout),
  Bitrate (video + audio from mpv, else the file's), Cache (seconds ahead · speed, "buffering"). Unknown → "—".
- `PlaybackInfoViewModel` (own file) owns `IsOpen`, `Lines` and a 1 s `TimeProvider` timer that runs only while open;
  the read happens on the timer's thread and the lines are posted to the UI thread.
- `PlayerCommand.ToggleInfo` on `I` (no modifiers) in `PlayerKeys`, and an info button in the player's top bar (the
  "menu item"). `PlaybackInfoPanel.axaml` is its own control, placed top-left under the title, not hit-testable,
  shown whether or not the controls are.
