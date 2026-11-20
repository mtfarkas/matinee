# QoL pass — design

Date: 2026-11-20. Status: draft for approval.

## Intent

Matinee is v1 feature-complete. Before the in-app updater (the next piece of work), the owner wants one release that
makes Matinee nicer to live with every day: the things a Jellyfin user reaches for and misses today. The updater comes
after, so every later release reaches installed copies on its own.

The owner's server is modest (it's why Matinee never transcodes), has trickplay generation turned off, and the owner
wants to start using Jellyfin collections as a loose tag system ("All Dragon Ball shows", "Anime", "Every Fast &
Furious movie"). Infuse shows seek-bar thumbnails against this same server, so Matinee should too.

## Goals

1. **Collections**, browsed mostly as their own library, and linked from movies and shows ("Part of: …").
2. **Mark watched / unwatched** from any poster and from the item's page.
3. **Favorites**, set the same way, and usable as a library filter.
4. **Sort and filter** in library grids (and inside a collection).
5. **Subtitle and audio delay** keys while playing.
6. **Window size and position** remembered between launches.
7. **No sleep or screensaver** while a video plays.
8. **Trickplay**: thumbnails above the seek bar on hover, from the server's trickplay images when it has them and
   made by Matinee itself when it doesn't.

## Non-goals

- Editing collections in Matinee (creating them, adding or removing items). They're set up in Jellyfin's web app
  (the owner's decision).
- A separate Favorites page or Home row. Favorites are a filter.
- Playlists, music, live TV, playback speed (still v1 non-goals).
- Trickplay thumbnails anywhere but the player's seek bar (no hover previews on cards or the details page).
- Remembering delays across videos or per show.
- Restoring fullscreen at launch.

## Anti-goals (it fails even if it technically works)

- **Trickplay that hurts playback**: stalls, buffering, or a busy modest server because thumbnails are being made.
  The video always wins.
- **Thumbnails that are wrong**: an old frame shown as the current one, or HDR thumbnails that are blown out.
- **Browsing that gets slower**: sort/filter or collections that make grids janky, or Home that takes longer to open.
- **Cluttered chrome**: menus and buttons that make the calm, poster-first look busy. New controls stay quiet
  (a right-click menu, a small icon button on item pages).
- **The server asked to transcode** or do any processing for any of this.

## Constraints

- Everything in `docs/superpowers/specs/2026-11-17-matinee-design.md` still holds: direct play only, Jellyfin 10.10+,
  Windows 10/11 x64, the code structure (Core / Jellyfin / Mpv / App), cross-platform-ready layering (platform code
  behind interfaces in `Platform/`), performance budgets.
- Code reaches `main` only through PRs; CI must stay green. Conventional commits drive release-please.
- No new runtime dependencies are needed: the pinned libmpv already contains FFmpeg's `zscale` and `tonemap` filters
  and the software render API (verified by the spike).

## Approaches considered (trickplay)

Trickplay is the only part with a real choice of how to build it. The rest each have one sensible way, described
under Design.

All three use the server's trickplay images first when they exist (Jellyfin 10.9+ lists them on the item). They
differ in what happens when the server has none. In every case a second, hidden libmpv instance reads the same file
over its own connection, seeks to keyframes and draws small frames with mpv's software render API.

- **A. Only on hover.** Make the frame for the hovered spot on demand, keep it for the rest of the video. Simplest and
  reads nothing until you hover, but every new spot shows nothing for ~0.2–0.4 s on the owner's server.
- **B. Everything in the background.** Walk the whole file at a fine interval while playing so hover is always
  instant. Rejected: reading a frame every few seconds of a 4K remux competes with playback on a modest server.
- **C. A coarse background pass plus hover detail (chosen).** A light pass makes about 120 frames spread over the
  whole file, filled in by halving (middle, then quarters, eighths …) so there's a rough frame everywhere along the
  bar within seconds. It runs only while playback has plenty buffered. Hovering shows the nearest ready frame at once
  and fetches the exact spot. Most work of the three, but always shows something and costs little.

**The spike** (`spikes/TrickplaySpike`, throwaway) measured a hidden libmpv against the owner's server:

| | 1080p H.264 episode, 3.8 Mbit/s |
|---|---|
| per thumbnail, default mpv settings | 250–500 ms, ~4.7 MB read |
| per thumbnail, tuned settings | 170–300 ms (worst ~570), ~0.7 MB read |
| decode + draw alone (local file) | ~15–30 ms |

The tuned settings, which the real thing must use: FFmpeg's HTTP reader (`lavf://` URL prefix) instead of mpv's curl
reader, which reads ~4.5 MB ahead after every seek; `demuxer-thread=no`, which removes a ~200 ms wait per seek;
`cache=no`, `demuxer-readahead-secs=0`, `hr-seek=no` (keyframe seeks), `pause=yes`, no audio or subtitle tracks,
software decoding (hardware decoding gave no gain). What's left per thumbnail is Jellyfin's cost of answering a new
range request. A 120-frame coarse pass of a 1080p film is therefore ~40 s of background work and ~85 MB read.

HDR (PQ/HLG) frames drawn by the software renderer come out blown out; FFmpeg's tone-mapping chain
(`zscale` → linear → `tonemap=hable` → bt.709) fixed it in the spike at ~30 ms per frame. Frames can never be more
detailed than the file's keyframe spacing (often 2–10 s): nearer positions return the same keyframe.

The owner picked **C**.

## Design

### Collections

- **Where they appear.** Jellyfin exposes collections as a library view with collection type `boxsets`, which
  `ItemMapper` currently hides (`UnsupportedCollections`). It comes back as a rail entry like any library, with its own
  kind (`LibraryKind.Collections`) and icon.
- **The Collections page** is a poster grid of the collections (items of type `BoxSet`), using the same virtualized,
  paged grid as other libraries.
- **A collection's page** is a poster grid of its members: movies and shows mixed (a collection may hold series, e.g.
  "All Dragon Ball shows"). Movies open their details page, shows their series page. Episodes in a collection, if
  someone adds them in Jellyfin, open their details page as everywhere else.
- **Sort and filter** work on both pages, exactly as in other libraries (see below). A collection remembers its own
  choice like a library does.
- **Not on Home** *(builder-check call)*: un-hiding the `boxsets` view would make Home add a "Latest" row for it, one
  more request at startup. `LibraryKind.Collections` is excluded from Home's Latest rows.
- **In search** *(builder-check call)*: search also asks for `BoxSet`, so typing "Dragon Ball" finds the collection.
- **Collection cards** *(builder-check call)*: get *Add to / Remove from favorites* only, not watched/unwatched —
  marking a BoxSet played cascades to every member, whole series included, which is too broad for one click. A
  collection's own page gets the heart button only.
- **"Part of" links.** A movie's details page and a show's series page list the collections containing the item
  ("Part of: Fast & Furious, Action"), each a link to that collection's page. Not shown for seasons or episodes, and
  not shown when the item is in no collection. Jellyfin's item DTO doesn't list containing collections, so Matinee
  builds the membership map itself: the builder decides how (for example, list all collections and their member ids
  once per session, lazily on the first item page that needs it, cached and refreshed by Retry). It must not slow the
  item page's first paint: the links appear when the map is ready.

### Watched / unwatched and favorites

- **Right-click on any card** (poster or landscape, on Home, library and collection grids, series and season pages,
  search) opens a small menu: *Mark as watched* / *Mark as unwatched*, *Add to favorites* / *Remove from favorites*.
  The labels reflect the item's current state.
- **Item pages** (movie and episode details, series page, season page; a collection page gets the heart only) get two quiet icon buttons beside the play
  buttons: a watched check and a heart, each a toggle, showing the current state.
- **Series and seasons**: marking watched or unwatched applies to every episode in it, which is what Jellyfin does
  for `UserPlayedItems` on a series or season.
- **Jellyfin calls**: `POST`/`DELETE /UserPlayedItems/{id}` and `POST`/`DELETE /UserFavoriteItems/{id}` (10.10 paths,
  with `userId`). `MediaItem` gains `IsFavorite` from `UserData`.
- **After a change** *(builder-check call)*:
  - The state updates at once (optimistically) on every live card and button for that item id, on every page in the
    back stack, through one shared item-state notifier; it's put back with a notice if the call fails.
  - Lists don't reorder or drop items in place: an item marked watched under an *Unwatched* filter stays where it is
    until the page next loads. This keeps the scroll position and avoids reworking grid reload.
  - Home is the exception, because Next Up and Continue Watching depend on watched state: if any watched or favorite
    change happened since Home last loaded, Home reloads when you come back to it.

### Sort and filter

- **A small toolbar** at the top of each library grid and collection page, right-aligned and quiet: a sort dropdown,
  an ascending/descending toggle, and filter toggles.
- **Sort by**: Name (default), Date added, Release date, Rating, Runtime. Jellyfin `sortBy`: `SortName`,
  `DateCreated`, `PremiereDate`, `CommunityRating`, `Runtime`, with `sortOrder`. In a Shows library, *Date added*
  uses `DateLastContentAdded`, so a show that got new episodes moves up, as in Jellyfin's web app *(builder-check
  call)*. Default direction per key: A→Z for
  name, newest/highest first for the others.
