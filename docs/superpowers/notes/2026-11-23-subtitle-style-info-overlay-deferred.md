# Subtitle styling and playback info overlay (issue #37): deferred items

**Open:** 2 manual checks (owner), 6 follow-ups. Nothing blocking.

What shipped: a `SubtitleStyle` setting (font, text and outline colour, outline size, shadow, background box,
`sub-pos`, ASS override; mpv's own defaults, clamped in `SettingsStore`), mapped to mpv by `SubtitleOptions.For` and set
when the player starts; a "Subtitle style" card on the Settings page with a drawn preview; a playback info overlay on
`I` and the player's info button, reading mpv once a second only while open. Spec:
`docs/superpowers/specs/2026-11-23-subtitle-style-info-overlay-design.md`.

## Manual checks

1. **Open: subtitle style in the real player.** The headless tests draw no pixels, so neither the preview nor mpv's
   result was looked at.
   - Settings → Subtitle style: the preview looks like a subtitle line (outline visible, box and shadow when turned
     on, the line moves up as "Vertical position" goes down, grows with the Subtitles card's "Size").
   - Play something with SRT subtitles after changing font, colours, outline, box and position: mpv shows them so,
     and roughly as the preview did.
   - Play something with styled ASS subtitles (anime signs/karaoke): with "Override styled subtitles" off they look
     as before this change; on, they take the chosen style.
   - PGS/DVD picture subtitles: only "Vertical position" and size can affect them; nothing breaks.
   - Untouched settings: subtitles look exactly as before (the defaults are mpv's, checked by
     `SubtitleOptionsTests.EveryOptionExistsAndDefaultsAreMpvs`).
2. **Open: playback info overlay on real files.** Press `I` while playing: the card sits top left under the title and
   doesn't cover the controls; values update about once a second; "Decoder" says "Hardware (d3d11va)" (or similar)
   with hardware decoding on and "Software" with it off in Settings; an HDR10 and a Dolby Vision file show "HDR10" /
   "Dolby Vision"; a 5.1 track shows its layout; "Source" names the version picked on the details page; `I` again (or
   the button) hides it. Check it stays readable in a small window.

## Follow-ups

1. **Open: style changes don't apply while a video plays.** `src/Matinee.Mpv/MpvPlayer.cs` (`Configure`) sets the
   options once at start; the Settings page isn't reachable from the player, and the page says "Changes apply from the
   next video". The user would notice nothing unless they want to tweak subtitles mid-film. Fix idea: an
   `IPlayer.ApplySubtitleStyle` that sets the same `SubtitleOptions` as properties, and a small style flyout in the
   player's track menu.
2. **Open: the box and shadow colour is fixed.** `src/Matinee.Mpv/SubtitleOptions.cs` leaves mpv's default
   `sub-back-color` (`#AF000000`). A user who wants an opaque or lighter box can't have it. Fix idea: a
   `BackColor` member and a picker beside the box toggle.
3. **Open: the preview is an approximation.** `src/Matinee.App/Features/Settings/SubtitlePreview.cs` draws with
   Avalonia's text stack ("sans-serif" drawn as Segoe UI/Arial), not libass; font metrics, outline joins and the box
   padding differ a little from mpv's. Fix idea: if it matters, render a frame with a hidden mpv (`MpvFrameGrabber`)
   over a still with the real options.
4. **Open: the font list says "sans-serif" for the default.**
   `src/Matinee.App/Features/Settings/SubtitleStyleSettings.cs` (`Load`) puts mpv's name first. A user may not know it
   means "mpv's default". Fix idea: a `FontChoice(Name, Label)` with "Default" as the label.
5. **Open: HDR without the server's range relies on mpv's transfer function.** `PlaybackInfo.Hdr` in
   `src/Matinee.App/Features/Player/PlaybackInfo.cs` shows "HDR (PQ)" for both HDR10 and Dolby Vision when the server
   gave no `VideoRange` (mpv can't tell them apart). Rare with Jellyfin 10.10+, which always reports it. Fix idea:
   read `video-params/sig-peak` / DV side data if mpv exposes it.
6. **Open: Esc doesn't close the info card.** `PlayerViewModel.Escape` closes a menu, then fullscreen, then the
   player; the info card is left to `I`. A user pressing Esc to dismiss it would stop playback instead (only when not
   fullscreen and no menu is open). Fix idea: close the info card first in `Escape`, if the owner prefers that; left
   as is so Esc keeps its documented order and the sibling #36 key-help overlay can decide the same rule for both.
