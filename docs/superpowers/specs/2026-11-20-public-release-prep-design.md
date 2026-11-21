# Public release prep — design

> **Revision (2026-11-21, owner's decision): no libmpv build of our own.** Building shinchiro's recipe from pinned
> sources turned out to be far more work than it's worth for a hobby project (a day of fixing upstream packages before
> a single stock build finished). The owner chose to do what the other players surveyed do
> (`docs/superpowers/notes/2026-11-21-libmpv-packaging-survey.md`): ship shinchiro's prebuilt 20261111 DLL, mirrored
> as before, with notices that say honestly what source is available. Accepted risk: the exact source of the libraries
> shinchiro builds from branch heads can't be supplied (common practice; not legal advice). Goals 1 and 2 and Design
> sections 1, 2 and 4 are dropped; section 3 (the capability check) is kept as the gate for a future libmpv bump;
> section 9 (deleting the old releases) is no longer needed. Everything else stands.

Date: 2026-11-20. Status: owner's questions answered; awaiting the owner's approval of the whole doc.

## Intent

Matinee is going public eventually. This round makes the Windows build ready for strangers: a person with a Jellyfin
server and a Windows PC can find Matinee, understand what it is, install it, get updates, and report a problem without
asking the owner anything, and everything the licences entitle them to is in place.

The round ends with everything **ready**. The owner flips the repository to public and marks the first public release
Latest themselves, when they choose; neither is done by this work.

### How we got here (platform decisions, 2026-11-20)

The round started as "cross-platform builds". It was narrowed after a reality check:

- **No macOS port.** The owner uses Infuse (with a yearly Pro subscription) on all their Apple devices and is happy with
  it; a Mac build would serve nobody. Apple Developer ID signing ($99/year) was ruled out too, for a hobby project.
- **Windows is Matinee's niche** (Infuse doesn't exist there), so making it usable by strangers comes first.
- **Linux comes after this round**, as its own design: a `linux-x64` AppImage, video through mpv's render API inside
  Avalonia (one shared path, no overlay window), checked by the owner in a VM. What carries over from this round is the
  **pins and source-collection machinery**, not the recipe: shinchiro's recipe only cross-compiles for Windows and
  can't build a Linux `libmpv.so` (survey, 2026-11-21). The Linux design should weigh Flatpak first, or an AppImage
  built from a Flatpak-style pinned module list.

## Goals

1. **GPL compliance for libmpv**: the exact corresponding source of every library inside the shipped libmpv is published
   next to it, by construction rather than by bookkeeping.
2. **A smaller libmpv**, built with only what Matinee uses, so the download and the source set shrink.
3. **The repository is safe to make public**: no secrets, no personal traces the owner doesn't want published.
4. **The updater is ready to go live**: its open items are triaged and the ones that matter to strangers are fixed.
5. **A README for strangers**, with build/CI material moved to a contributor doc.
6. **Channels for people**: issue templates, a security policy, a stated pull-request policy.
7. **Matinee's own code relicensed from MIT to GPL-3.0-or-later** (owner's decision, 2026-11-21; see section 11).

## Non-goals

- Flipping the repository public, marking a release Latest, announcing, getting listed (Jellyfin client list,
  awesome-jellyfin), or a name/trademark check. All the owner's.
- Code signing (Authenticode). Releases stay unsigned; the README explains the SmartScreen prompt.
- macOS anything. Linux anything beyond keeping the libmpv build reusable.
- Changing the CI runner layout. Public repos get free Actions minutes (Windows included), which would relax the
  "Windows runners only where needed" rule; this round leaves the jobs as they are and records it as a later option.
- Rewriting git history.

## Anti-goals

- **A published libmpv whose source set doesn't match it.** The source must come out of the same run that built the DLL.
- **A format that disappears silently** from the slimmed libmpv. Every capability dropped must be a listed decision.
- **A public release built on the owner's PC.** Local builds are for trying things; what's published comes from a clean
  CI run of committed inputs.
- **A dependency on someone else's prebuilt libmpv for compliance** (the reason the current shinchiro DLL can't be
  shipped publicly as-is).

## Constraints

- .NET 10, Avalonia 12, `win-x64` only; the package is a self-contained folder plus the updater (see the self-updater
  spec, `docs/superpowers/specs/2026-11-20-self-updater-design.md`).
