# Public Release Prep Implementation Plan

> **Revision (2026-11-21, owner's decision): no libmpv build of our own.** Building shinchiro's recipe from pinned
> sources turned out to be far more work than it's worth for a hobby project (a day of fixing upstream packages before
> a single stock build finished). The owner chose to do what the other players surveyed do
> (`docs/superpowers/notes/2026-11-21-libmpv-packaging-survey.md`): ship shinchiro's prebuilt 20261111 DLL, mirrored
> as before, with notices that say honestly what source is available. Accepted risk: the exact source of the libraries
> shinchiro builds from branch heads can't be supplied (common practice; not legal advice). Tasks 2–8 are dropped (their commits
> were reverted), Task 9 shrinks to rewording the notices, and Task 1 (the capability check) is kept. Task 15's
> checklist no longer deletes the old releases. Everything else stands.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make the Windows build ready for strangers: our own pinned, slimmed libmpv with its exact source published,
a repo safe to make public, an updater triaged for strangers, and README/CONTRIBUTING/SECURITY/templates.

**Architecture:** The libmpv build is shinchiro's `mpv-winbuild-cmake` recipe at a fixed commit, rewritten by our
build tool to use only committed pins (`build/libmpv/pins.json`) and slimmed by a patch, driven by one bash script that
runs the same in WSL and in a manual `ubuntu-latest` workflow. The build tool (C#, `build/Matinee.Build`, tested on
Linux) does the logic: resolving pins, applying them, collecting sources, switching `deps.json`. A Windows-side test in
`Matinee.Mpv.Tests` compares a libmpv's decoder/demuxer/protocol lists with a baseline taken from today's DLL.

**Tech Stack:** .NET 10 / C# (build tool, xUnit), bash, CMake + Ninja (shinchiro recipe), GitHub Actions, WSL Ubuntu 24.04.

**Spec:** `docs/superpowers/specs/2026-11-20-public-release-prep-design.md`

## Global Constraints

- The round ends **ready**: never make the repo public, mark a release Latest, or delete a release. Those are the owner's.
- No macOS work; no Linux app work. CI runner layout unchanged.
- No history rewrite.
- libmpv stays GPL-3.0-or-later (mpv and FFmpeg in GPL configuration).
- A published libmpv comes only from a clean CI run of committed inputs, never from a local build.
- `build` mode never resolves a branch: anything fetched that isn't in `pins.json` fails the build.
- Every capability dropped from libmpv is listed in `build/libmpv/dropped.json` with a reason; the capability test enforces it.
- Toolchain (GCC, binutils, mingw-w64) is pinned but its source is not published; the notices name its versions.
- Sources are not downloaded by package builds: `deps.json` records the source manifest, `Publish.cs` stops requiring
  `lib/mpv/source/`.
- Old releases (v0.4.1, v0.5.0, v0.6.0, `deps-libmpv-20261111`) are deleted by/with the owner before going public;
  the capability baseline is captured from the shinchiro DLL **before** that.
- Pull requests only after an agreed issue (owner's decision).
- Matinee's own code becomes GPL-3.0-or-later; `LICENSE` holds the GPL-3.0 text and `COPYING.GPL.txt` goes (owner's decision, 2026-11-21).
- Linux CI unless Windows is truly needed; Windows-only tests go in `Matinee.Mpv.Tests` (already on the Windows job).
- `TreatWarningsAsErrors` is on; code style follows the existing build tool (internal static classes, `BuildFailure`).
- Anything found and not fixed goes in `docs/superpowers/notes/2026-11-20-public-release-prep-deferred.md` (CLAUDE.md).
- Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Pronouns for the owner: they/them.

## Review Focus

1. **A pinned git commit that upstream later force-pushes away, or a tarball whose bytes change**: `build` must fail
   naming the package, never fall back to a branch head. (Task 3 test `ApplyPins_GitPackageUsesCommitNotBranch`,
   Task 4 test `Collect_TarballHashMismatchFails`.)
2. **Packages with git submodules** (libplacebo, others): the published source must include submodule contents at
   their recorded commits. (Task 4 test `Collect_GitPackageIncludesSubmodules`.)
3. **Building inside `/mnt/<drive>` in WSL** (NTFS, slow, case-insensitive): the script refuses and says to use a
   Linux-side work dir. (Task 5 step.)
4. **Decoders compared by name, not codec**: `h264` native vs `h264_cuvid`, `libdav1d` vs `av1`: the baseline compares
   decoder *driver* names; must-haves are checked by *codec* name so a different driver for the same codec passes.
   (Task 1 tests.)
