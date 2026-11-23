# More player controls (issue #36) — deferred

**Status:** 1 owner decision open (playback speed), 6 manual checks waiting on the owner, 3 follow-ups open.
Plan: `docs/superpowers/plans/2026-11-23-more-player-controls.md`. Spec:
`docs/superpowers/specs/2026-11-23-more-player-controls-design.md`.

What was verified here: unit tests for the key table, the help built from it, chapter / percent / cycling behaviour,
auto-skip in the session (once per segment, undo, per item) and in the view model (note, undo, fade), the setting's
round trip, and a headless test that the key help card shows one row per help entry and closes on a click. Nothing was
run against a real mpv or looked at by eye: headless tests here don't render.

## Owner decision

1. **Playback speed** (out of scope for #36). The v1 design lists it as a non-goal; the issue asks to revisit it. It's
   cheap with mpv (`speed`, with `audio-pitch-correction` on by default), and the key table now makes adding keys
   (for example `[` / `]` and Backspace to reset, as mpv does) a few lines plus a notice. Decide whether it's in, and
   whether the speed is per video or remembered.

## Manual checks (owner)

1. **Key help looks right.** Play anything, press `?` (Shift+/ on US; on a Hungarian layout Shift+comma, which types
   `?`). The card should sit in the middle, two columns, readable over a bright video, and close on `?`, Esc or a click.
   Also the keyboard button at the top right. Code: `src/Matinee.App/Features/Player/KeyHelpView.axaml`. If the
   two-column grid is cramped in a small window, switch the `UniformGrid` to one column below a width.
2. **`?` on your layout.** If `?` doesn't open it, the typed symbol isn't reaching `HandleKey`
   (`PlayerKeys.Map(..., symbol)`, `MainWindow.axaml.cs` `OnKeyDownTunnel`, `PlayerOverlayWindow.OnKeyDown`). Fix idea:
   also handle `TextInput` in the overlay window for "?".
3. **Chapter buttons.** Play a file with chapters: two chevron-and-bar buttons beside the seek buttons; hidden for a
   file without chapters. Page Up / Page Down should move by chapter with the chapter's name shown at the top. Check
   that the icons read as "chapter" and not as "previous / next episode" (`IconChapterPrevious` / `IconChapterNext` in
   `src/Matinee.App/Theme/Icons.axaml`).
4. **Number keys.** 0–9 on the main row and on the numpad (NumLock on) jump to 0–90 %. With NumLock off the numpad
   sends arrows / Page Up etc., which is mpv's behaviour too.
5. **S / A cycling.** Each press shows "Subtitles: …" / "Subtitles off" / "Audio: …" and the track menu shows the same
   pick; the next episode of that show starts with it.
6. **Auto-skip.** Settings → Skip intro and credits → Skip automatically → Intro. Play an episode with an intro: it
   jumps past it and shows "Skipped intro · Undo" bottom right for 5 s; Undo goes back to the intro's start and the
   "Skip intro" button shows. With "Intro and credits", credits that run to the end go straight to the "Up next" screen.

## Follow-ups

1. **Auto-skip also fires when you seek into a segment** you haven't watched (`PlaybackSession.UpdateActiveSegment`,
   `src/Matinee.Core/Playback/PlaybackSession.cs`). The user would notice a seek into the middle of the intro jumping
   past it. Each segment skips only once per item, so a second seek stays. Fix idea: skip only when the position
   entered the segment by playing (the previous position was just before `Start`), not by a seek.
2. **Two quick Page Down presses can land on the same chapter**, as the second is worked out from the position before
   the first seek lands (`PlayerViewModel.NextChapter`, `src/Matinee.App/Features/Player/PlayerViewModel.Controls.cs`).
   Fix idea: remember the last chapter target for a second and step from it.
3. **Merge with issue #37.** #37 adds `I` (info overlay) to the old `switch` in `PlayerKeys.Map`; this PR replaced the
   switch with the `Bindings` table. Whoever merges second adds a row `new(Key.I, KeyModifiers.None,
   PlayerCommand.<its command>)` to `BuildBindings` and, optionally, a line in `Descriptions` (without one the help shows
   the command's name split into words). `PlayerKeysTests.UnmappedKeyIsNull` asserts `I` is unmapped and must drop that
   line.
