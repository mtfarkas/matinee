# QoL pass: owner feedback from the first real use (2026-11-20)

**Status 2026-11-20:** all done in plan 10 (`docs/superpowers/plans/2026-11-20-qol-followups.md`, branch
`fix/qol-followups`). Pending the owner's checks on the real server: the badges' look, the episode/season links,
and a new collection appearing after F5.

To fix in the next release. Each item has the owner's report and a first guess at the cause from the code (not yet
verified).

1. **Cards don't show favorites.** Shows, movies, seasons and episodes need a visible favorite indicator on their cards,
   like the watched check.
   - Cause: `PosterCard`/`LandscapeCard` only draw the watched badge; `MediaCardViewModel.IsFavorite` exists but isn't
     shown.

2. **A collection created while the app runs doesn't appear.** No automatic updating or polling: the owner wants a
   refresh button somewhere. It did appear later, probably after playing a video and coming back.
   - Cause: grids load once; the after-playback `ShellViewModel.Refresh` reloads the current page, which is why it showed
     up then. The rail's library list is also fetched once per session (`_railFilled`), and `CollectionIndex` is never
     invalidated (deferred minor 7). A refresh button should reload the current page, the rail's libraries and the
     collection index.

3. **Trickplay thumbnails are too transparent.**
   - Likely cause: `FrameImages.ToBitmap` copies mpv's `bgr0` pixels, whose fourth byte is 0, into a `Bgra8888` bitmap;
     `AlphaFormat.Opaque` apparently isn't honoured, so the image draws mostly transparent over the `#99000000` box.
     The plan said "alpha forced to 255" and that step was missed. Force the alpha byte to 255 when converting (and
     check the server-tile path too).

4. **No way to get from an episode to its season or show.** For example, clicking a Dragon Ball episode in Next Up opens
   its details page, with no link up to the season or the show.
   - Fix idea: on an episode's details page, make the series name a link to the show and add the season ("Season 2") as
     a link to the season page.

5. **"Recently added in Shows" shows a bare episode title.** For a show still airing, the card shows the newest
   episode's title alone, which is confusing. If it means "a new episode of this show arrived", it must also show the
   show's name and the episode number.
   - Cause: Jellyfin's `Items/Latest` returns the episode itself when a single new one arrived (several get grouped
     into the series). The poster card's title is `item.Name`. For an episode, use the series name as the title (and
     its poster) with "S2 E5 · Title" under it, and have the card open the episode.