5. **A package the recipe fetches outside ExternalProject's GIT/URL lines** (e.g. a `file(DOWNLOAD)` or a script):
   pin resolution must find nothing unpinned in the rewritten recipe. (Task 3 test `ApplyPins_FailsOnUnpinnedFetch`.)

---

## Phase 1 — Baseline and build tooling

### Task 1: libmpv capability check and baseline from today's DLL

**Files:**
- Modify: `src/Matinee.Mpv/Native/MpvHandle.cs` (add a map-list getter next to `GetStringList`, ~line 121)
- Create: `tests/Matinee.Mpv.Tests/LibmpvCapabilities.cs` (snapshot type + reader)
- Create: `tests/Matinee.Mpv.Tests/LibmpvCapabilityTests.cs`
- Create: `build/libmpv/baseline.json`, `build/libmpv/dropped.json`
- Test: `tests/Matinee.Mpv.Tests/MpvHandleTests.cs`

**Interfaces:**
- Produces: `public IReadOnlyList<IReadOnlyDictionary<string, string>>? MpvHandle.GetMapList(string name)` — null
  unless the property is an array of maps whose values are all strings.
- Produces: `record LibmpvCapabilities(IReadOnlyList<string> Decoders, IReadOnlyList<(string Codec, string Driver)> DecoderCodecs, IReadOnlyList<string> Demuxers, IReadOnlyList<string> Protocols)`
  with `static LibmpvCapabilities Read(MpvHandle mpv)` (from `decoder-list` → `driver`/`codec`, `demuxer-lavf-list`,
  `protocol-list`) and JSON load/save (sorted, ordinal).
- Produces: `build/libmpv/baseline.json` = `{ "decoders": [...], "demuxers": [...], "protocols": [...] }`;
  `build/libmpv/dropped.json` = `{ "decoders": {"name": "reason"}, "demuxers": {...}, "protocols": {...} }` (empty objects now).

- [ ] **Step 1: Write the failing test** `GetMapListReadsDecoderList` in `MpvHandleTests`: on `Headless()`,
  `GetMapList("decoder-list")` is non-empty and every entry has non-empty `"codec"` and `"driver"`;
  `GetMapList("pause")` is null.
- [ ] **Step 2: Run it** — `dotnet test tests/Matinee.Mpv.Tests --filter GetMapListReadsDecoderList` → FAIL (no method).
- [ ] **Step 3: Implement `GetMapList`** the same way as `GetStringList` (node read, `mpv_free_node_contents` in `finally`);
  map nodes are format 8 (`MPV_FORMAT_NODE_MAP`): add `FormatNodeMap = (MpvFormat)8` beside `FormatNodeArray`.
- [ ] **Step 4: Run it** → PASS.
- [ ] **Step 5: Write the failing tests** in `LibmpvCapabilityTests` (all read the pinned DLL via a headless handle):
  - `EveryBaselineEntryIsPresentOrDropped`: for each list, `baseline − current − dropped.keys` is empty; the failure
    message lists the missing names per list.
  - `DroppedEntriesHaveReasons`: every value in `dropped.json` is a non-empty string.
  - `MustHavesArePresent`: decoder *codecs* include `h264, hevc, av1, vp9, mpeg2video, vc1, aac, ac3, eac3, truehd,
    dts, flac, opus, vorbis, mp3, pcm_s16le, ass, ssa, subrip, webvtt, hdmv_pgs_subtitle, dvd_subtitle, dvb_subtitle,
    mov_text`; demuxers include `matroska, mov, mpegts, avi` (webm is served by `matroska`); protocols include `http,
    https, tls`.
  - The tone-map filter is already covered by `MpvFrameGrabberTests.ToneMapFilterIsAcceptedAndStillDraws`; d3d11va/nvdec
    stay a manual check (Task 9).
- [ ] **Step 6: Write the baseline**: a test-only path writes it when `MATINEE_WRITE_LIBMPV_BASELINE=1`
  (`WritesBaselineWhenAsked`, a no-op otherwise). Run it once against the current shinchiro DLL; commit
  `baseline.json`. Expected: the three lists, hundreds of decoders.
- [ ] **Step 7: Run the class** → all PASS against the shinchiro DLL (dropped is empty, current == baseline).
- [ ] **Step 8: Commit** — `test(mpv): libmpv capability baseline from the shinchiro 20261111 DLL`.

