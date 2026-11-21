# mpv load-reset race — deferred items

**Status 2026-11-21:** open: 1.

Main's CI (run 44904974044, `tests (win-x64)`) failed `MpvPlayerTests.NewLoadResetsPositionAndDuration`: the previous
file's 3 s `time-pos` event landed after `LoadAsync` had reset the position to the new file's 1 s. Fixed on
`fix/mpv-load-race`: from a load until mpv's `StartFile` event, `MpvPlayer` ignores the previous file's position,
duration, cache and paused-for-cache events (`src/Matinee.Mpv/MpvPlayer.cs`, `Apply`, `_previousFile`).

1. **Not reproduced locally.** 25 local runs of the test all passed before the fix; the fix is from reading the code,
   with a pure unit test of the gate (`tests/Matinee.Mpv.Tests/MpvStateTests.cs`). What the user would notice if the
   fix were incomplete: rarely, a new episode's seek bar briefly shows the previous one's position. Check: watch the
   next few `main` CI runs of `tests (win-x64)`. Fix idea if it recurs: match events to the new file's playlist entry
   id.
