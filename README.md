# Matinee

A calm, fast desktop player for your [Jellyfin](https://jellyfin.org) server, built with .NET and Avalonia. It always
direct-plays through mpv and never asks the server to transcode.

Matinee is for people whose server can't, or shouldn't, transcode (a Raspberry Pi, say). It aims for an
Infuse-like experience: quick to open, light on resources, and out of the way while you watch.

> **Status: v1 feature-complete, early.** Signing in, browsing, playback, settings and a portable Windows package
> work. Windows 10/11 x64 first.

## Features

**Working now:**
- Sign in with username and password, or with Quick Connect. The server address is checked first, and Jellyfin's
  default port is tried if you leave it out. The access token is stored with Windows DPAPI.
- A sidebar rail built from your libraries, plus Home (Next Up, Continue Watching, Recently added), virtualized
  poster grids, series → season → episode pages, and search.
- **Collections** in their own sidebar entry: a collection opens as a grid of its movies and shows, and a movie's or
  show's page lists the collections it's part of. Collections are made in Jellyfin's web app.
- **Sort and filter** each library and collection (name, date added, release date, rating, runtime; unwatched,
  favorites). Each grid remembers its choice.
- **Watched and favorites:** right-click any poster, or use the check and heart on an item's page. A change shows on
  every page at once, and cards show a heart and a check in the corner.
- An episode's page links to its season and its show, and a season's page links back to its show.
- **Refresh** (the rail button above Settings, or F5) reloads the page you're on, your libraries and your
  collections, so a collection made in Jellyfin's web app shows without restarting.
- Details pages with audio and subtitle pickers, Resume / Start over, and the file's bitrate.
- **Per-show track memory.** Your audio and subtitle choice is remembered for each series and picked again on the
  next episode. It matches by language and by the track's title, ignoring the release-group credits that change
  from episode to episode, and never by track number.
- Images are requested resized and cached on disk and in memory (with a bounded memory budget), at most four
  downloads at a time, so a modest server isn't flooded.
- **Playback through libmpv**, always direct play: mpv's own GPU renderer (D3D11) with hardware decoding, and
  Matinee's controls drawn in an overlay window above the video. The controls show when you move the pointer over
  the video and hide when it rests or leaves.
  - Pause and resume, seek by a step (10 s by default), a progress bar with chapter and intro/credits marks,
    volume and mute, fullscreen.
  - Switch audio and subtitles while playing; for a series the choice is remembered, as on the details page.
  - "Skip intro" / "Skip credits" from Jellyfin's media segments, or from chapter names.
  - A season and episode menu, and autoplay of the next episode after a 10 s countdown.
  - Playback start, progress, pause and stop are reported to the server, so resume points and watched marks match
    the web app.
  - While stalled, a buffering line shows how much is buffered and the download speed.
  - **Seek-bar previews:** hovering the bar shows the thumbnail for that 10-second stretch at once, and it never
    changes while the pointer stays in the stretch. Matinee uses the server's trickplay images when it has them;
    otherwise a second, hidden mpv makes them from the file's keyframes (no work for the server beyond serving it):
    - from the start of playback, coarse first and then finer, pausing whenever the video has under 10 s buffered;
    - the stretch under the pointer and its neighbours first;
    - about 100 MB of extra reading for a new 1080p episode, once: the thumbnails (about 2 MB an episode) are kept
      on disk, so a rewatch or resume has them all at once.

    Turn it off in Settings on a metered or remote connection.
  - Subtitle and audio delay keys for an out-of-sync file (they reset with each video).
  - Windows doesn't sleep or start the screensaver while a video plays.
- **Settings:**
  - seek step, autoplay, hardware decoding, seek-bar previews and their disk space (200 MB by default);
  - default audio and subtitle languages (used for movies, and for a show until you pick its tracks);
  - subtitle size, network cache size;
  - the chapter names that count as intros and credits;
  - the account, and the version.

  Changes apply from the next video.
- The window opens where you left it, at the same size (moved back onto the screen if that monitor is gone).
- Fast to open: an interactive Home in about 0.8 s on a fast PC with a warm image cache, using about 70 MB of memory
  while browsing (see [the performance notes](docs/superpowers/notes/2026-11-18-perf-pass.md)).

## Player keys

| Key | Action |
|---|---|
| Space, K, media play/pause | Pause / resume |
| Left / Right | Seek back / forward by the step |
| Up / Down | Volume up / down |
| M | Mute |
| F, F11, double-click | Fullscreen |
| Esc | Close a menu, then leave fullscreen, then stop playback |
| Z / X | Subtitles 100 ms earlier / later (for this video) |
| Ctrl+Z / Ctrl+X | Audio 100 ms earlier / later (for this video) |

A single click on the video never pauses.

## Requirements

- Windows 10 or 11, x64
- A Jellyfin server, version 10.10 or newer
- To build: the [.NET 10 SDK](https://dotnet.microsoft.com/download). To `publish` a package (the updater is compiled with
  Native AOT): Visual Studio's "Desktop development with C++" workload, for the linker.

## Install

Two ways, both from the [releases page](https://github.com/mtfarkas/matinee/releases). Neither needs a .NET runtime:
the package is self-contained and includes libmpv.

- **Setup:** run `Matinee-<version>-win-x64-setup.exe`. It installs into `%LOCALAPPDATA%\Programs\Matinee` (or any
  folder you pick), adds a Start menu shortcut (and a desktop one if you tick it) and an entry in Settings → Apps, and
  offers to open Matinee. Run it normally, not as administrator; it asks for admin rights itself if the folder needs
  them, such as `C:\Program Files\Matinee`.
- **Zip:** unzip `Matinee-<version>-win-x64.zip` anywhere and run `Matinee.exe`. Nothing is installed or registered.

**Updates** come through Matinee itself. It checks GitHub for a newer release shortly after it starts and then every
24 hours (Settings → About has "Check for updates"), and shows "Matinee x is available" at the top of the window.
"Update now" downloads the package, checks its signature and SHA-256, closes Matinee, swaps the folder and starts the new
version; if that doesn't start, the previous one is put back. A video that's playing is never cut off: the update waits
until you close it. A folder that needs admin rights (Program Files) asks once per update, and the new Matinee still
runs as a normal user. Your settings and sign-in live in `%LOCALAPPDATA%\Matinee` and stay.

Copies from 0.6.0 and earlier have no file list, and a Matinee folder that shares its folder with other files can't be
swapped safely; both update by hand once (replace the folder, or run the setup exe). A zip run from inside Explorer's
zip view is told to extract it first. Uninstall from Settings → Apps; it asks whether to remove your settings and
sign-in too.

To try an update without a release, point `MATINEE_UPDATE_SOURCE` at a folder (or an `http(s)` base URL) that holds
`release.json`, `release.json.sig` and the package, as the `release-assets` build step writes them, and start an older
build. Only releases signed with the repository's key are accepted, so use the real key to sign test releases.

Errors are written to `%LOCALAPPDATA%\Matinee\logs\matinee.log`, with one previous file kept beside it (about 2 MB in
all). Nothing is sent anywhere. Tokens are removed, but the log can still show your server's address, item ids and
Windows paths containing your user name, so look it over before attaching it to a public bug report.

The package includes libmpv, which is GPL-3.0-or-later, so the package as a whole is distributed under the GPL;
Matinee's own code stays MIT. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Build and run

Fetch libmpv first (once, and again whenever the pin in `build/deps.json` changes; see [libmpv](#libmpv)):

```bash
dotnet run --project build/Matinee.Build -- fetch-deps
dotnet build Matinee.slnx
dotnet run --project src/Matinee.App
```

Run the tests (Core, the Jellyfin client, the mpv wrapper against the real libmpv, and the app's view models plus
headless UI tests):

```bash
dotnet test Matinee.slnx
```

Matinee keeps its local data in `%LOCALAPPDATA%\Matinee`: settings (including the player's seek step, autoplay,
hardware decoding, subtitle size, cache size and last volume), the account (without the token), per-show track
memory, the token encrypted with DPAPI, and the image cache. mpv never writes a log file.

### Package

```bash
dotnet run --project build/Matinee.Build -- publish
```

This writes `artifacts/Matinee-<version>-win-x64.zip`: self-contained, ReadyToRun, with libmpv, `Matinee.Updater.exe`
(Native AOT; this is the step that needs the C++ workload), `matinee-files.txt` (the list of the package's files, which
the updater uses to tell Matinee's files from yours), the licence, the GPL text and the third-party notices. It checks the result, including that the libmpv source for this build is kept
in `lib\mpv\source\` (the GPL asks that it be available to whoever gets the zip).

### Measuring

- `MATINEE_TRACE=1` writes the startup timings to `%LOCALAPPDATA%\Matinee\trace.log`.
- `Matinee.exe --perf-probe` measures startup, scrolling through the largest library and memory, writes
  `%LOCALAPPDATA%\Matinee\perf-probe.json`, and closes. It needs a saved sign-in.

Both files hold numbers only.

### libmpv

libmpv isn't in this repository. `dotnet run --project build/Matinee.Build -- fetch-deps` (the build tool in `build/Matinee.Build`) gets the pinned build: it downloads it from this
repository's [`deps-libmpv-20261111`](https://github.com/mtfarkas/matinee/releases/tag/deps-libmpv-20261111) release
(an unchanged copy of shinchiro's build, next to its source), checks every file against the SHA-256 in
`build/deps.json`, and puts `libmpv-2.dll` in `lib/mpv/` and the source archives in `lib/mpv/source/` (git-ignored). It
uses `gh` when it's installed and signed in (needed while the repository is private), and falls back to plain
HTTPS when gh is missing or fails. Files
already in place with the right hash are left alone.

To do it by hand instead: take the `mpv-dev-x86_64-20261111-git-bcde6b93cc.7z` asset from
[shinchiro/mpv-winbuild-cmake](https://github.com/shinchiro/mpv-winbuild-cmake/releases), release `20261111`, and
put its `libmpv-2.dll` in `lib/mpv/`.

The build looks for the DLL in `%MATINEE_MPV_DIR%` when that's set, otherwise in the nearest `lib\mpv\` at or above
the project folder (so git worktrees use the main checkout's copy). It stops with an error when the DLL is missing,
or when its sha256 isn't the pinned
`88504ee5560942a955405e99dfb5971368e4cf851321f36565bf2a667271db1b`, and copies it next to the app and the tests.

### CI and releases

Every PR, and every push to `main`, runs `.github/workflows/ci.yml`. It checks and never packages:

- `tests (linux)`: the Core, Jellyfin, Build, Update and Updater tests, on Linux (they need no libmpv or Windows API).
- `tests (win-x64)`: the whole solution is built with warnings as errors, and the Mpv and App tests run on Windows
  (they drive the native libmpv, Win32 and DPAPI).
- `workflows`: actionlint over `.github/`.
- `ci`: green only when all of the above are; this is the one status to look at.

Downloads are cached: the NuGet packages per OS and job, and the pinned libmpv (keyed by `build/deps.json`, so only a
new pin downloads it again). Caches from `main` are shared with pull requests.

Versions come from the commit messages ([Conventional Commits](https://www.conventionalcommits.org/): `feat:`,
`fix:`, `perf:` …). release-please keeps a release PR open that bumps the version in
`src/Matinee.App/Matinee.App.csproj` and writes `CHANGELOG.md`. Merging it on GitHub tags `v<x.y.z>`, creates the
release, and the `release` workflow, the only one that builds a package, makes `Matinee-<x.y.z>-win-x64.zip` on
Windows and then, on Linux, waits for `ci` to pass on that commit and attaches the zip, the setup exe built from it,
`release.json` and `SHA256SUMS.txt`, each with its signature. To
rebuild a release's package, run the `release` workflow from the Actions tab with its tag (`skip_ci_check` uploads even
when `ci` has no passing run for the tag's commit).

Repository setting this needs: *Settings → Actions → General → "Allow GitHub Actions to create and approve pull
requests"*. (Branch protection isn't available on a free private repository; if it ever is, require the `ci` check.)

## Project layout

| Path | What it is |
|---|---|
| `src/Matinee.Core` | Models, track selection and memory, skip-segment detection, next-episode logic, playback session and reporting, settings. No UI or platform code. |
| `src/Matinee.Jellyfin` | The Jellyfin API client, behind an `IMediaServer` interface so other servers can be added later. |
| `src/Matinee.Mpv` | The libmpv binding and the mpv player (video surface, header auth, track mapping). |
| `src/Matinee.App` | The Avalonia app. |
| `src/Matinee.Update` | Update logic with no UI: the signed release manifest, update sources, the file list, staging and the folder swap. |
| `src/Matinee.Updater` | `Matinee.Updater.exe` (Native AOT): the update, setup and uninstall modes, with the Windows dialogs, UAC, shortcuts and installed-apps entry. |
| `tests/` | xUnit tests for each project. |
| `spikes/VideoOverlaySpike` | A throwaway proof of the mpv video and overlay window approach. |
| `spikes/TrickplaySpike` | A throwaway measurement of the mpv options for making seek-bar previews. |
| `docs/superpowers/` | The design, implementation plans, the spike verdict, and notes. |

The design is in [docs/superpowers/specs/2026-11-17-matinee-design.md](docs/superpowers/specs/2026-11-17-matinee-design.md).

## Privacy

Matinee talks only to the server you sign in to. The access token is sent only in the `Authorization` header, never
in a URL, and it's never written to logs. mpv gets it the same way, as an HTTP header, and its log lines are
redacted.

## License

Matinee's source code is released under the [MIT License](LICENSE).

The shinchiro libmpv builds include GPL-licensed components. libmpv isn't part of this repository, but a build of
Matinee distributed together with such a `libmpv-2.dll` is subject to the GPL.
