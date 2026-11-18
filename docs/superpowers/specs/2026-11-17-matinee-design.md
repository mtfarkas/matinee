# Matinee — design

Date: 2026-11-17
Status: approved 2026-11-17

## Intent

A native desktop client for a Jellyfin server that feels as polished as Infuse: quick to open, light on resources, calm and good-looking, and always direct-playing through mpv.

**Why:** the user currently uses Jellyfin Media Player (JMP). JMP direct-plays through mpv, which matters because the user's Jellyfin server runs on a Raspberry Pi that can't transcode. But JMP is basically the web app in a wrapper and lacks basic quality-of-life features. The headline example is that it doesn't remember the chosen audio and subtitle languages for a show.

**Success:** the user replaces JMP with Matinee for everyday viewing, and the app never needs the server to transcode.

## Goals

- Direct play only, decoded client-side by libmpv, with hardware decoding.
- Audio and subtitle choices are remembered per series and reused automatically.
- A snappy, low-resource app: fast cold start, smooth scrolling, low idle RAM and CPU.
- A flat, elegant, intuitive UI that gets out of the way during playback.
- An architecture that allows cross-platform builds (macOS, Linux, and eventually Android and iOS) and more server types (Emby, Plex) later.
- Learning a little Rust is a nice bonus, not a goal, so it doesn't drive any v1 decisions.

## Non-goals (v1)

- Transcoding, or any server-side processing.
- Playback speed control.
- Downloads or offline viewing.
- Music, photos, live TV.
- Multiple servers or user profiles at once, Emby, Plex.
- macOS, Linux and mobile builds (the code is prepared for them, but nothing more).

## Anti-goals (it fails even if it technically works)

- It feels like a web page in a wrapper: sluggish navigation, janky scrolling, heavy RAM use.
- Playback quality worse than plain mpv: dropped frames, broken HDR, worse subtitle rendering.
- Material-design look, or busy and cluttered chrome.
- It asks the server to transcode, or falls back to transcoding silently.

## Constraints

- **Server:** Jellyfin, recent 10.10+, on a Raspberry Pi. It can't transcode, and it's modest at serving images, so the client must request resized images and cache them.
- **v1 platform:** Windows 10/11 x64.
- **User's skills:** .NET (strong) and Go. Rust is interesting to them but new.

## Approaches considered

| | Approach | Trade-off |
|---|---|---|
| **A (picked)** | .NET + Avalonia + libmpv | Uses the user's existing skills. Avalonia is mature, GPU-rendered via Skia, cross-platform, and easy to style flat. ~80–150 MB RAM. No Rust learning. |
| B | Rust + Slint/iced + libmpv | Leanest, and teaches Rust. But the GUI ecosystem is younger, so poster grids, image caching and animations are more do-it-yourself, and the user would be learning the language at the same time. Much slower to a usable v1. |
| C | Rust + Tauri (web UI) + libmpv | Easiest to make pretty, but WebView2 costs 150–250 MB and it drifts back toward "web app in a wrapper", which is JMP's problem. |
| — | Go (Fyne/Wails) | Ruled out: the GUI options are weaker than the above, or are just a webview like C. |

The user picked **A**. Learning Rust was "a nice bonus", and cross-platform matters to them, which Avalonia covers.

## Decided by the user

### Overall flow
1. The app opens on **Home**, which shows **Next Up** (next episodes of in-progress shows), **Continue Watching** and the libraries.
2. **Movies:** open the details page, pick audio and subtitles there if wanted, then play.
3. **Shows:** from Next Up the user can either
   - press play directly, which uses the show's last audio and subtitle settings, or
   - open the episode details page and pick tracks there, the same as for a movie.
4. Tracks can also be changed mid-playback.

### During playback
- Pause and resume.
- Seek back and forward by a **configurable** number of seconds, with the arrow keys and on-screen buttons.
- Change audio and subtitle tracks.
- A **season and episode dropdown** for jumping to another episode.
- If the file or server marks intro, outro or credits, offer a **"Skip intro" / "Skip credits"** button.
- When an episode ends, **autoplay the next one** (can be turned off in settings).
- No playback speed control.

### Visual direction
- **Direction B, "sidebar rail"**, chosen from three mockups. That means:
  - a dark UI with a narrow icon rail on the left: Home, one entry per library (see "Libraries in the rail"), Search, and Settings at the bottom;
  - Next Up shown as wide 16:9 episode thumbnails with a thin progress bar, title, and "S2 E5 · 22 min left";
  - library rows and grids of 2:3 posters below.
- Flat and elegant, not Material. The user wants it intuitive and otherwise doesn't have strong opinions.
- The UI stays out of the way during playback, which is most of the app's use.

### Tech
- .NET + Avalonia + libmpv (approach A).

## My calls (proposed by me; the user didn't object, but they're mine)

### Remembering tracks
- Stored **per series**, as **audio language + subtitle mode + subtitle language**. Subtitle mode is one of off, forced only, or full.
- Stored by language, not by track index, because track order varies between episodes.
- Also stored: the picked subtitle track's title tag (approved by the user on 2026-11-18). It breaks ties between subtitle tracks of the same language and mode, e.g. several full English fansubs, and finds a remembered track that has no language tag. An exact title wins. Failing that, the title is matched without its bracketed credits and ignoring case, because fansub credits change from episode to episode ("English Dubtitles [Hikari/Mario2109]" vs "[Hikari/Ghosty64]"). When no track has that title, language + mode apply as before. Still never by index.
- **Updated** whenever the user changes tracks, either on the details page or mid-playback.
- **Fallback** when an episode doesn't have the remembered language: the global default languages from settings, then the file's default track.
- **Movies** use the global defaults. A choice made for one movie isn't remembered beyond that playback.
- Stored **locally** (see "Left to the builder" for the store). Jellyfin's own server-side "remember selections" isn't relied on.

