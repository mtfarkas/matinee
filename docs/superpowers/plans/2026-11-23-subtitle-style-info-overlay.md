# Subtitle styling and playback info overlay (issue #37) — plan

Spec: `docs/superpowers/specs/2026-11-23-subtitle-style-info-overlay-design.md`. TDD each step; `dotnet test` at the end.

1. **Settings.** `SubtitleStyle` + limits, `AppSettings.SubtitleStyle`, `SettingsFile` nested sparse member with
   clamping (tests: defaults, round trip, out-of-range and bad colours/fonts clamp or fall back, sparse file).
2. **mpv mapping.** `SubtitleOptions.For` (tests: defaults map to mpv defaults, box/override switch values, invariant
   culture). `PlayerOptions.SubtitleStyle`, `Configure` uses it; `AppServices` passes it. Mpv test: every option exists
   and the defaults equal `option-info/*/default-value`.
3. **Stats.** `PlaybackStats`, `IPlayer.ReadStats` default, `MpvPlayer.ReadStats` (test: headless player returns an
   object without throwing; with the test video loaded, codec and size are filled).
4. **Formatting.** `PlaybackInfo.Lines` (tests: hardware vs software, HDR from server / gamma / SDR, frames, audio,
   bitrate fallback, cache, missing values).
5. **Overlay.** `PlaybackInfoViewModel` (tests: timer only while open, lines refresh each second, closing stops it),
   `PlayerCommand.ToggleInfo` + `I` (key test), top-bar button, `PlaybackInfoPanel` control.
6. **Settings card.** `SubtitleStyleSettings` VM (tests: loads, each change saves only its member, custom colour kept),
   `SubtitlePreview` control, card in `SettingsView.axaml` (smoke test renders).
7. **Docs.** README key table and features; deferred note with manual checks; build + full test run; push; PR
   "Closes #37".