### Task 2: Pins model and `libmpv-pin`

**Files:**
- Create: `build/Matinee.Build/Libmpv/Pins.cs`, `build/Matinee.Build/Libmpv/Recipe.cs`, `build/Matinee.Build/Libmpv/PinCommand.cs`
- Modify: `build/Matinee.Build/Program.cs` (usage + `libmpv-pin` case)
- Create: `tests/Matinee.Build.Tests/Libmpv/RecipeTests.cs`, `PinCommandTests.cs`, fixture dir `tests/Matinee.Build.Tests/Libmpv/Fixtures/recipe/`

**Interfaces:**
- Produces `build/libmpv/pins.json`:
  ```json
  { "recipe": { "repository": "https://github.com/shinchiro/mpv-winbuild-cmake", "commit": "<40 hex>" },
    "packages": {
      "<name>": { "group": "library|toolchain", "type": "git", "url": "<url>", "tag": "<ref the recipe named, optional>", "commit": "<40 hex>", "submodules": true },
      "<name>": { "group": "library|toolchain", "type": "archive", "url": "<url>", "sha256": "<64 hex>" } } }
  ```
  The per-source shape is Flatpak's (`type` git with `url`/`tag`/`commit`, or archive with `url`/`sha256`), so the
  Linux port can generate or check a Flatpak manifest against the same pins (survey, 2026-11-21).
  `name` = the `.cmake` file stem (`packages/ffmpeg.cmake` → `ffmpeg`; `toolchain/*.cmake` → group `toolchain`).
- Produces `Recipe.Read(string recipeDir) -> IReadOnlyList<RecipePackage>`;
  `record RecipePackage(string Name, string Group, string File, string? GitRepository, string? GitTag, string? Url, string? UrlHash)`.
- Produces `PinCommand.Run(string recipeDir, string recipeCommit, string outFile, IGitRemote git, IDownloader http, TextWriter log)`;
  `interface IGitRemote { string ResolveCommit(string repo, string refOrCommit); bool HasSubmodules(string repo, string commit); }`
  (real one shells out to `git ls-remote` / a shallow fetch; tests pass a fake), `interface IDownloader { Task<string> Sha256Async(string url); }`.
- CLI: `libmpv-pin --recipe DIR --recipe-commit SHA [--out build/libmpv/pins.json]`.

- [ ] **Step 1: Write failing `RecipeTests`** on a fixture recipe with: a git package with `GIT_TAG main`, one without
  `GIT_TAG` (default branch), one with a fixed tag, a URL package with `URL_HASH SHA256=…`, one URL package without a
  hash, and a `toolchain/` file. Assert each `RecipePackage` field.
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement `Recipe.Read`** — regex over `ExternalProject_Add(...)` blocks for `GIT_REPOSITORY`,
  `GIT_TAG`, `URL`, `URL_HASH`; a file with neither is skipped only if it fetches nothing (headers-only packages that
  use `GIT_REPOSITORY` are still packages).
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: Write failing `PinCommandTests`**: `Pins_BranchResolvedToCommit` (fake returns a hash for `main`),
  `Pins_UrlWithoutHashIsHashed`, `Pins_UrlWithHashKeepsIt`, `Pins_OutputIsSortedAndStable` (two runs, same bytes),
  `Pins_UnresolvableRefFails` (BuildFailure naming the package).
- [ ] **Step 6: Implement `PinCommand`** + the real `IGitRemote`/`IDownloader`; wire the CLI.
- [ ] **Step 7: Run** `dotnet test tests/Matinee.Build.Tests` → PASS (also on Linux CI: the project is in the portable job).
- [ ] **Step 8: Commit** — `feat(build): libmpv-pin resolves the recipe to exact commits and hashes`.

### Task 3: `libmpv-apply-pins`

**Files:**
- Create: `build/Matinee.Build/Libmpv/ApplyPins.cs`; modify `Program.cs`
- Test: `tests/Matinee.Build.Tests/Libmpv/ApplyPinsTests.cs`

**Interfaces:**
- Consumes: `Pins` (Task 2), `Recipe.Read`.
- Produces: `ApplyPins.Run(string recipeDir, string pinsFile, TextWriter log)`; CLI `libmpv-apply-pins --recipe DIR [--pins FILE]`.
  Rewrites each package's `GIT_TAG` to the pinned commit (adding it if missing), removes shallow-clone flags that
  can't fetch a commit, sets `URL`/`URL_HASH SHA256=` from the pin. Fails if the recipe commit in the clone ≠ the pin's.