### Skip intro and credits
- Use Jellyfin's **media segments** API (10.10+, filled in by plugins such as Intro Skipper) when segments exist.
- Otherwise, fall back to **chapter names** in the file that match intro, opening, OP, outro, ending, ED or credits (case-insensitive, with a small configurable list).
- The button appears for the length of the segment. A press seeks to the segment's end. No auto-skip in v1.

### Sync with the server
- Report playback start, progress about every 10 s, pause and resume, and stop, through Jellyfin's Sessions/Playing endpoints, so resume positions and watched status match the web UI and other devices.
- Resume from the server's position, with a "Resume from 18:40 / Start over" choice on the details page. Play from Next Up resumes automatically.

### Login and servers
- One server: enter its URL, then log in with username and password, or with **Quick Connect**.
- The access token is stored with Windows DPAPI.

### Remote playback (decided by the user: sometimes watches away from home, over Tailscale)
- There's no special remote mode. The server URL is whatever the user enters, typically the Tailscale address or MagicDNS name, which also works at home. Plain HTTP and HTTPS both work.
- Direct play stays the only path. Smooth remote viewing comes from:
  - a generous mpv network cache and readahead (configurable, with sensible defaults such as `cache=yes` and a demuxer cache of a few hundred MB);
  - a visible buffering indicator showing buffered amount and download speed while stalled;
  - showing the file's bitrate on the details page, so the user can tell whether it'll play well remotely.
- Reverse-proxy and self-signed-certificate handling isn't needed in v1, since Tailscale covers access.

### Libraries in the rail (decided by the user: currently just Movies and Shows, but they don't want to be locked into that)
- The rail is built **dynamically from the server's libraries**. Each library gets its own entry, with an icon by type: movies, shows, or other.
- Home shows Next Up, Continue Watching, then a "Recently added" row per library.
- Library types the v1 player doesn't support (music, photos) are hidden.

### Screens in v1
- Home, a movies library grid, a shows library grid, and series → season → episode pages.
- Movie and episode details pages, with the track pickers, resume, and start over.
- Search, settings, and the playback screen.

### Playback controls (in addition to the user's list)
- Fullscreen toggle (double-click and F), volume, mute.
- A progress bar with chapter or segment marks.
- Controls auto-hide after a few seconds without mouse movement.

### Settings
- Seek step.
- Autoplay next on or off, with a countdown on the end screen.
- Default audio and subtitle languages.
- Subtitle size.
- Hardware decoding on or off (passed through to mpv `hwdec`).
- Server and account.

### Direct play enforcement
- Always request the original file via Jellyfin's direct stream URL (`/Videos/{id}/stream?static=true`). Never ask for a transcode.
- External subtitle files known to the server are passed to mpv as `sub-files`.

### Video and UI architecture
- mpv renders with its own GPU backend (`vo=gpu-next`, D3D11 on Windows) into a native child window. This keeps hardware decoding, HDR and frame timing as good as plain mpv.
- Playback controls are drawn by Avalonia in a transparent overlay window on top of the video window, kept in sync. This is how the app avoids the "airspace" problem where native child windows paint over the toolkit's own UI.
- The mpv's own on-screen controller is disabled.

### Code structure (for cross-platform and other servers later)
- **`Matinee.Core`:** domain models, track memory, settings, and playback orchestration, which covers next-episode logic, segment detection and progress reporting. No UI and no platform code.
- **`Matinee.Jellyfin`:** the Jellyfin API client, behind an `IMediaServer` interface so Emby or Plex can be added later.
- **`Matinee.Mpv`:** libmpv P/Invoke wrapper, plus an `IVideoSurface` interface. v1 implements the Windows child-window surface. macOS (NSView), Linux X11, Wayland and mobile would use mpv's render API.
- **`Matinee.App`:** the Avalonia UI.

### Risk handling
- The calls above are proposals. A spike may overturn them, and if one does, report it rather than force it.
- **First task is a time-boxed spike on the video overlay architecture.** It covers move and resize, fullscreen, multi-monitor, DPI changes, and focus and input between the windows.
- **Planned fallback:** mpv's render API (OpenGL) into an Avalonia surface. That's simpler UI composition, at some cost to HDR and D3D11 quality.

### Performance targets (acceptance bar for "snappy")
- **Cold start:** under 1.5 s to an interactive Home with a warm image cache, on a mid-range PC.
- **RAM:** under 150 MB while browsing, not counting mpv's video buffers during playback.
- **Scrolling:** smooth (no visible hitches) through a library of 1,000+ posters. This needs virtualized grids and thumbnail-sized images.
- **Seeking:** a seek within an already-buffered range feels instant. Track switches don't restart playback.
- Startup profiling and grid virtualization are early must-haves. Trimming and NativeAOT are optional later polish.

## Left to the builder

- MVVM library choice (e.g. CommunityToolkit.Mvvm or ReactiveUI) and the DI setup.
- Whether to use a generated Jellyfin SDK (`Jellyfin.Sdk`) or hand-written API calls.
- Local storage for settings, track memory and the image cache. JSON files or SQLite are both fine, stored in `%LOCALAPPDATA%\Matinee`.
- Image caching details: memory plus disk, sizes requested from the server per view.
- Where libmpv comes from: a bundled `libmpv-2.dll` from a known build, with the version pinned.
- Exact keyboard map beyond the arrows, space, F and Esc.
- Styling details within direction B: colors, type scale, motion.
- Installer and packaging, and the update mechanism (can be minimal in v1).
- Logging and test strategy. Core and the Jellyfin client should be unit-testable without the UI.
