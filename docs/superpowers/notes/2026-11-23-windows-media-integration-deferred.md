# Windows media integration (issue #32) — deferred

**Status:** 6 manual checks waiting on the owner, 4 follow-ups open (jump list, icon refresh on DPI change and on theme
change, gate window tuning). Plan: `docs/superpowers/plans/2026-11-23-windows-media-integration.md`.

What was verified here: a scratch harness on Windows 11 drove `WindowsMediaControls` in a real Avalonia window and
read the result back through `GlobalSystemMediaTransportControlsSessionManager`. Title, subtitle, thumbnail, playing and
paused status and next-enabled all matched. Pause, Next and Previous sent through that API reached `ButtonPressed` on
the UI thread. The taskbar buttons were added, and `WM_COMMAND`/`THBN_CLICKED` for both buttons came through as
TogglePlayPause and Next. `Clear` removed the session. Nothing was checked by eye and no real key was pressed, so the
checks below are still open.

## Manual checks (owner)

1. **Media flyout looks right.** Play an episode, then press a volume key or open Quick Settings (Win+A). The flyout
   should show the episode name, "Show · S1 E2" under it and the episode still. Pause / next / stop from it should work.
   Code: `src/Matinee.App/Platform/Windows/SystemMediaControls.cs` (`SetDisplay`). If the subtitle line doesn't show
   for a video: also set `MusicProperties.Artist`, or switch the type to Music. Windows draws the line differently per
   type.
2. **Lock screen** (Win+L while playing): the same title and picture, and play/pause works.
3. **Media keys with Matinee focused act once.** Press play/pause, next track, previous track (restarts the video) and
   stop on a keyboard with media keys while the player has focus. Each press should act exactly once. If one press
   still acts twice, the key and the SMTC press came more than 500 ms apart: raise `MediaCommandGate.Window`
   (`src/Matinee.App/Features/Player/MediaCommandGate.cs`).
4. **Media keys with another app focused.** Same keys while a browser has focus, with nothing else playing. They
   should reach Matinee through SMTC.
5. **Taskbar thumbnail buttons.** Hover Matinee's taskbar button while playing. You should see play/pause (the icon
   follows the state) and next episode (dimmed on the last episode or a movie). Both should work and both should be
   gone after the player closes. Check the icons on a light and a dark taskbar (Settings → Personalization → Colors →
   "Choose your mode"). Code: `src/Matinee.App/Platform/Windows/ThumbBar.cs`, `ThumbBarIcons.cs`.
6. **Bluetooth headset button** (if you have one): play/pause from it.

## Follow-ups

1. **Jump list "Continue watching" not built.** It was optional in the issue and it isn't small. It needs
   `ICustomDestinationList` + `IShellLink` COM, a command line that opens an item, and a single-instance handoff so a
   second Matinee passes the item to the running one. Also a refresh whenever Continue Watching changes. The user
   sees no jump list entries. Fix idea: its own issue. Start with `Matinee.exe --play <itemId>` and a named-pipe
   handoff, then the jump list over it.
2. **Taskbar icons don't follow a DPI change.** `ThumbBar` constructor (`ThumbBarIcons.Create` at the window's DPI
   then). Moving the window to a monitor with a different scale leaves the icons slightly blurry or small. Fix: listen
   for `WM_DPICHANGED` in `ThumbBar.WndProc`, recreate the icons and call `Apply`.
3. **Taskbar icons don't follow a theme change.** `ThumbBar.LightTaskbar()` is read once. Switching between the light
   and dark Windows mode while Matinee runs leaves white icons on a light taskbar (or black on dark) until restart.
   Fix: on `WM_SETTINGCHANGE` with `"ImmersiveColorSet"`, recreate the icons.
4. **The gate window is a guess.** `MediaCommandGate.Window` = 500 ms. Unknown until manual check 3: whether a focused
   window gets both the key and the SMTC press, and how far apart. If they never both arrive, the gate is harmless. If
   they arrive further apart, it needs raising.