- libmpv today: shinchiro `mpv-winbuild-cmake` release `20261111`, pinned by SHA-256 in `build/deps.json` and
  `src/Matinee.Mpv/Matinee.Mpv.csproj`, fetched from the `deps-libmpv-20261111` release by `build/Matinee.Build`
  (`fetch-deps`). That release holds the DLL archive, mpv's source and the recipe, but **not** the other libraries'
  source: the recipe clones ~95 packages, at least 33 of them from a branch head (`GIT_TAG main`/`master`), so their
  built revisions are unknown. This is the gap Goal 1 closes.
- `THIRD-PARTY-NOTICES.md` already says the corresponding source "is offered from the same place" as the package
  (GPLv3 §6(d)); `ReleaseNotes.cs` appends a line to each release pointing at the deps release. Both stay true with the
  new deps release.
- CI on Linux unless Windows is needed (owner rule). The repo is private until the owner flips it: Linux minutes are
  limited (2,000/month), so the libmpv build runs in CI as rarely as possible.
- The owner's PC: 16 threads, 63 GB RAM, ample disk, WSL installed with no distribution yet, no Docker.
- Commits already use the owner's GitHub noreply address; no history rewrite is needed for privacy.
- Project rule (CLAUDE.md): anything found and not fixed goes into a committed note
  `docs/superpowers/notes/YYYY-MM-DD-public-release-prep-deferred.md`.

## Approaches considered (libmpv source)

| | Approach | Trade-off |
|---|---|---|
| **A (picked)** | **Build libmpv ourselves from pinned revisions**, with shinchiro's recipe, and publish every source archive the build used | Exact by construction; every bump is a re-run; the pins and source collection carry over to Linux. Costs a long, possibly fragile build and one manual playback retest of the new DLL. |
| B | Recover the revisions in the current `20261111` DLL from shinchiro's CI logs and mirror those sources | Cheapest if the logs exist (GitHub drops them after ~90 days) and name every commit; no retest. Every bump repeats the forensics; nothing for Linux. |
| C | Switch to another prebuilt Windows libmpv that publishes its revisions | Still a new DLL to retest, without A's control. Dropped. |

The owner picked **A, with slimming** (Goal 2) in this round, because both need the same retest. They asked that trial
builds run **locally** to save runner time; CI runs once, cleanly, to publish.

## Design

### 1. libmpv build