- **Filters**: *Unwatched* (`filters=IsUnplayed`) and *Favorites* (`filters=IsFavorite`), combinable.
- **Server-side**: sorting and filtering are query parameters on the existing paged request, so paging and grid
  virtualization stay as they are; changing a choice reloads the grid from the first page.
- **Remembered per library and per collection**, across launches, in a small UI-state file (see Window).
- **An empty result** under a filter says so ("Nothing unwatched here.") rather than the empty-library message.

### Subtitle and audio delay

- **Keys while playing**: Z / X shift subtitles −/+100 ms; Ctrl+Z / Ctrl+X shift audio −/+100 ms (mpv `sub-delay`,
  `audio-delay`). These join `PlayerKeys`, which today ignores keys with modifiers except Alt+Left.
- **Feedback**: a short notice in the player overlay, e.g. "Subtitle delay +200 ms", fading after ~1.5 s; repeated
  presses update the same notice.
- **Per video**: both delays reset to 0 when a new file loads (including autoplay of the next episode). mpv keeps
  these properties across `loadfile`, so the reset is explicit.
- The README's player-keys table gains the four keys.

### Window size and position

- **Saved on close**: the window's normal-state bounds (position and size), and whether it was maximized. If the
  window is fullscreen at close, the state from before fullscreen is saved.
