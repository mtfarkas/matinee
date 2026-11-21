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

### Package

```bash
dotnet run --project build/Matinee.Build -- publish
```

This writes `artifacts/Matinee-<version>-win-x64.zip`: self-contained, ReadyToRun, with libmpv, `Matinee.Updater.exe`
(Native AOT), `matinee-files.txt` (the list of the package's files, which the updater uses to tell Matinee's files from
yours), the licence and the third-party notices, and checks the result.

To try an update without a release, point `MATINEE_UPDATE_SOURCE` at a folder (or an `http(s)` base URL) that holds
`release.json`, `release.json.sig` and the package, as the `release-assets` build step writes them, and start an older
build. Only releases signed with the repository's key are accepted.

### Measuring

- `MATINEE_TRACE=1` writes the startup timings to `%LOCALAPPDATA%\Matinee\trace.log`.
- `Matinee.exe --perf-probe` measures startup, scrolling through the largest library and memory, writes
  `%LOCALAPPDATA%\Matinee\perf-probe.json`, and closes. It needs a saved sign-in.

Both files hold numbers only. See [the performance notes](docs/superpowers/notes/2026-11-18-perf-pass.md).

## libmpv

libmpv isn't in this repository. `fetch-deps` downloads the pinned build from this repository's `deps-libmpv-<date>`
release named in `build/deps.json`, checks it against the SHA-256 there, and puts `libmpv-2.dll` in `lib/mpv/`
(git-ignored). It uses `gh` when it's installed and signed in, and plain HTTPS otherwise. `--with-sources` also
downloads the source of everything built into that libmpv into `lib/mpv/source/`; nothing in the build needs it.

The build looks for the DLL in `%MATINEE_MPV_DIR%` when that's set, otherwise in the nearest `lib\mpv\` at or above the
project folder (so git worktrees use the main checkout's copy). It stops with an error when the DLL is missing, or
when its SHA-256 isn't the `MpvDllSha256` pinned in `src/Matinee.Mpv/Matinee.Mpv.csproj`.

### How libmpv is built

Matinee's libmpv is built by this repository, so the exact source of every library inside it can be published next to
it (the GPL asks for that). The inputs are in `build/libmpv/`:

- `pins.json`: [shinchiro/mpv-winbuild-cmake](https://github.com/shinchiro/mpv-winbuild-cmake)'s recipe at a fixed
  commit, and every source it fetches pinned to a git commit or an archive's SHA-256.
- `patches/`: our changes to the recipe, applied in order: making it pinnable, and slimming it to what Matinee uses
  (`keep-drop.md` lists every library kept or dropped, and why).
- `dropped.json` and `baseline.json`: what the slimmed libmpv deliberately can't read any more, and what the original
  could. `LibmpvCapabilityTests` (in the Mpv tests) fails if anything else is missing.
- `build.sh`: the only way it's built, the same in WSL and in CI. `setup-ubuntu.sh` prepares Ubuntu 24.04.

**Trial builds run locally, in WSL**, to keep runner time down. Once:

```powershell
wsl --install Ubuntu-24.04
```

Then, inside Ubuntu, with the repository at `/mnt/d/src/matinee` (adjust the path):

```bash
bash /mnt/d/src/matinee/build/libmpv/setup-ubuntu.sh
bash /mnt/d/src/matinee/build/libmpv/build.sh build --work ~/matinee-libmpv --out ~/matinee-libmpv/out
```

The work dir must be on the Linux side (not `/mnt/...`). The first build takes hours: it builds a GCC cross toolchain
first. Later builds reuse it and only rebuild what changed. The output is `out/libmpv-<date>-x86_64.7z` and
`out/source/` (every source archive, the recipe as built, `pins.json`, our patches and `SHA256SUMS`). To try that DLL on
Windows, set `MATINEE_MPV_DIR` to a folder holding it and pass `-p:MpvDllSha256=<its sha256>` to `dotnet build`/`test`.

**To bump libmpv:** change `RECIPE_COMMIT` in `build.sh` if wanted, run `build.sh pin --work ~/matinee-libmpv` (it
rewrites `pins.json`), build and test locally, commit, then run the **libmpv** workflow from the Actions tab. It builds
from the committed pins on a clean runner, publishes a `deps-libmpv-<date>` pre-release with the DLL and its sources,
and opens a PR that points `build/deps.json` and `Matinee.Mpv.csproj` at it. Close and reopen that PR to run CI on it,
check playback, and merge.

## CI and releases

Every PR, and every push to `main`, runs `.github/workflows/ci.yml`. It checks and never packages:

- `tests (linux)`: the Core, Jellyfin, Build, Update and Updater tests, on Linux (they need no libmpv or Windows API).
- `tests (win-x64)`: the whole solution is built with warnings as errors, and the Mpv and App tests run on Windows
  (they drive the native libmpv, Win32 and DPAPI).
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
| `build/Matinee.Build` | The build tool: fetch-deps, publish, release assets and notes, and the libmpv pin/apply/sources/switch commands. |
| `build/libmpv` | The libmpv build: pins, patches, scripts, capability baseline. |
| `tests/` | xUnit tests for each project. |
| `spikes/` | Throwaway proofs (the video overlay, seek-bar preview options). |
| `docs/superpowers/` | Designs, implementation plans, spike verdicts and notes. |

The original design is in [docs/superpowers/specs/2026-11-17-matinee-design.md](docs/superpowers/specs/2026-11-17-matinee-design.md).
