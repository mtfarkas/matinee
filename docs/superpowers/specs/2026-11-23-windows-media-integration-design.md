# Windows media integration: SMTC, media keys, taskbar buttons — design

Issue [#32](https://github.com/mtfarkas/matinee/issues/32). Small feature, four parts.

## Why

Matinee is a native Windows player but doesn't plug into Windows' media controls: only the play/pause media key works,
and only while Matinee has focus. The media flyout, the lock screen, Bluetooth headset buttons and the taskbar preview
know nothing about what's playing.

## Goals / non-goals

- Goals: the media flyout (and lock screen) shows the title, the show and episode, and the episode's picture, with
  play/pause, next episode and stop working from it; media keys next/stop/previous; play/pause and next-episode buttons
  on the taskbar thumbnail while a video plays; all of it in step with the player and gone when playback stops.
- Non-goals: a seek/timeline in the flyout; a jump list (optional in the issue; deferred, see the note); controls while
  nothing plays.
- Anti-goals: one press acting twice (a key reaching both the window and the flyout); the flyout staying up after the
  player closes; a Windows TFM for the whole app (the App tests run on Linux in CI).

## Approaches (picked: A, A, A)

1. **Reaching WinRT.** A (picked): raw COM vtable calls for the handful of interfaces needed
   (`ISystemMediaTransportControlsInterop`, `ISystemMediaTransportControls`, its display updater, video properties,
   `RandomAccessStreamReference` statics, the ButtonPressed delegate as a native COM object). The app keeps targeting
   plain `net10.0`, like the existing `Win32` interop. Verified on Windows 11 with a scratch harness that read the
   session back through `GlobalSystemMediaTransportControlsSessionManager` (title, subtitle, thumbnail, status, next
   enabled) and pressed Pause/Next/Stop through it: each arrived. B: retarget the app to
   `net10.0-windows10.0.19041.0` and use C#/WinRT — a TFM change for the whole app and its tests, and a large projection
   assembly in the package.
2. **Where the logic lives.** A (picked): a platform-neutral `IMediaControls` (show what's playing / clear; raises
   button presses) and a `MediaControlsBridge` in the player feature that follows `PlayerViewModel` and loads the
   artwork. The Windows class (`WindowsMediaControls`) only draws: SMTC plus the taskbar buttons. Testable with a fake.
   B: drive SMTC from `PlayerViewModel` directly — untestable, and grows a class #33 is also touching.
3. **Double presses.** A (picked): a small gate in the player drops a media command that arrives from the other source
   (keyboard vs. Windows' media controls) within 500 ms of the same command. Whether a focused window gets both the
   key and the SMTC press depends on the shell; the gate makes it safe either way. B: stop handling media keys in the
   window when SMTC is up — breaks them if SMTC fails to start.

## Decided

- **Flyout text:** episode → title is the episode name, the line under it "Show · S1 E2"; movie → its name alone.
- **Artwork:** the item's landscape image (episode still; a movie's thumb or backdrop), else its poster; 480 px wide,
  through the image disk cache. Shown once loaded; the text doesn't wait for it.
- **When:** shown once the first file has loaded (a failed start never flashes the flyout); kept through episode
  switches; cleared and hidden when the player closes.
- **Buttons:** play, pause, stop always; next when there's a next episode; previous always.
- **Previous track (key or flyout):** restarts the current video from the beginning. There's no "previous episode" in
  the player today, and restart is what most players do on a first press.
- **Media keys:** next track → next episode (as Shift+N), stop → stop playback (closes the player, as the stop button
  does), previous track → restart.
- **Taskbar buttons:** play/pause (icon follows the state) and next episode (disabled without one), hidden when the
  player closes. Icons are Segoe Fluent Icons / MDL2 glyphs drawn with SkiaSharp at the small-icon size, white on a dark
  taskbar and black on a light one.

## Left to the builder

Tooltip wording; icon size details; how the bridge cancels an artwork load that a newer item superseded.