- [ ] **Step 1: Write failing tests**: `ApplyPins_GitPackageUsesCommitNotBranch`, `ApplyPins_AddsMissingGitTag`,
  `ApplyPins_SetsUrlHash`, `ApplyPins_FailsOnPackageMissingFromPins`, `ApplyPins_FailsOnUnpinnedFetch` (a fixture file
  with `file(DOWNLOAD https://…)` or `git clone` in a command → BuildFailure naming file and line),
  `ApplyPins_IsIdempotent`.
- [ ] **Step 2: Run** → FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** — `feat(build): libmpv-apply-pins pins every package in the recipe`.

### Task 4: `libmpv-sources`

**Files:**
- Create: `build/Matinee.Build/Libmpv/CollectSources.cs`; modify `Program.cs`
- Test: `tests/Matinee.Build.Tests/Libmpv/CollectSourcesTests.cs` (builds tiny local git repos, one with a submodule)

**Interfaces:**
- Consumes: `Pins`.
- Produces: `CollectSources.Run(string buildDir, string pinsFile, string recipeDir, string patchesDir, string outDir, TextWriter log)`;
  CLI `libmpv-sources --build DIR --recipe DIR --out DIR [--pins FILE] [--patches build/libmpv]`.
  For every `library` package: git → `<name>-<commit12>.tar.gz` (superproject + each submodule at its recorded commit,
  under one top folder); URL → the downloaded archive, hash-checked against the pin. Also writes
  `recipe-<commit12>.tar.gz` (the recipe as built, i.e. after apply-pins and our patches), copies `pins.json` and our
  patches, and writes `SHA256SUMS` over everything. `toolchain` packages are skipped. Where shinchiro keeps clones and
  downloads in its build tree is the builder's to find; the test fixture models it.

- [ ] **Step 1: Write failing tests**: `Collect_GitPackageArchivedAtPinnedCommit` (a later commit exists on the branch;
  the archive has the pinned file content), `Collect_GitPackageIncludesSubmodules`, `Collect_TarballHashMismatchFails`,
  `Collect_MissingPackageInBuildFails`, `Collect_SkipsToolchain`, `Collect_WritesSha256Sums` (every file listed, hashes right).
- [ ] **Step 2: Run** → FAIL. **Step 3: Implement.** **Step 4: Run** → PASS.
- [ ] **Step 5: Commit** — `feat(build): libmpv-sources collects the exact source set of a build`.

### Task 5: The build script and the first (stock) local build

**Files:**
- Create: `build/libmpv/build.sh`, `build/libmpv/README.md` (one-time WSL setup + usage; moves into CONTRIBUTING in Task 13)
- Create: `build/libmpv/patches/` (empty now), `build/libmpv/pins.json` (generated)

