# Plan 2 feedback from the first manual pass (2026-11-17)

Found by the user against the real server. Work on these later; nothing here is started.

## Bug

1. **The subtitle picked from memory is the wrong track.** Audio memory works. For a show with several English subtitle tracks, the details page preselected "English Dubtitles [Hikari/Ghosty64] - ASS" instead of the one the user picked. The other tracks were Stylized / Signs-Songs-Titles (forced) / Basic (SUBRIP), plus a Japanese track.
   - **Likely cause (not yet verified):** track memory stores only *language + mode*, which the design specifies ("by language, not by track index"). With several full English tracks, `TrackSelector` takes the first non-forced English one, so it can't tell "Stylized" from "Basic" from "Dubtitles". The Dubtitles track's language tag should also be checked (it may not be `eng`).
   - **Possible fix:** also remember the picked track's title (or codec + title words) as a tiebreaker within the language, still never the index. This changes a design "my call" (track memory), so propose it to the user before changing it.

## UX changes

2. **A custom title bar** instead of the native window frame. This interacts with the video overlay window from the plan 1 spike (WM_NCACTIVATE handling, fullscreen), so plan it together with plan 3's player window.
3. **A visible back button** on pushed pages (series, season, details). Esc, mouse back and Alt+Left work, but there's no visual cue.
4. **Search results for episodes** show only the show's title, so the user can't tell what matched. Show the episode name (and "S1 E2") on episode results, at least.
