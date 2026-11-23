# More player controls: chapters, percent seek, track cycling, key help, auto-skip — design

Issue [#36](https://github.com/mtfarkas/matinee/issues/36). Five small parts, all in the player.

## Why

Things people expect from mpv and other desktop players: chapter keys, number keys that jump through the file, keys
that cycle tracks, a way to see the keys, and skipping intros without pressing a button each time.

## Goals / non-goals

- Goals: PageUp / PageDown for the previous / next chapter, with two buttons when the file has chapters; 0–9 (main row
  and numpad) jump to 0–90 %; `S` cycles subtitles (off included) and `A` cycles audio, each with a short note and
  saved to the show's track memory as a menu pick is; `?` and an overlay button show the key map over the video, built
  from the key map's data; a setting (off / intro / intro and credits) that skips segments automatically, with a
  "Skipped intro" note and an undo.
- Non-goals: playback speed (a v1 non-goal in the main design; left to the owner, see the deferred note); rebinding
  keys; chapter names in a menu.
- Anti-goals: a key help list that goes stale when someone adds a key; an auto-skip that loops (skipping again after
  undo or a seek back into the segment); `I`, which issue #37 takes for its info overlay.

## Approaches (picked: A, A, A)

1. **Describable key map.** A (picked): `PlayerKeys` becomes a table of bindings (key, modifiers, command); `Map`
   looks keys up in it and the help is grouped from it by each command's description. A command without a written
   description falls back to its name split into words ("ToggleInfo" → "Toggle info"), so a key added by another PR
   shows up in the help without touching the help. B: keep the `switch` and a hand-written help list — the stale-list
   anti-goal.
2. **Percent keys.** A (picked): ten commands (`SeekPercent0` … `SeekPercent90`), so `Map` keeps returning a plain
   `PlayerCommand?` and the help groups them into one "0–9" row. B: a command with an argument — changes `Map`'s
   shape for every caller and test, and for #37.
3. **Auto-skip.** A (picked): in `PlaybackSession`, which already tracks the active segment and reads settings. It
   skips a segment once per item when the position enters it, raises `AutoSkipped`, and `UndoAutoSkip` seeks back to
   the segment's start (the segment stays marked, so the skip button shows instead). B: in the view model — the session
   is where segments live and is tested in Core.

## Decided

- **Previous chapter:** more than 3 s into a chapter goes to its start, else to the chapter before (mpv's habit). Next
  goes to the first chapter after the position; none after it does nothing. A note shows the chapter's name (or
  "Chapter N"). Buttons beside the seek buttons, only when the file has two or more chapters.
- **Track notes:** "Subtitles: English · Basic", "Subtitles off", "Audio: Japanese"; "No subtitles" / "Only one audio
  track" when there's nothing to cycle to (no pick then).
- **Key help:** `?` comes from Shift+OemQuestion on a US layout, and from the typed symbol `?` on other layouts (on
  Hungarian it's Shift+comma). Esc closes, in order: an open menu, the help, fullscreen, the player. A click anywhere on it closes it. A keyboard button in the top bar opens it.
- **Auto-skip note:** "Skipped intro" / "Skipped credits" with an Undo button, where the skip button sits, for 5 s.
- **Setting:** "Skip automatically" in the "Skip intro and credits" card: Off (default), Intro, Intro and credits.

## Left to the builder

Icon shapes; the help card's layout; key display names.