**Inputs, committed under `build/libmpv/`:**
- the shinchiro recipe at a fixed commit (referenced by commit, not vendored, unless vendoring turns out simpler — the
  builder's call);
- `pins` — every package the recipe fetches, resolved to an exact commit (git) or archive URL + SHA-256 (tarballs);
- a patch (or patches) applied on top of the recipe: pin every package to its entry in `pins`, and slim the build
  (below). The recipe is patched, not forked.
- `keep-drop.md` — the slimming list (below), human-readable, each entry with its reason.

**One build script** (bash), the only way libmpv is built, used the same way in WSL and in CI. Two modes:
- **pin**: resolve every package to its current revision and rewrite `pins`. Run when bumping libmpv.
- **build**: from `pins` only (no network resolution of branches), build `libmpv-2.dll`, then collect every source
  archive / git snapshot the build used, `pins`, the recipe commit and our patches into an output folder with a
  `SHA256SUMS`. A build that needed anything not in `pins` fails.

**Local trial builds (owner's PC):** Ubuntu 24.04 in WSL (`wsl --install Ubuntu-24.04`, the owner runs it: it needs
admin). The script's README section lists the one-time setup. The cross toolchain and unchanged packages stay built
between attempts, so iterating on the slimming patch only rebuilds what changed. The resulting DLL is used straight
from Windows for the capability check and playback checks.

**CI (once per libmpv version):** a manually started workflow on `ubuntu-latest` (cross-compiling; no Windows runner)
runs the script's build mode from a clean checkout, then:
1. creates a deps release `deps-libmpv-<yyyymmdd>` with the DLL archive, the sources, `pins` and `SHA256SUMS`;
2. opens a PR that points `build/deps.json` (new release, archive and DLL hashes, source files) and `MpvDllSha256` in
   `Matinee.Mpv.csproj` at it, and updates the libmpv section of `THIRD-PARTY-NOTICES.md` (versions, "built by this
   repository" instead of shinchiro's release).
The owner runs the playback checks on that PR's build, then merges. Release builds keep fetching from the deps release
exactly as today. If a run exceeds the runner's 6-hour limit, the builder may split it (toolchain cached separately);
measure first.

**Sources are not part of every build** (my call, after the builder check). The deps release holds them, but
`deps.json` no longer lists them under `files` for download: package builds, CI and developer machines fetch only the
DLL archive. `deps.json` records the deps release's source manifest (`SHA256SUMS` name and hash) instead, and
`Publish.cs` stops requiring source files in `lib/mpv/source/` (today it fails without them, `Publish.cs:42`,
`:103`–`:107`). The release note keeps pointing at the one deps release that holds the DLL and everything it was built
from. `fetch-deps` may get an opt-in flag to download the sources for someone who wants them locally.

**The toolchain** (my call; I'm not a lawyer, flag it if you disagree): the cross toolchain (GCC, binutils,
mingw-w64) is **pinned** like everything else, so builds are reproducible, but its source is **not published**. The
parts linked into the DLL are covered by their own exceptions or permissive licences (libgcc/libstdc++: GCC Runtime
Library Exception; mingw-w64 CRT and winpthreads: permissive), and GPLv3's "Corresponding Source" excludes
general-purpose tools used to build. The notices name the toolchain versions.

### 2. Slimming

What Matinee uses (from `src/Matinee.Mpv/MpvPlayer.cs`, `MpvFrameGrabber.cs`, `IVideoSurface.cs`):
- playback over HTTP(S): mpv's curl stream and FFmpeg's own HTTP (`lavf://` in the preview grabber), so curl, a TLS
  library and FFmpeg's network protocols stay;
- `vo=gpu-next` with `gpu-api=d3d11` (libplacebo, shaderc/glslang/SPIRV-Cross or whatever gpu-next on D3D11 needs);
- `hwdec=auto-safe` (d3d11va, nvdec: nvcodec headers stay; Intel QSV/libvpl and AMF are not in auto-safe and go);
- subtitles (libass, freetype, fribidi, harfbuzz, fontconfig/DirectWrite path, libunibreak), all decoders FFmpeg has
  natively plus dav1d for AV1;
- audio: decoders and the WASAPI output; volume, delay, track switching;
- the preview tone-map filter `lavfi=[scale,zscale,format,tonemap]` (`MpvFrameGrabber.ToneMapFilter`): zimg stays;
- `screenshot-raw` / `vo=libmpv` frame grabbing (no encoder involved; JPEGs are made by SkiaSharp in the app).
- Turned off explicitly: scripts (`load-scripts=no`), OSC, ytdl, config files.

Proposed drops (the starting point for `keep-drop.md`; the builder refines it, each line with a reason):
all encoders and encoder libraries (x264, x265, SVT-AV1, rav1e, aom, libvpx, lame, opus-tools/libopusenc, xvid, …);
Lua/LuaJIT and mujs (scripts are off); VapourSynth, AviSynth; the MEGA SDK and its crypto deps; libssh, SRT;
SDL2; libdvdnav/libdvdread/libdvdcss, libbluray/libudfread; libopenmpt, libmodplug, game-music-emu; libzvbi,
libaribcaption; libvpl/libmfx, AMF headers; libcaca/libsixel; libjxl and image-only extras; rubberband (no speed
control in Matinee). Anything that turns out to be a dependency of something kept stays, with that reason.

FFmpeg is configured the way media-kit's fork of the same recipe does it
(`media-kit/libmpv-win32-video-cmake`, `packages/ffmpeg.cmake`, a worked example that came out about 3× smaller):
disable everything, then whitelist. Unlike media-kit, Matinee stays GPL and keeps **every native decoder, demuxer and
parser** (Matinee plays whatever a library holds, and those are in-tree code, so small); the whitelist covers
protocols, filters, hwaccels and external libraries, and encoders, muxers, programs and devices stay off except what
mpv itself needs at runtime (the builder finds out which; screenshot paths aren't used). Protocols include curl's
HTTP(S), TLS and HLS; filters include `scale`, `zscale`, `format`, `tonemap`. If the owner later wants a decoder
whitelist too, the capability test makes every dropped decoder an explicit entry. Celluloid's flags
(`--disable-encoders --disable-muxers --disable-programs`) are the minimum fallback if the whitelist proves too
fiddly. mpv is built with the matching features off (`lua`, `javascript`,
`vapoursynth`, `dvdnav`, `libbluray`, `sdl2`, `rubberband`, …).

**Licence:** stays GPL-3.0-or-later (mpv and FFmpeg in GPL configuration as today). Moving to LGPL is out of scope.

### 3. Capability check (the safety net)

A test in the build tool (`Matinee.Build`, so it runs on Linux too where possible — but it loads a Windows DLL, so it
runs on Windows; the builder decides whether it's a `Matinee.Build` command run by the owner, a Windows CI step, or a
`Matinee.Mpv.Tests` test) loads a libmpv and reads its lists: `decoder-list`, `demuxer-lavf-list`, `protocol-list`,
the lavfi filter list (or `vf=help`-equivalent), and `hwdec-interop`/`hwdec` availability. It compares them with a
committed **baseline** taken from the current shinchiro DLL:
- anything missing from the new DLL must be listed in `keep-drop.md` (or a machine-readable companion), otherwise the
  check fails;
- the check also asserts a short **must-have** list regardless of the baseline: h264, hevc, av1 (dav1d), vp9, mpeg2,
  vc1; aac, ac3, eac3, truehd, dts, flac, opus, vorbis, mp3, pcm; ass, ssa, subrip, webvtt, hdmv_pgs, dvd_subtitle,
  dvb_subtitle, mov_text; matroska, mov/mp4, mpegts, avi, webm; http, https, tls; the `zscale` and `tonemap` filters;
  d3d11va and nvdec hwdec.

It runs once for the trial DLL and again in the PR that switches the pin.

### 4. Manual playback check (owner)

A short matrix written into the deferred note: HEVC 10-bit HDR (Sol Levante), H.264 1080p ("Let You Down"), AV1, VP9;
ASS (styled), PGS, SRT subtitles; TrueHD, DTS(-HD), E-AC-3 (Atmos) audio; hardware decoding on and off; seek-bar
previews incl. HDR tone-mapping; a long seek over HTTPS. Pass = same as with the current DLL. The builder may suggest
public sample files for formats the owner has no media for.

### 5. Repository hygiene

- Run a secrets scanner (e.g. gitleaks, run once locally or in a throwaway CI job; not a new repo dependency) over the
  full history and the working tree. Findings go to the owner; anything real is rotated and noted. A quick scan found
  nothing beyond test values (`abc123`, `"secret"`).
- Replace the owner's home-server traces in tracked files with neutral examples: `pi.local`, `192.168.1.10:8096`,
  `pi.tailnet.ts.net` (docs, tests, specs, plans, notes). Normal commit; history keeps them (owner accepted: harmless).
- Read the tracked docs (`docs/superpowers/**`, spikes) for anything else personal and list it for the owner to decide;
  don't delete docs on our own.
- Check that `lib/`, `artifacts/` and test media stay untracked (they are git-ignored today).
- The release signing private key never enters the repo (it lives in the `RELEASE_SIGNING_KEY` secret and offline).

### 6. Updater ready to go live

- Close item 15's two remaining checks in `docs/superpowers/notes/2026-11-20-self-updater-deferred.md` (owner runs them).
- Triage every open item in that note (1, 4, 6–9, 11, 13–22, 24–54, 56–58, 60, 69, 71): mark each **fix before public**
  (a stranger would hit it, or it's a security/data-loss concern) or **fine for public** (with a one-line reason).
  The builder proposes the triage; **the owner approves it before any fix starts** (a checkpoint in the plan), so the
  round's size is the owner's call. Fix the approved group in this round, in its own PR, separate from the libmpv
  work. The triage result is written into that note's status line.
- Same triage for `docs/superpowers/notes/2026-11-21-fixed-slot-previews-deferred.md` (seven open minors).
- No change to how the first public release is made: release-please as today; the owner marks it Latest. 0.6.0 users
  update by hand once (already in the README).

### 7. README for strangers, CONTRIBUTING

README order: what Matinee is (one paragraph: a Windows desktop client for Jellyfin built on mpv) and who it's for;
screenshots (the owner takes them; the builder leaves placeholders and a list of which screens); features; requirements
(Windows 10/11 x64, Jellyfin 10.10+); install (setup exe or zip) including the SmartScreen step ("More info → Run
anyway") and why it appears (unsigned hobby project); updates; uninstall; privacy; where the log is and what to check
before attaching it; known limits (Windows only, no Linux yet, no macOS planned); licence.
Everything about building, measuring, libmpv building, CI and releases moves to `CONTRIBUTING.md`, which also states
the pull-request policy (below).

### 8. Channels

- `.github/ISSUE_TEMPLATE/`: bug report (Matinee version, Windows version, Jellyfin server version, what happened,
  steps, the log with the privacy warning from the README), feature request; `config.yml` turning off blank issues.
- `SECURITY.md`: report privately through GitHub's private vulnerability reporting (the owner enables it when they flip
  the repo; listed in the owner's checklist); what's in scope (the updater and its signature checks, token handling,
  the setup exe); no email address published.
- Pull-request policy (owner's decision): **pull requests only after an issue is agreed.** Stated in `CONTRIBUTING.md`
  and in the issue templates' `config.yml`; the PR template (if any) asks for the issue link.

### 9. Existing releases (owner's decision)

v0.4.1, v0.5.0, v0.6.0 and the `deps-libmpv-20261111` pre-release all ship or point to the shinchiro DLL, whose full
source can't be supplied. They are **deleted before the repo goes public**; their git tags stay (release-please finds
its last release by tag). The first public release, built with our libmpv, is the baseline: 0.6.0 users update to it
by hand once (the README already says so). Order matters: the capability check's baseline lists are captured from the
shinchiro DLL and committed **before** `deps-libmpv-20261111` is deleted, and the deletion happens only after `deps.json`
points at the new deps release. Deleting releases is permanent, so it's done with the owner's confirmation at that
moment (or by the owner), as a step of the go-public checklist.

### 10. Owner's go-public checklist

A short list in the deferred note (or a `docs/` page) of what the owner does when they flip: delete the old releases
(section 9), make the repo public,
enable private vulnerability reporting, consider branch protection now that it's free, check the release workflow's
"Allow GitHub Actions to create and approve pull requests", mark the release Latest, revisit the Windows-runner rule.


### 11. Relicensing to GPL-3.0-or-later (owner's decision, 2026-11-21)

The owner decided, in a side session, to relicense Matinee's own code from MIT to **GPL-3.0-or-later** in this round.
In their words: "I would be annoyed by someone taking this and selling it." They are the sole copyright holder today
(every commit is theirs, apart from release-please's generated version bumps), so it's simplest before going public.
It doesn't change the libmpv work. Releases already given out under MIT stay MIT for whoever has them (and are deleted
anyway, section 9).

- `LICENSE` holds the GPL-3.0 text, the single licence file; `COPYING.GPL.txt` goes, and every reference to it points
  at `LICENSE` (THIRD-PARTY-NOTICES' libmpv row and section, `Publish.cs`'s shipped-files list, README).
- `THIRD-PARTY-NOTICES.md`: Matinee's own code is GPL-3.0-or-later; drop "stays available under the MIT License on its
  own" and "the package as a whole is distributed under the GPL" becomes simply true of everything.
- README licence section: GPL-3.0-or-later, with a copyright line for the owner.
- Tests that check the shipped files or licence text follow.
- SPDX headers (`// SPDX-License-Identifier: GPL-3.0-or-later`) in our source files: the builder's call; if added, all
  at once in one commit.

The survey behind these choices: `docs/superpowers/notes/2026-11-21-libmpv-packaging-survey.md` (12 projects; none
on Windows publishes its libmpv source; distribution-style builds such as Flatpak and MSYS2 are the proven way to get
exact sources; pinned MSYS2 packages are the fallback if our build proves too fragile, at the cost of slimming and a
single DLL).

## Left to the builder

- Vendor the shinchiro recipe or reference it by commit; the patch format; how `pins` is written and read.
- Exactly which libraries can go, within the anti-goals (the proposed list is a starting point).
- Where the capability check lives and how it reads the lists from libmpv.
- Whether the CI build needs splitting for time; build caching.
- Which secrets scanner, and how it's run.
- The wording of the README, CONTRIBUTING, SECURITY and templates.