- **Restored at launch** before the window is shown. If the saved bounds no longer fit a connected screen (a monitor
  was unplugged, the resolution changed), the window gets the saved size clamped to the primary screen's working
  area, centered there. No saved state: today's default size and placement.
- **Where**: a UI-state file in the data directory (`%LOCALAPPDATA%\Matinee`), separate from `settings.json` because
  it isn't a setting; written with the existing `AtomicJsonFile`. It also holds the per-library sort/filter choices.
  The builder names it.

### No sleep while playing

- While a video is playing and not paused, Matinee asks Windows to keep the system and the display awake
  (`SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED)`), and clears it when playback
  pauses, stops, fails or the app closes. The call is made on a thread that lives as long as the request (the UI
  thread is fine).
- Behind a platform interface in `Platform/` so other OSes can supply their own later.
- mpv's own `stop-screensaver` stays at its default; Matinee's request doesn't depend on it.

### Trickplay

**Where it shows.** Hovering the seek bar shows a thumbnail above the pointer, with the time under it, kept inside the
video's width at the ends. While dragging the thumb, the thumbnail follows the drag. It hides when the pointer leaves
the bar. When no frame is ready yet for anywhere near the spot, only the time shows.

**Server images first.** When the item lists trickplay info for the playing media source (`Trickplay` field on the
item, requested with `fields=Trickplay`), Matinee uses it: pick the width closest to the display size, compute the
tile sheet and the cell for a time from the info's interval, tile width/height and thumbnail count, and fetch
`/Videos/{itemId}/Trickplay/{width}/{index}.jpg?mediaSourceId=…` through the existing image loading path (disk and
memory caches, the download limit). No hidden mpv runs for such an item.

