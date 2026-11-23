# Specials placed in seasons: deferred items

**Open:** 1 manual check (owner), 5 follow-ups (all minor). Nothing blocking.

The fix: episodes now carry Jellyfin's special placement (`AirsBeforeSeasonNumber`, `AirsAfterSeasonNumber`,
`AirsBeforeEpisodeNumber`, requested with `fields=SpecialEpisodeNumbers`). `Core/Episodes/AiredOrder.cs` ports
Jellyfin's aired-order rules. The season page, the details page's season row, the player's episode menu and autoplay
all use it.

## Manual check

1. **Open: check against the real server.** On Dragon Ball Z, open Season 2. The three specials should sit between
   E2 and E3 as "Special · …", and autoplay from S2 E2 should run through them into E3. The episode menu should list
   them in Season 2 (code "Special") and under Specials.

## Follow-ups

1. **Open: the server setting is ignored.** `src/Matinee.Core/Episodes/AiredOrder.cs` always honours placements.
   Jellyfin only does that when the server's `DisplaySpecialsWithinSeasons` is on (the default). The user would notice
   that with the setting off, Jellyfin web keeps specials out of seasons but Matinee still puts them in. Reading the
   setting needs admin (`System/Configuration`). Fix idea: compare a season's episode list from
   `Shows/{id}/Episodes?seasonId=` with the placed specials, or add a Matinee setting if anyone asks.
2. **Open: autoplay from a placed special always follows the aired order.**
   `src/Matinee.Core/Episodes/NextEpisodeResolver.cs:13`. Started from the Specials season page, a placed special
   moves on to the next episode of the season it airs in, not to the next special. Matinee has no record of where
   playback was started. Fix idea: pass the page the episode was started from (Specials or a numbered season) into
   the playback session.
3. **Open: a placed special's details page shows the Specials row.**
   `src/Matinee.App/Features/Details/DetailsViewModel.cs:147`. Opening "Videl's Crisis" from Season 2 shows "More from
   Specials", not Season 2. Fix idea: when the page is opened from a season row, carry that season along. Otherwise
   use the placed season.
4. **Open: season card counts leave out placed specials.**
   `src/Matinee.App/Features/Series/SeasonViewModel.cs:155` counts by the episode's own season. Season 2 reads "12
   episodes" while its page lists 15. Fix idea: count with `AiredOrder.Season(...)`.
5. **Open: another mpv test may race the same way.** `tests/Matinee.Mpv.Tests/MpvPlayerTests.cs:153`
   (`NewLoadResetsPositionAndDuration`) failed once on main (run 44904974044, win-x64, 2026-11-21). A position or
   duration event from the first file seems to land after the second load has reset the state. The user notices
   only red CI. The PR #27 CI run hit the sibling race in `LoadStartsAtRequestedPositionAndKnowsDuration`, where
   `IsPaused` was checked before mpv's pause event arrived; that one is fixed (it now waits for the event). Fix idea:
   check whether `_previousFile` is cleared before the old file's last `time-pos`/`duration` events are delivered.
   Separately, the first wait in `LoadStartsAtRequestedPositionAndKnowsDuration` (position >= 2 s) passes at once,
   because the load already sets `Position` to the start point, so it doesn't prove the seek happened.
