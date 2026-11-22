# Contributing to Matinee

Thanks for your interest. Matinee is a one-person hobby project, so changes go like this:

1. **Open an issue first** and agree the change there. Pull requests without an agreed issue may be closed, however
   good they are: it keeps both of us from spending time on something that won't be merged.
2. Then send a pull request that links the issue, with tests for what it changes.

Bug reports and ideas are welcome any time through the [issue forms](https://github.com/mtfarkas/matinee/issues/new/choose).
Security problems go through [SECURITY.md](SECURITY.md).

By contributing you agree your contribution is licensed under the GNU General Public License, version 3 or later, like
the rest of Matinee.

## Build and run

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download) (the version in `global.json`). To `publish` a
package you also need Visual Studio's "Desktop development with C++" workload: the updater is compiled with Native AOT,
which needs its linker (when running from Git Bash, put `C:\Program Files (x86)\Microsoft Visual Studio\Installer` on
`PATH` so the build finds `vswhere`).

Fetch libmpv first (once, and again whenever the pin in `build/deps.json` changes; see [libmpv](#libmpv)):

```bash
dotnet run --project build/Matinee.Build -- fetch-deps
dotnet build Matinee.slnx
dotnet run --project src/Matinee.App
```

Run the tests (Core, the Jellyfin client, the mpv wrapper against the real libmpv, the build tool, the updater, and
the app's view models plus headless UI tests):

```bash
dotnet test Matinee.slnx
```

Matinee keeps its local data in `%LOCALAPPDATA%\Matinee`: settings, the account (without the token), per-show track
memory, the token encrypted with DPAPI, the image cache, seek-bar previews and the error log. mpv never writes a log
file.

### Linux

Matinee also runs on Linux (x64; X11, or Wayland through XWayland). It uses the system's libmpv instead of the pinned
Windows DLL, so `fetch-deps` isn't needed:

```bash
sudo apt install libmpv2            # Fedora: sudo dnf install mpv-libs
dotnet run --project src/Matinee.App
```

On Linux the video goes through mpv's render API into an OpenGL view inside the main window (Avalonia prefers EGL,
which VA-API hardware decoding needs), the window uses the system title bar, the token is kept in the desktop keyring
(Secret Service; with no keyring it isn't kept, and the login screen says so), and there's no in-app updater. Data
lives in `~/.local/share/Matinee`.

Tests: the keyring tests run only inside `build/ci/linux-test-session.sh`, which starts a private D-Bus session with a
throwaway, unlocked GNOME Keyring and no display, as CI does (`sudo apt install gnome-keyring dbus`):

```bash
build/ci/linux-test-session.sh dotnet test tests/Matinee.App.Tests
```

Without `gnome-keyring` installed they're skipped. Under WSL, think twice before installing it: once it's there, other
programs in WSL that look up secrets start it on WSL's own session bus, and WSLg puts its unlock prompts on the
Windows desktop. Running the Linux tests from a Windows checkout through WSL, keep the Linux build out of the Windows
`bin`/`obj` folders with `--artifacts-path /tmp/matinee-linux`.

### Package

```bash
dotnet run --project build/Matinee.Build -- publish
```

This writes `artifacts/Matinee-<version>-win-x64.zip`: self-contained, ReadyToRun, with libmpv, `Matinee.Updater.exe`
(Native AOT), `matinee-files.txt` (the list of the package's files, which the updater uses to tell Matinee's files from
yours), the licence and the third-party notices, and checks the result, including that the libmpv source copies from
the deps release are in `lib\mpv\source\` (`fetch-deps` puts them there).

To try an update without a release, point `MATINEE_UPDATE_SOURCE` at a folder (or an `http(s)` base URL) that holds
`release.json`, `release.json.sig` and the package, as the `release-assets` build step writes them, and start an older
build. Only releases signed with the repository's key are accepted.

### Measuring

- `MATINEE_TRACE=1` writes the startup timings to `%LOCALAPPDATA%\Matinee\trace.log`.
- `Matinee.exe --perf-probe` measures startup, scrolling through the largest library and memory, writes
  `%LOCALAPPDATA%\Matinee\perf-probe.json`, and closes. It needs a saved sign-in.

Both files hold numbers only. See [the performance notes](docs/superpowers/notes/2026-11-18-perf-pass.md).

## libmpv

libmpv isn't in this repository. Matinee uses [shinchiro](https://github.com/shinchiro/mpv-winbuild-cmake)'s Windows
build, release `20261111`, mirrored unchanged into this repository's
[`deps-libmpv-20261111`](https://github.com/mtfarkas/matinee/releases/tag/deps-libmpv-20261111) release next to mpv's
source and the build recipe. `fetch-deps` downloads it, checks every file against the SHA-256 in `build/deps.json`, and
puts `libmpv-2.dll` in `lib/mpv/` and the source archives in `lib/mpv/source/` (git-ignored). It uses `gh` when it's
installed and signed in, and plain HTTPS otherwise. Files already in place with the right hash are left alone.

To do it by hand instead: take the `mpv-dev-x86_64-20261111-git-bcde6b93cc.7z` asset from shinchiro's release
`20261111` and put its `libmpv-2.dll` in `lib/mpv/`.

The build looks for the DLL in `%MATINEE_MPV_DIR%` when that's set, otherwise in the nearest `lib\mpv\` at or above the
project folder (so git worktrees use the main checkout's copy). It stops with an error when the DLL is missing, or
when its SHA-256 isn't the `MpvDllSha256` pinned in `src/Matinee.Mpv/Matinee.Mpv.csproj`.

**To move to a newer shinchiro build:** add its `mpv-dev-x86_64-…7z`, mpv's source at its commit and the recipe at its
tag to a new `deps-libmpv-<date>` release; update `build/deps.json`, `MpvDllSha256` and the libmpv section of
`THIRD-PARTY-NOTICES.md`; then run the Mpv tests. `LibmpvCapabilityTests` compares the new DLL's decoders, demuxers and
protocols with `build/libmpv/baseline.json` (taken from the 20261111 build) and fails if any is missing, unless
`build/libmpv/dropped.json` lists it with a reason. mpv doesn't report its subtitle decoders, so check those by hand:
play a file with each of ASS (styled), SRT, WebVTT, PGS, DVD and DVB subtitles and an MP4 with `mov_text`, and compare
with the current DLL.

## CI and releases

Every PR, and every push to `main`, runs `.github/workflows/ci.yml`. It checks and never packages:

- `tests (linux)`: every test project (Core, Jellyfin, Build, Update, Updater, Mpv against Ubuntu's `libmpv2`, and the
  App's view models plus headless UI tests), each inside `build/ci/linux-test-session.sh` (a private D-Bus session with a
  throwaway GNOME Keyring).
- `tests (win-x64)`: the whole solution is built with warnings as errors (the Windows-only projects compile only
  here), then only the tests tagged `Job=Windows` run: the shipped win-x64 libmpv (capability baseline, publish layout,
  a playback smoke test), DPAPI, Windows file locking and paths, the custom title bar, and the updater's Windows host.
  Tag a new test `[Trait("Job", "Windows")]` when it needs Windows.
- `workflows`: actionlint over `.github/`.
- `ci`: green only when all of the above are; this is the one status to look at.

Versions come from the commit messages ([Conventional Commits](https://www.conventionalcommits.org/): `feat:`,
`fix:`, `perf:` …). release-please keeps a release PR open that bumps the version in
`src/Matinee.App/Matinee.App.csproj` and writes `CHANGELOG.md`. Merging it tags `v<x.y.z>` and creates the release;
the `release` workflow, the only one that builds a package, makes `Matinee-<x.y.z>-win-x64.zip` on Windows and then,
on Linux, waits for `ci` to pass on that commit and attaches the zip, the setup exe built from it, `release.json` and
`SHA256SUMS.txt`, each with its signature. To rebuild a release's package, run the `release` workflow from the Actions
tab with its tag.

Repository setting this needs: *Settings → Actions → General → "Allow GitHub Actions to create and approve pull
requests"*.

## Project layout

| Path | What it is |
|---|---|
| `src/Matinee.Core` | Models, track selection and memory, skip-segment detection, next-episode logic, playback session and reporting, settings. No UI or platform code. |
| `src/Matinee.Jellyfin` | The Jellyfin API client, behind an `IMediaServer` interface. |
| `src/Matinee.Mpv` | The libmpv binding and the mpv player (video surface, header auth, track mapping). |
| `src/Matinee.App` | The Avalonia app. |
| `src/Matinee.Update` | Update logic with no UI: the signed release manifest, update sources, the file list, staging and the folder swap. |
| `src/Matinee.Updater` | `Matinee.Updater.exe` (Native AOT): the update, setup and uninstall modes, with the Windows dialogs, UAC, shortcuts and installed-apps entry. |
| `build/Matinee.Build` | The build tool: fetch-deps, publish, release assets and release notes. |
| `build/libmpv` | The libmpv capability baseline that a newer libmpv is checked against. |
| `tests/` | xUnit tests for each project. |
| `spikes/` | Throwaway proofs (the video overlay, seek-bar preview options). |
| `docs/superpowers/` | Designs, implementation plans, spike verdicts and notes. |

The original design is in [docs/superpowers/specs/2026-11-17-matinee-design.md](docs/superpowers/specs/2026-11-17-matinee-design.md).