**Otherwise, frames made by Matinee:**
- **The frame maker** is a second libmpv instance in `Matinee.Mpv`, with no window: software render API, the tuned
  options listed under Approaches, the stream URL with the `lavf://` prefix, and the same request headers as playback.
  It never touches the playing instance. One per playback; started after the video starts playing and torn down
  with the player.
- **Size**: frames are drawn about 320 px wide (scaled for the display), with the video's aspect.
- **HDR**: when the file's transfer is PQ or HLG, the frame maker adds the tone-mapping filter chain; SDR files get no
  filter. The chain scales down before tone-mapping so the filter stays cheap.
- **The coarse pass** aims for about 120 frames over the file (fewer for short files: no closer than ~10 s apart),
  visited by halving so coverage is even early. It runs only while the playing instance is healthy: not buffering,
  and its cache either holds a comfortable amount ahead (the builder picks, e.g. 20 s) or is full (with the default
  300 MiB cache an 80 Mbit/s file only ever holds ~30 s, so "full" must count as healthy). It pauses otherwise and
  resumes when that's true again. Paused playback counts as healthy.
- **High-bitrate files** *(builder-check call)*: the spike measured only a 1080p episode, so the pass has a read
  budget of about 300 MB. After the first few frames it estimates the cost per frame and lowers its frame count to
  stay inside the budget (never below ~30); hover detail is still fetched on demand. If one software-decoded frame
  takes longer than ~1.5 s, the coarse pass stops and only hover detail remains. Implementation includes a manual
  check on a 4K HEVC HDR file (for example Jellyfin's high-bitrate HEVC test clips) to tune these numbers.
- **Hover detail**: after the pointer rests ~100 ms on a spot, the frame maker grabs that spot (the keyframe at or
  before it), ahead of the coarse pass. Only the newest hover request is kept; a stale one is dropped, never shown.
  The thumbnail shows the nearest ready frame meanwhile, and switches when the exact one arrives.
- **Labels never lie**: the time shown is the hovered position; the image is the nearest frame available. The builder
  may show frames from far away more faintly, but must never show nothing when something within a few minutes exists.
- **Memory**: frames live in memory for the current video only, within a fixed budget (about 40 MB) with the coarse
  frames kept in preference to hover frames. Nothing is written to disk.
- **Failure**: if the frame maker can't open the file or errors, trickplay quietly turns off for that video (logged
  to the error log, no notice to the user).
- **Setting**: Settings gets one switch, *Seek bar previews* (on by default), for people on metered or remote
  connections. Off means no hidden mpv and no server trickplay downloads.

## Left to the builder

- How the collection membership map is built and cached, within "doesn't slow the page".
- Exact visual styling of the card menu, the icon buttons, the sort/filter toolbar and the trickplay thumbnail,
  following the existing theme.
- The UI-state file's name and shape; how per-library choices are keyed (library or collection id).
- The coarse pass's buffer threshold, the hover debounce, the frame budget, and how frames are stored for Avalonia.
- How the frame maker is threaded (it needs its own event loop thread, like `MpvPlayer`).
- Tests: Core and Jellyfin pieces unit-tested as today (fake server); the frame maker integration-tested against
  `lib/media/test-1080p.mkv` like the existing mpv tests; the halving order and the pause/resume rule unit-tested
  without mpv.
- Whether this lands as one PR or a few (e.g. collections/sort/watched, player keys/window/sleep, trickplay).