**Interfaces:**
- `build.sh pin --work DIR` — clones the recipe at `MATINEE_RECIPE_COMMIT` (a variable at the top of the script: the
  commit of shinchiro's `20261120`-era master the builder picks), runs `libmpv-pin`, writes `build/libmpv/pins.json`.
- `build.sh build --work DIR --out DIR` — fresh or reused work dir; clones the recipe at `pins.json`'s commit, runs
  `libmpv-apply-pins`, applies `build/libmpv/patches/*.patch` in order, configures (`x86_64-w64-mingw32`, the recipe's
  documented toolchain choice, Ninja), builds the toolchain then `mpv`, copies `libmpv-2.dll` (+ the import lib and
  headers the dev archive has today) to `OUT/`, packs `OUT/libmpv-<yyyymmdd>-x86_64.7z` matching today's archive layout
  (`libmpv-2.dll` at the root, so `deps.json`'s `extract.path` stays `libmpv-2.dll`), runs `libmpv-sources` into `OUT/source/`.
- Refuses a `--work` under `/mnt/` with a message to use a Linux-side path (Review Focus 3).
- Exits non-zero on any step; `set -euo pipefail`.

- [ ] **Step 1: Owner step** — ask the owner to run `wsl --install Ubuntu-24.04` (admin) and finish the user setup.
  Then the README's setup (apt packages the recipe's README lists, plus `dotnet-sdk-10.0`, `p7zip-full`, `gitleaks`).
- [ ] **Step 2: Write `build.sh` and `build/libmpv/README.md`.**
- [ ] **Step 3: Run** `build.sh pin` in WSL → `pins.json` written, every package pinned; commit it.
- [ ] **Step 4: Run** `build.sh build --work ~/matinee-libmpv --out ~/matinee-libmpv/out` in the background (hours).
  Record wall time and DLL size in the deferred note.
- [ ] **Step 5: Check the stock build** — point `MATINEE_MPV_DIR` at the output (temporarily also set `MpvDllSha256`
  via `-p:MpvDllSha256=<hash>`) and run `dotnet test tests/Matinee.Mpv.Tests`. Expected: all pass, including
  `EveryBaselineEntryIsPresentOrDropped` with an empty `dropped.json` (newer revisions may add entries; none may vanish —
  if one does, add it to `dropped.json` with "removed upstream" and tell the owner).
- [ ] **Step 6: Commit** — `build(libmpv): build script and pins for our own libmpv`.

### Task 6: Slimming

**Files:**
- Create: `build/libmpv/keep-drop.md`, `build/libmpv/patches/0001-slim.patch`
- Modify: `build/libmpv/dropped.json`

**Interfaces:**
- Consumes: `build.sh build` (Task 5), the capability test (Task 1).
- `keep-drop.md`: one table row per recipe library — keep/drop, reason tied to Matinee's use (spec §2). Starting
  points: the spec's proposed drop list, and media-kit's `packages/ffmpeg.cmake` and `packages/mpv.cmake` in
  `media-kit/libmpv-win32-video-cmake` (read them first; GPL stays, all native decoders/demuxers/parsers stay — spec §2); anything that turns out to be a dependency of something kept stays, with
  that reason.
- The patch edits the recipe's `packages/ffmpeg.cmake`, `packages/mpv.cmake` (and `CMakeLists.txt` if needed):
  removes dependencies; configures FFmpeg as disable-all-then-whitelist (spec §2: every native decoder, demuxer and
  parser enabled; protocols, filters, hwaccels and external libraries whitelisted; encoders, muxers, programs and
  devices off except what mpv needs at runtime); drops the dropped libraries' `--enable-*`; turns off mpv's `lua`, `javascript`, `vapoursynth`, `dvdnav`, `libbluray`, `sdl2`,
  `rubberband` and the other dropped features. Keeps GPL configuration.

- [ ] **Step 1: Write `keep-drop.md` and the patch.** If the whitelist proves too fiddly, fall back to Celluloid's
  `--disable-encoders --disable-muxers --disable-programs` plus the library drops, and note it.
- [ ] **Step 2: Run `build.sh build`** reusing the work dir (only changed packages rebuild).
- [ ] **Step 3: Run the capability tests** against the slim DLL. For each missing entry: if it follows from a
  `keep-drop.md` drop, add it to `dropped.json` with that reason; otherwise fix the patch and rebuild.
  `MustHavesArePresent` must pass untouched.
- [ ] **Step 4: Run all `Matinee.Mpv.Tests` and `Matinee.App.Tests`** with the slim DLL → PASS.
- [ ] **Step 5: Smoke-play** the local `lib/media/test-1080p.mkv` in the app built against the slim DLL.
- [ ] **Step 6: Record** DLL size (before 116 MB), source set size, build time in the deferred note.
- [ ] **Step 7: Commit** — `build(libmpv): slim libmpv to what Matinee uses`.

---

## Phase 2 — Publishing the libmpv

### Task 7: Sources leave the package build; `libmpv-switch`

**Files:**
- Modify: `build/Matinee.Build/DepsManifest.cs` (`PlatformPin` gains `Sources`), `FetchDeps.cs`, `Publish.cs:42,103-107`,
  `Program.cs`, `.github/actions/setup/action.yml` (comments: no sources fetched)
- Create: `build/Matinee.Build/Libmpv/Switch.cs`
- Modify tests: `DepsManifestTests.cs`, `FetchDepsTests.cs`; create `tests/Matinee.Build.Tests/Libmpv/SwitchTests.cs`

**Interfaces:**
- `deps.json` platform entry becomes `{ "release", "archives": [...], "sources": { "manifest": "SHA256SUMS", "sha256": "<hash of SHA256SUMS>" } }`;
  `files` is removed for win-x64 (the type keeps `Files` for future use or drops it — builder's call).
- `fetch-deps --with-sources` downloads `SHA256SUMS`, checks its hash against `sources.sha256`, then downloads every
  file it lists into `lib/mpv/source/`, each hash-checked. Without the flag, no source is downloaded.
- `Publish.cs` no longer reads or requires `lib/mpv/source/`.
- `Switch.Run(string release, string archive, string sums, string depsFile, string csprojFile)`; CLI
  `libmpv-switch --release TAG --archive FILE --sums FILE`: writes the new release, archive name+hash, extracted DLL
  hash and `sources` into `deps.json`, and the DLL hash into `MpvDllSha256` in `Matinee.Mpv.csproj`.

- [ ] **Step 1: Failing tests**: `FetchDeps_NoSourcesByDefault`, `FetchDeps_WithSourcesChecksManifestThenFiles`,
  `FetchDeps_WithSourcesRejectsTamperedManifest`, `Switch_UpdatesManifestAndCsproj` (then
  `DepsManifestTests.ManifestDllHashMatchesCsprojPin` logic holds on the output), `Switch_RejectsArchiveWithoutDll`.
- [ ] **Step 2: Run → FAIL. Step 3: Implement. Step 4: Run all Build tests → PASS.**
- [ ] **Step 5: Run** `dotnet run --project build/Matinee.Build -- publish` on Windows with the current pin → package
  builds without `lib/mpv/source/` present (move it aside to prove it).
- [ ] **Step 6: Commit** — `build: package builds no longer need the libmpv source; libmpv-switch`.

### Task 8: The libmpv workflow

**Files:**
- Create: `.github/workflows/libmpv.yml`
- Modify: `ci.yml` only if actionlint needs nothing else (it lints all workflows already)

**Interfaces:**
- `workflow_dispatch` only, `ubuntu-latest`, `timeout-minutes: 360`. Steps: checkout; setup .NET (the composite
  action, `scope: libmpv`, no platform); apt setup from `build/libmpv/README.md` (one shared script
  `build/libmpv/setup-ubuntu.sh` used by both — create it here and point the README at it); `build.sh build`;
  create release `deps-libmpv-<yyyymmdd>` as a **pre-release** with the archive, `source/*` and `source/SHA256SUMS`
  (`gh release create`, `contents: write`); run `libmpv-switch`; push a branch `deps/libmpv-<yyyymmdd>` and open a PR
  (`pull-requests: write`) titled `build(deps): libmpv <yyyymmdd> built from pinned sources`.
- If the first run exceeds 6 hours, split: a toolchain job whose output is cached by the recipe commit + toolchain
  pins, and the library job. Measure first (Task 5's wall time on 16 threads × ~4 is a guide).

- [ ] **Step 1: Write the workflow and `setup-ubuntu.sh`.** **Step 2: actionlint passes** (`ci` job on the PR).
- [ ] **Step 3: Commit** — `ci: manual workflow that builds libmpv and publishes it with its source`.

### Task 9: Notices, then the CI build and the owner's playback check

**Files:**
- Modify: `THIRD-PARTY-NOTICES.md` (libmpv section), `src/Matinee.Mpv/Matinee.Mpv.csproj` (comment + error text: no
  shinchiro release), `build/Matinee.Build/ReleaseNotes.cs` only if the wording must change (it links the deps release)
- Modify: `docs/superpowers/notes/2026-11-20-public-release-prep-deferred.md` (playback matrix)

**Interfaces:**
- Notices: built by this repository from shinchiro's recipe at `<commit>` with our pins and patches; mpv and FFmpeg
  versions; "the libraries built in are listed in `pins.json` in the source release"; toolchain versions named, with
  the one-line reason its source isn't included (spec §1); source "offered from the same place" stays.

- [ ] **Step 1: Update notices and csproj text; commit** — `docs: libmpv notices for our own build`.
- [ ] **Step 2: Push the branch, open the PR** (code reaches main only through PRs). Ask the owner to merge it, or to
  allow running `libmpv.yml` from the branch (`gh workflow run libmpv.yml --ref feat/public-release-prep`, which
  creates a release: **ask first**).
- [ ] **Step 3: The workflow opens the `deps/libmpv-…` PR.** CI runs; `Matinee.Mpv.Tests` runs the capability test on
  Windows against the new DLL → PASS.
- [ ] **Step 4: Owner playback matrix** (write it into the deferred note first): HEVC 10-bit HDR (Sol Levante), H.264
  1080p ("Let You Down"), AV1, VP9; ASS (styled), PGS, SRT; TrueHD, DTS(-HD), E-AC-3 (Atmos); hardware decoding on
  (check d3d11va or nvdec is used in the log) and off; seek-bar previews incl. HDR tone-mapping; a long seek over
  HTTPS. Pass = same as with the shinchiro DLL. Suggest public sample files for formats the owner lacks.
- [ ] **Step 5: Owner merges** the deps PR after the matrix passes.

---

## Phase 3 — Repo, updater, docs

### Task 10: Repository hygiene

**Files:**
- Modify: `src/Matinee.App/Features/Login/LoginView.axaml:17` (placeholder `pi.tailnet.ts.net:8096` →
  `jellyfin.example.com:8096`), `tests/Matinee.App.Tests/{LoginViewModelTests,PerfProbeTests,SettingsViewModelTests,StartupTests,ViewSmokeTests}.cs`,
  `tests/Matinee.Core.Tests/AccountStoreTests.cs`, `tests/Matinee.Jellyfin.Tests/{JellyfinAuthenticatorTests,ServerAddressTests,ServerProbeTests}.cs`,
  `docs/superpowers/plans/2026-11-17-matinee-{browsing,foundation}.md`, and any other tracked file `git grep -nE "pi\.local|192\.168\.1\.10|tailnet"` finds.
- Modify: the deferred note.

- [ ] **Step 1: Replace** `pi.local` → `jellyfin.example.com`, `192.168.1.10` → `192.0.2.10` (documentation range),
  `pi.tailnet.ts.net` → `jellyfin.example.com`. Keep ports. Tests that parse addresses keep their meaning (e.g. an IP
  test stays an IP).
- [ ] **Step 2: Run** `git grep -nE "pi\.local|192\.168\.1\.10|tailnet"` → only this plan and the spec (which quote
  them as the thing replaced). Run `dotnet test` for App, Core, Jellyfin → PASS.
- [ ] **Step 3: Run gitleaks** in WSL over the full history and the tree (`gitleaks git` and `gitleaks dir`). Report
  every finding to the owner with a verdict; anything real is rotated by the owner and noted.
- [ ] **Step 4: Read tracked docs** (`docs/superpowers/**`, `spikes/**`, `CHANGELOG.md`) for personal details (names
  of the owner's media, setup, machine paths like `D:\mt`, `C:\tmp\signing-key.pem`); list them in the note for the
  owner. Don't delete docs.
- [ ] **Step 5: Confirm** `git ls-files lib artifacts` is empty and no `*.pem` other than `build/release-signing.pub.pem` is tracked.
- [ ] **Step 6: Commit** — `chore: neutral example addresses instead of the owner's home server`.

### Task 11: Updater triage (owner checkpoint)

**Files:**
- Modify: `docs/superpowers/notes/2026-11-20-self-updater-deferred.md`, `docs/superpowers/notes/2026-11-21-fixed-slot-previews-deferred.md`

- [ ] **Step 1: Ask the owner to run item 15's two remaining checks**; record results.
- [ ] **Step 2: Triage** every open item (self-updater 1, 4, 6–9, 11, 13–22, 24–54, 56–58, 60, 69, 71; previews'
  seven): **fix before public** (a stranger would hit it, or security/data loss) or **fine for public** (one-line
  reason). Write a proposed status line in each note.
- [ ] **Step 3: Owner approves** the triage. Stop here until they do.
- [ ] **Step 4: Commit** the approved triage — `docs: updater and preview items triaged for the public release`.
- [ ] **Step 5:** The approved "fix before public" items get their own plan and PR (separate branch from `main`),
  written then; record that in the deferred note.

### Task 12: Relicense Matinee to GPL-3.0-or-later

**Files:**
- Modify: `LICENSE` (replace the MIT text with the contents of `COPYING.GPL.txt`); Delete: `COPYING.GPL.txt`
- Modify: `build/Matinee.Build/Publish.cs:60` (shipped files: drop `COPYING.GPL.txt`), `THIRD-PARTY-NOTICES.md:3,8,32,35`,
  `README.md:122,233`, any test that names `COPYING.GPL.txt` or MIT (`git grep -n "COPYING.GPL\|MIT License" -- tests build src`)

- [ ] **Step 1: Failing test** in `tests/Matinee.Build.Tests` (e.g. `LicenseTests.LicenseIsGpl3`): `LICENSE` starts
  with `GNU GENERAL PUBLIC LICENSE` / `Version 3, 29 June 2007`, and `COPYING.GPL.txt` doesn't exist. Run → FAIL.
- [ ] **Step 2: Swap the files** (`git mv COPYING.GPL.txt LICENSE` after removing the old `LICENSE`). Run → PASS.
- [ ] **Step 3: Update** Publish.cs's list, the notices (own code GPL-3.0-or-later; libmpv row's licence text is
  `LICENSE`; drop the "stays MIT" lines), README lines 122 and 233 (GPL-3.0-or-later, copyright line for the owner).
- [ ] **Step 4: Run** `git grep -nE "COPYING\.GPL|own (source )?code stays|MIT License\]"` → only the old plans/specs
  (history, left as is). Run Build tests; on Windows run `publish` → package has `LICENSE`, no `COPYING.GPL.txt`.
- [ ] **Step 5 (optional, builder's call): SPDX headers** `// SPDX-License-Identifier: GPL-3.0-or-later` on every
  `src/**/*.cs`, in one separate commit.
- [ ] **Step 6: Commit** — `chore: relicense Matinee under GPL-3.0-or-later`.

### Task 13: README for strangers and CONTRIBUTING

**Files:**
- Modify: `README.md`; Create: `CONTRIBUTING.md`, `docs/screenshots/` (placeholder list only)
- Modify: `build/Matinee.Build/Publish.cs` only if README moves break the package (it ships `README.md`; keep it)

- [ ] **Step 1: README** in this order: what Matinee is (Windows desktop client for Jellyfin, built on mpv) and who
  it's for; screenshots (placeholders + the list of screens the owner takes: home, show page, player with controls,
  seek-bar preview, settings); features; requirements (Windows 10/11 x64, Jellyfin 10.10+); install (setup or zip)
  with SmartScreen's "More info → Run anyway" and why (unsigned hobby project); updates (as today); uninstall;
  privacy; log location and what to check before attaching it; known limits (Windows only; Linux later; no macOS
  planned); licence (GPL-3.0-or-later, Task 12). Keep the current install/update text where it's still right.
- [ ] **Step 2: CONTRIBUTING.md**: the PR policy first ("open an issue and agree the change before a pull request");
  then build and run, packaging, measuring, libmpv (from `build/libmpv/README.md`, which then links here), CI and
  releases, project layout — moved from the README.
- [ ] **Step 3: Check links** (`git grep -n "README.md#"` and relative links resolve). Run `dotnet run --project
  build/Matinee.Build -- publish` → package still has `README.md`.
- [ ] **Step 4: Commit** — `docs: README for users, CONTRIBUTING for builders`.

### Task 14: Channels

**Files:**
- Create: `.github/ISSUE_TEMPLATE/bug_report.yml`, `feature_request.yml`, `config.yml`, `.github/pull_request_template.md`, `SECURITY.md`

- [ ] **Step 1: Bug form** fields: Matinee version (Settings → About), Windows version, Jellyfin server version, what
  happened, steps, expected; the log (`%LOCALAPPDATA%\Matinee\logs\matinee.log`) with the README's privacy warning.
  Feature form: the problem, the idea. `config.yml`: `blank_issues_enabled: false`.
- [ ] **Step 2: PR template**: "Linked issue (required): #", what changed, how it was tested.
- [ ] **Step 3: SECURITY.md**: report through GitHub's private vulnerability reporting (no email); in scope: the
  updater and its signature/hash checks, the setup exe, token handling and storage (DPAPI), the log's redaction;
  supported versions: the latest release.
- [ ] **Step 4: actionlint/CI green**; commit — `docs: issue forms, PR template and security policy`.

### Task 15: Deferred note and the owner's go-public checklist

**Files:**
- Create/complete: `docs/superpowers/notes/2026-11-20-public-release-prep-deferred.md`

- [ ] **Step 1:** Status line; build measurements (Tasks 5–6); the playback matrix result; gitleaks and doc-read
  findings; anything not fixed, each with `file:line`, what a user would notice, fix idea.
- [ ] **Step 2: Go-public checklist** for the owner, in order: (1) the deps PR is merged and a release built from it
  exists; (2) delete releases v0.4.1, v0.5.0, v0.6.0 and `deps-libmpv-20261111` (tags stay) — permanent; (3) make the
  repo public; (4) enable private vulnerability reporting; (5) consider branch protection and auto-merge (now free);
  (6) check "Allow GitHub Actions to create and approve pull requests"; (7) mark the first public release Latest;
  (8) revisit the Windows-runner rule (minutes are free now); (9) take the README screenshots.
- [ ] **Step 3: Commit** — `docs: public release prep — deferred note and go-public checklist`.
