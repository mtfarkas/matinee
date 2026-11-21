# libmpv packaging survey: how other projects build, pin and ship libmpv

**Status:** research only, done 2026-11-21. Nothing in it is implemented. Open follow-ups are listed at the end
(section "Open items").

Question from the owner: before carrying out the public-release prep plan
(`docs/superpowers/plans/2026-11-20-public-release-prep.md`, design
`docs/superpowers/specs/2026-11-20-public-release-prep-design.md`), how do other projects that embed libmpv get, pin
and ship it, and is there a simpler or better-proven path than "own pinned build of shinchiro's recipe, slimmed, with
every source archive published"?

Method: read build scripts, CI workflows and packaging manifests through the GitHub API (default branches as of
2026-11-21), plus release asset listings. "Unverified" marks anything not seen in a file.

## Comparison

| Project | Platforms shipped | Where libmpv comes from | Pinning | GPL corresponding source | Slimming | CI |
|---|---|---|---|---|---|---|
| **jellyfin-desktop** (Windows) | Win x64 | shinchiro prebuilt `mpv-dev-x86_64-v3-…7z` **plus** a non-AVX2 fallback DLL, downloaded from SourceForge | version string `20261108-git-55d3feb45c` in workflow + `common.bat`; **no hash** | none visible (no notice, no source link) | none (full shinchiro GPL build) | `windows-latest`, MSVC + Qt |
| jellyfin-desktop (macOS) | macOS arm64 | Homebrew `mpv` | unpinned (`brew install mpv`) | none visible | none | `macos-*` |
| jellyfin-desktop (AppImage) | Linux x64 | Arch Linux `mpv` package; whole `/usr/lib` copied into the AppDir | unpinned (`archlinux:latest`, `pacman -Syu`) | none visible | none; AppImage zip is **405 MB** | Docker on Linux |
| jellyfin-desktop (Flathub) | Linux | built from source as Flatpak modules (mpv 0.42.0 tarball, libplacebo, libass, luajit, uchardet…); FFmpeg from the KDE runtime | every source: tarball + SHA-256 or git tag + commit | Flathub's model (sources are in the manifest; see Linux notes) | minor (`-Dalsa=disabled`) | Flathub buildbot |
| jellyfin-media-player (≤ v1.12) | Win x64/x86, macOS, Linux | same as above: shinchiro from SourceForge (`20240304-git-9ac791c`), Homebrew, distro | version string, no hash | none visible | none | GitHub Actions |
| **mpv.net** | Win x64/ARM64 | shinchiro **latest** release, fetched by a maintainer script | **unpinned** (`releases/latest`) | none visible | none | no CI (workflow folder renamed "currently flawed"); manual release script |
| **media-kit** (Flutter) | Win, Linux, Android, Apple | **own fork of shinchiro's recipe** (`libmpv-win32-video-cmake`), LGPL, heavily slimmed; app downloads the 7z with an MD5 | mpv `v0.39.0`, FFmpeg branch `release/7.1`; ~27 of 97 packages on `main`/`master`/`dev`, ~11 with URL hashes, the rest repo HEAD | none visible (LGPL build, no source archives) | **yes**: `--disable-gpl`, all decoders/demuxers/encoders/muxers off then a whitelist; `-Dgpl=false`, no Lua; dev 7z **11.6 MB** vs shinchiro's **31.8 MB** | `ubuntu-latest`, cross-compile, manual `workflow_dispatch`; last release 2024-10-21 (stale) |
| **Haruna** (KDE) | Linux (Flathub, distros), Windows | **KDE Craft** blueprints: mpv, FFmpeg, libass, libplacebo… each built from a release tarball | each target: version + **SHA-256** in the blueprint | not seen in the blueprints (unverified what KDE's Windows CDN publishes) | small (`-Drubberband=disabled`); FFmpeg GPL with x264/x265, **`--enable-nonfree`** | KDE CI, mingw ("GCCLike") on Windows |
| **mpc-qt** (Windows) | Win x64/ARM64 | **MSYS2** `mingw-w64-ucrt-x86_64-mpv` package; release script copies `libmpv-2.dll` and every ucrt64 DLL `ntldd` finds | unpinned (whatever MSYS2 has that day) | MSYS2 publishes a signed `*.src.tar.zst` for every package; mpc-qt itself doesn't link them (unverified elsewhere) | none (MSYS2's full builds) | `windows-2025` + msys2/setup-msys2 |
| mpc-qt (AppImage) | Linux | Arch `mpv` + pkgforge "debloated" `ffmpeg-mini` etc., packed with sharun | unpinned (Arch rolling) | none visible | debloated packages | `ubuntu-latest` + Arch container |
| **Celluloid** (Flathub) | Linux | Flatpak modules: mpv 0.42.0, **own FFmpeg 9.1**, libass, libplacebo, mujs, rubberband… | tarball + SHA-256 / tag + commit | Flathub's model | FFmpeg `--disable-encoders --disable-muxers --disable-programs`, PNG/JXL encoders re-enabled for screenshots | Flathub buildbot |
| **Delfin** (Jellyfin, Flathub) | Linux | Flatpak module mpv 0.41.0 + small deps; FFmpeg from GNOME runtime | tarball + SHA-256 / tag | Flathub's model | `-Dcplayer=false` | Flathub buildbot |
| **IINA** | macOS | prebuilt dylibs downloaded from `iina.io/dylibs/universal` | **no hash**, no version in the script | none visible | unknown | `macos` runners |
| **MPVKit** | iOS/macOS/tvOS | own per-library build repos (`mpvkit/libass-build`, `libplacebo-build`…), each a GitHub release by version, combined into xcframeworks | versions in `main.swift`; SPM binary targets carry checksums (unverified for each) | none visible; ships **LGPL** and **GPL** variants | LGPL default | GitHub Actions on macOS |
| **Stremio shell-ng** | Windows | `libmpv-2.dll` / FFmpeg DLLs **committed into the repo** (`mpv-x64/`, `bin/`) | the git blob is the pin; provenance not stated | none visible | unknown | GitHub Actions (Windows) |
| Plex HTPC | Win/macOS/Linux | closed source; licence page lists mpv (GPL-2.0+) and FFmpeg (LGPL) | unverified | unverified (a forum thread says Plex publishes its transcoder's FFmpeg source; nothing found for HTPC) | unverified | unverified |
| shinchiro forks (zhongfly, Andarwinux) | Windows (builders, not apps) | shinchiro recipe, nightly from HEAD | release notes name the mpv commit and link the Actions run; `sha256.txt` of the **outputs** | none | zhongfly also publishes **`mpv-dev-lgpl-*`** variants | `ubuntu-latest` |

Not reached: `HanumanInstitute.LibMpv` / Mpv.NET (repo paths I tried were 404); SMPlayer's Windows mpv
(`smplayer-dev/mpv-build` has CI but I didn't read its pins). Both unverified.

## Per project

### jellyfin-desktop (and jellyfin-media-player before it)
Files read:
- https://github.com/jellyfin/jellyfin-desktop/blob/master/.github/workflows/build-windows.yml — `MPV_VERSION: "20261108-git-55d3feb45c"`; `curl -L https://sourceforge.net/projects/mpv-player-windows/files/libmpv/mpv-dev-${mpv_arch}-${MPV_VERSION}.7z/download`, for `x86_64-v3` and an `x86_64` fallback; `gendef` + `lib /def` to make an MSVC import lib. No checksum.
- https://github.com/jellyfin/jellyfin-desktop/blob/master/dev/windows/setup.bat and `dev/windows/common.bat` — same download for local dev, "Keep in sync" by hand.
- https://github.com/jellyfin/jellyfin-desktop/blob/master/bundle/win/JellyfinDesktop.iss.in — comment: AVX2 detection for libmpv handled at runtime via delay-load (picks between the two DLLs).
- https://github.com/jellyfin/jellyfin-desktop/blob/master/.github/workflows/build-macos.yml — `brew install mpv`; comment that the Intel runner was dropped because building mpv from Homebrew source hit the timeout.
- https://github.com/jellyfin/jellyfin-desktop/blob/master/dev/appimage/Dockerfile — `FROM archlinux:latest`, `pacman -S mpv …`, copies all of `/usr/lib` (glibc included, "junest-style"), strips GL/DRI so the host's drivers are used, patchelf for absolute `DT_NEEDED`. Release asset `…linux-appimage-x86_64.zip` is 405 MB.
- https://github.com/flathub/org.jellyfin.JellyfinDesktop/blob/master/org.jellyfin.JellyfinDesktop.yml — libmpv as a Flatpak module from `mpv-player/mpv/archive/refs/tags/v0.42.0.tar.gz` + SHA-256, dependencies pinned the same way, `x-checker-data` to propose bumps.
- JMP era: `.github/workflows/main.yml` at tag `v1.12.0` — the same SourceForge shinchiro download (`20240304-git-9ac791c`), x64 and i686.

Takeaway: the closest project to Matinee does exactly what Matinee does today (shinchiro prebuilt), with weaker pinning
(no hash) and no visible handling of the DLL's corresponding source. It is not a model for compliance.

### mpv.net
- https://github.com/mpvnet-player/mpv.net/blob/main/src/Tools/update-mpv.ps1 — queries `api.github.com/repos/shinchiro/mpv-winbuild-cmake/releases/latest`, copies `libmpv-2.dll` into the source tree.
- https://github.com/mpvnet-player/mpv.net/blob/main/src/Tools/release-mpv.net.ps1 — packs `libmpv-2.dll` into the portable zip and Inno setup; nothing about sources.
- CI: `.github/__workflows__ currently flawed/build.yml` (disabled).

Takeaway: the other big .NET Windows libmpv app is less strict than Matinee is today.

### media-kit
- https://github.com/media-kit/libmpv-win32-video-cmake (fork of shinchiro; the older `libmpv-win32-video-build` is archived). `packages/mpv.cmake`: `GIT_TAG v0.39.0`, `-Dgpl=false`, `-Dlua=disabled`. `packages/ffmpeg.cmake`: `GIT_TAG release/7.1`, `--disable-gpl --disable-nonfree --enable-version3 --enable-small`, `--disable-{muxers,decoders,encoders,demuxers,parsers,protocols,filters}` then an explicit `--enable-decoder=…`/`--enable-demuxer=…` list (h264/hevc/av1/vp9/mpeg2/…, aac/ac3/eac3/flac/opus/…, ass/srt/webvtt/dvdsub/…; demuxers mov, mpegts, hls, flv, …), d3d11va/dxva2/nvdec/cuvid/amf enabled.
- `.github/workflows/mpv_clang.yml`: `runs-on: ubuntu-latest`, manual `github_release` input — same shape as Matinee's planned workflow.
- https://github.com/media-kit/media-kit/blob/main/libs/windows/media_kit_libs_windows_video/windows/CMakeLists.txt — downloads `mpv-dev-x86_64-20241021-git-0f78584.7z` from that fork's release, checks **MD5**.
- Release `20241021`: `mpv-dev-x86_64-…7z` 11.6 MB (shinchiro `20261111` dev 7z: 31.8 MB).
- Pin census of the 97 `packages/*.cmake`: 2 real tags (mpv, xz), 1 branch tag for FFmpeg, ~25 `main`/`master`/`dev`/`develop`, 11 `URL_HASH`, the rest no `GIT_TAG` at all (repo default branch). **Not reproducible.**

Takeaway: proves the slimmed shinchiro-fork-on-ubuntu-latest approach works and shrinks the DLL about 3×; does not
pin or publish sources, and went stale in 2024 (maintaining a fork of a moving recipe is real work).

### Haruna (KDE Craft)
- https://github.com/KDE/craft-blueprints-kde/blob/master/libs/mpv/mpv.py — `targets[ver] = …/mpv/archive/refs/tags/v{ver}.tar.gz`, `targetDigests` SHA-256, `-Drubberband=disabled -Dlibmpv=true`, Lua on.
- https://github.com/KDE/craft-blueprints-kde/blob/master/libs/ffmpeg/ffmpeg.py — FFmpeg release tarballs with SHA-256; `--enable-gpl --enable-version3 --enable-nonfree --enable-openssl`, x264/x265 when available, nvdec/amf/dxva2. (`--enable-nonfree` makes FFmpeg's own configure call the result non-redistributable; noted, not Matinee's problem.)
- https://github.com/KDE/craft-blueprints-kde/blob/master/kde/kdemultimedia/haruna/haruna.py — compiler `GCCLike` (mingw) on Windows.

Takeaway: a whole package manager with pinned, hashed release tarballs per library — the same idea as Matinee's
`pins`, maintained by KDE. Using Craft itself would mean adopting Python blueprints, shared DLLs and Craft's toolchain
for a .NET app: not a fit. Whether KDE publishes source archives next to Haruna's Windows builds: unverified.

### mpc-qt
- https://github.com/mpc-qt/mpc-qt/blob/master/.github/workflows/windows-x64_build.yml — `msys2/setup-msys2`, `msystem: ucrt64`, installs `mingw-w64-ucrt-x86_64-mpv`.
- https://github.com/mpc-qt/mpc-qt/blob/master/scripts/make-release-msys2.sh — `ntldd -R` the exe, copy every DLL from `/ucrt64/bin`, then `cp $MINGW_BINDIR/libmpv-2.dll`.
- https://github.com/mpc-qt/mpc-qt/blob/master/.github/workflows/appimage.yml — Arch container, `pacman -S mpv`, pkgforge `get-debloated-pkgs.sh … ffmpeg-mini`, sharun to pack.
- MSYS2 side: https://github.com/msys2/MINGW-packages/blob/master/mingw-w64-mpv/PKGBUILD (`pkgver=0.42.0`, tarball SHA-256, `-Dlibmpv=true`, dvdnav/cdda/javascript on); `https://repo.msys2.org/mingw/sources/` lists `mingw-w64-mpv-0.42.0-2.src.tar.zst` (+ `.sig`) and `mingw-w64-ffmpeg-9.1-1.src.tar.zst`.

Takeaway: the one **well-proven Windows path where a third party publishes exact source for every binary** (MSYS2's
signed source packages). mpc-qt doesn't pin it, but it could be pinned (see below).

### Celluloid and Delfin (Flathub)
- https://github.com/flathub/io.github.celluloid_player.Celluloid/blob/master/io.github.celluloid_player.Celluloid.yaml — mpv 0.42.0 + own FFmpeg 9.1 (`--disable-encoders --disable-muxers --disable-programs --enable-encoder=png --enable-encoder=libjxl`), libass, libplacebo (tag + commit), mujs, rubberband; all with SHA-256 or commit.
- https://github.com/flathub/cafe.avery.Delfin/blob/master/cafe.avery.Delfin.yaml — mpv 0.41.0 (`-Dcplayer=false -Dlibmpv=true`), FFmpeg from `org.gnome.Platform`.

Takeaway: for Linux, a Flatpak manifest **is** the pinned source set. Flathub publishes a `<app-id>.Sources` extension
built with `flatpak-builder --bundle-sources` (from my knowledge of Flathub; not checked in this session — unverified).

### IINA
- https://github.com/iina/iina/blob/develop/other/download_libs.sh — `DYLIBS_DOWNLOAD_PATH="https://iina.io/dylibs/${ARCH}"`; no version or hash in the script. macOS only; not a model.

### MPVKit
- https://github.com/mpvkit/MPVKit/blob/main/Sources/BuildScripts/XCFrameworkBuild/main.swift — per-library `version` and release URL (`github.com/mpvkit/libass-build/releases/download/0.17.5/…`); README offers LGPL (default) and `-GPL` products. Apple only; useful only as "one repo per dependency, versioned releases" — heavier than Matinee needs.

### Stremio shell-ng
- https://github.com/Stremio/stremio-shell-ng — `mpv-x64/`, `mpv-arm64/libmpv-2.dll` and `bin/av*-58.dll` committed; `setup/Stremio.iss` ships them; README: mpv renders straight into the window (d3d11). Provenance not stated. Not a model.

### Plex HTPC
- Search only: Plex's licence page lists mpv and FFmpeg; no HTPC source download found. Unverified.

## What this means for Matinee

**1. No surveyed Windows app does what the plan does, and none does something better.** Every Windows shipper
looked at (jellyfin-desktop, mpv.net, media-kit, Stremio, IINA on macOS) uses a prebuilt libmpv — mostly shinchiro's —
with weaker pinning than Matinee already has and no visible corresponding source. "Everyone ships shinchiro" is
common practice, not a proven-compliant practice. Matinee's plan (pinned build + published source set from the same
run) is stricter than all of them.

**2. The two proven ways to get exact source for every library are distribution-style builds**, where a package
manager pins and archives sources as a by-product:
- **Flatpak** (Celluloid, Delfin, Jellyfin Desktop on Flathub): tarball + SHA-256 / tag + commit per module.
- **MSYS2** (mpc-qt on Windows) and KDE Craft (Haruna): versioned packages with hashed sources; MSYS2 also publishes
  signed source packages.

**3. The one genuinely cheaper alternative for Windows: pinned MSYS2 packages.** Instead of building, pin a set of
MSYS2 ucrt64 package files (name + version + SHA-256, the way `deps.json` pins today), copy `libmpv-2.dll` and its
`ntldd` closure, and mirror each package's `.src.tar.zst` into the deps release. What it would cost / lose:
- **No slimming** (Goal 2 dropped): MSYS2's FFmpeg is a full GPL build with x264/x265/aom/svt-av1 etc., so the closure
  is dozens of DLLs and probably bigger than today's 116 MB DLL (size unverified — would need a trial).
- **Many DLLs instead of one**: `Publish.cs`, `deps.json`, the updater's file list and THIRD-PARTY-NOTICES all grow;
  DLL search-path care for P/Invoke loading.
- **Old versions vanish**: MSYS2 is rolling; mirroring the binaries and sources into our release fixes that, but every
  bump is "re-resolve the whole closure".
- **Toolchain sources**: MSYS2's GCC runtime DLLs (libgcc/libstdc++/winpthreads) would be shipped as separate files —
  covered by the GCC Runtime Library Exception, but more to list.
- **No Linux reuse.**
- Saves: the WSL/CI build, the patching of the recipe, build-time fragility.

Recommendation: **don't switch.** It trades the one thing the owner asked for besides compliance (a smaller libmpv)
for build time saved once per bump, and adds a multi-DLL layout Matinee doesn't have today. Keep it as the fallback if
the slimmed shinchiro build turns out too fragile to get working.

**4. Things to copy into the current plan:**
- **media-kit's FFmpeg config as the starting point for `keep-drop.md`**
  (`media-kit/libmpv-win32-video-cmake/packages/ffmpeg.cmake`): disable all decoders/demuxers/parsers/protocols/
  filters, then whitelist. It is a worked example on the same recipe and hits about 3× smaller (11.6 MB vs 31.8 MB
  7z). Matinee stays GPL, so drop its `--disable-gpl`, and add what Matinee needs that media-kit's list lacks
  (zimg/zscale + tonemap filters, curl/HTTPS/HLS protocols, the capability-baseline formats).
- **Celluloid's FFmpeg flags** (`--disable-encoders --disable-muxers --disable-programs`) as the minimum if the
  whitelist proves too fiddly.
- **Pin format: copy Flatpak's**, per package either `url` + `sha256` or `git url` + `tag` + `commit`. It's what the
  most maintained pinned mpv source sets use, it's readable, and a Flatpak manifest for the Linux port could be
  generated from (or checked against) the same `pins`.
- **Release notes like zhongfly's**: name the mpv commit and link the Actions run, plus a `SHA256SUMS` — already in
  the plan; zhongfly confirms the shape.
- jellyfin-desktop's x86_64-v3 + fallback DLL pair is not worth copying (doubles the download for a small speedup).

**5. Correction for the "reuse for Linux" claim in the design.** shinchiro's recipe is a mingw cross toolchain; it
won't build a Linux `libmpv.so`. What carries over to Linux is the *pins + source-collection* machinery, not the
recipe. Every surveyed Linux shipper uses either distro packages (AppImage from Arch: jellyfin-desktop, mpc-qt —
unpinned, 400 MB-class) or a Flatpak manifest (pinned, sources by construction). For the Linux design, weigh
**Flatpak (Flathub) first**, or an AppImage built from a Flatpak-style pinned module list; a pinned
AppImage-from-distro is what nobody surveyed has done.

## Open items

1. **MSYS2 closure size unverified.** Where: decision 3 above. Effect: the "probably bigger" claim isn't measured.
   Fix idea: in an MSYS2 shell, `pacman -S mingw-w64-ucrt-x86_64-mpv`, `ntldd -R /ucrt64/bin/libmpv-2.dll`, sum
   sizes — only needed if the shinchiro build fails and the fallback is considered.
2. **Flathub `.Sources` extension unverified.** Where: Celluloid/Delfin section. Effect: Linux compliance plan would
   lean on it. Fix idea: check flathub docs / `flatpak remote-ls flathub | grep Sources` when the Linux design starts.
3. **Not surveyed:** SMPlayer's Windows mpv build (`smplayer-dev/mpv-build`), the .NET wrappers (HanumanInstitute.LibMpv,
   Mpv.NET), Plex HTPC's source offer. Effect: none expected to change the recommendation. Fix idea: read if the
   owner wants completeness.
4. **Design text to adjust** (owner's call): "reused for Linux" in the design's approach table should say the pins and
   source collection are reused, not the shinchiro recipe (section 5).
