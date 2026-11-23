# Linux support — design

Date: 2026-11-22. Status: approved by the owner (2026-11-22); **shelved 2026-11-23** (see below).

> **Shelved (owner, 2026-11-23):** Linux support is dropped until there's real demand. PR 1 was merged (PR #25,
> 89a96cd) and then its Linux-only code was removed again (branch `claude/remove-linux-support`): the keyring and
> keep-awake code, the render-API video path and the X11 options. Kept: the system-title-bar layout switch
> (`RootViewModel.UseSystemTitleBar`, now off everywhere, for the planned Windows change), the card-spacing fix, and the
> Ubuntu CI job for the Mpv and App tests (with the libmpv loader for Linux). The Flatpak PR was never built. To pick
> Linux up again, start from this document, the spike and `git show 89a96cd`.

Background, findings and the decisions' history: `docs/superpowers/notes/2026-11-21-linux-support-planning.md`.
Spike and its verdict: `docs/superpowers/spikes/2026-11-21-linux-video.md` (code in `spikes/LinuxVideoSpike/`).

## Intent

Matinee runs on Windows only. The owner wants a real `linux-x64` Matinee before the repo goes public, so Linux users
of Jellyfin get the same app: browse, play, resume, previews, track memory. Windows stays Matinee's main platform and
must not get worse. No macOS (owner: Infuse covers Apple devices).

Success: a Linux user installs Matinee as a Flatpak (from a GitHub release now, from Flathub once the repo is public),
signs in, and plays a Jellyfin title with the same player and controls as on Windows, inside one window with the
system title bar.

## Goals

- Matinee builds, runs and plays on Linux (x64), X11 and Wayland desktops (Wayland through XWayland).
- Video through libmpv's render API into an Avalonia OpenGL control, controls drawn over it in the same window.
- Platform services on Linux: token storage, keep-awake, data folder; the in-app updater off.
- Linux layout without Matinee's custom title bar: the system title bar, the back button moved into the page.
- Flatpak packaging: a manifest in the repo, built in CI, a `.flatpak` bundle on each GitHub release, GPL sources
  published; later a Flathub submission.
- CI: the libmpv and App tests move to Ubuntu; the Windows job shrinks to what needs Windows.

## Non-goals

- Changing anything on Windows that users see. The Windows video path (child window + overlay window, D3D11, HDR) and
  its custom title bar stay as they are.
- HDR output on Linux (X11/XWayland can't; HDR content is tone-mapped to SDR by mpv).
- A native Wayland backend (Avalonia 12.1.6 has none).
- AppImage, `.deb`/`.rpm`, distro packages. ARM64 Linux.
- An in-app updater on Linux (Flatpak/Flathub update the app).
- macOS.

## Anti-goals (fails even if it technically works)

- Windows playback, HDR, or the Windows title bar regress, or Windows needs its manual playback checks redone.
- A double title bar, or a title bar that looks like Windows on GNOME/KDE.
- The Linux player in a second window floating over the video (the Windows overlay design) — positioning and
  stacking of a second window is unreliable on Linux window managers.
- The access token stored in plain text without the user knowing.
- A Linux build whose libmpv/FFmpeg sources can't be produced for a GPL request.

## Constraints

- .NET 10, Avalonia 12.1.6 (X11 backend only), libmpv. Code under `src/` stays AOT-compatible (Directory.Build.props).
- Owner's CI rule: Windows runners only where Windows is needed (memory: minimize Windows CI). The repo is private
  until the owner flips it; Linux CI minutes are limited.
- Owner checks Linux in a VMware VM (Ubuntu 26.04, GNOME Wayland, VMware SVGA3D GL, no VA-API). Claude can drive it
  over SSH (`~/.ssh/matinee_vm_ed25519`, user `mate`, `192.168.72.128`, `~/spike-run.sh` runs GUI apps in the
  session); the owner does anything judged by eye or mouse.
- Code reaches `main` only through PRs the owner merges.

## Approaches considered

| | Approach | Trade-off |
|---|---|---|
| **A (picked)** | **Linux gets its own video surface (render API in an OpenGL control, controls in the same window); Windows keeps its child window + overlay. Three PRs: runs on Linux → Flatpak → Flathub.** | Two video paths to keep. Windows untouched, so no Windows regression risk; each PR is testable on its own. |
| B | One render-API path on every platform | Drops ~400 lines of Win32 overlay code, but on Windows loses HDR output (Avalonia's surface is 8-bit), moves frame timing to Avalonia's compositor, adds a per-frame copy, and needs every Windows playback check redone. Doesn't remove the Windows CI job either (DPAPI, updater, shipped-DLL checks, AOT packaging stay Windows). Possible later, after a Windows render-API spike, as data decides. |
| C | A, in one PR | Flatpak/CI work would hold back a working Linux build; one very large review. |

Owner picked A with three PRs (2026-11-22). Packaging: **Flatpak** over AppImage (owner, 2026-11-21): pinned sources by
construction, portals for keyring/inhibit, Flathub for updates; every surveyed AppImage copied an unpinned distro
`/usr/lib` (~400 MB).

## Decided by the owner

- Flatpak; Flathub plus a `.flatpak` bundle on GitHub releases; Matinee's updater off on Linux.
- Video: render API in Avalonia's OpenGL control (spike verdict).
- **Linux uses the system title bar** (spike: Avalonia's default doubles the bar; its experimental drawn decorations
  can't double-click-maximize or edge-resize and look like Windows on GNOME).
- Windows keeps its video path and custom title bar for now. The owner wants to remove the custom title bar on Windows
  later (follow-up in the planning note) — so the "no custom title bar" layout should be one switch, not Linux-only
  code scattered around.
- Three PRs, in order. CI change (tests to Ubuntu) goes in PR 1.
- After the builder check (owner, 2026-11-22, "yes, all three"):
  - **Leaving the player without a title bar:** a back arrow at the top left of the player's top bar, shown only when
    `UseSystemTitleBar` is on, in windowed and fullscreen playback. Windows unchanged until its switch flips.
  - **Updates for the GitHub `.flatpak` before Flathub:** none; the README says a bundle installed from a release
    doesn't update itself and to install the new release (or use Flathub once it's there). A check-only notice is a
    possible later addition if the gap to Flathub turns out long.
  - **No keyring:** the token isn't stored; the user signs in again on every start, and the login screen says why.
    No plain-text or opt-in file store.

## Design

### PR 1 — Matinee runs on Linux

**1. libmpv on Linux.** `MpvNative`/`MpvRender` keep `"libmpv-2.dll"` as the import name; a
`NativeLibrary.SetDllImportResolver` on the `Matinee.Mpv` assembly maps it to `libmpv.so.2` on Linux (fall back to
`libmpv.so` for a dev machine with only the dev symlink). `Matinee.Mpv.csproj`'s `CheckLibMpv` (DLL present + pinned
hash) and the copy of `libmpv-2.dll` apply on Windows builds only; on Linux the build uses the system libmpv (dev, CI)
or the Flatpak's own (PR 2). No `deps.json` entry for Linux in PR 1.

**2. Video surface.** A new `OpenGlSurface : IVideoSurface` sets `vo=libmpv` (plus `hwdec` from settings as today).
An Avalonia `OpenGlControlBase` in `PlayerView` (Linux branch, where the Windows branch has `VideoHost`) owns the mpv
render context:
- create it in `OnOpenGlInit` with `MPV_RENDER_API_TYPE_OPENGL`, `get_proc_address` from Avalonia's `GlInterface`,
  and the X11 `Display*` (`MPV_RENDER_PARAM_X11_DISPLAY`) so VA-API can work on Intel/AMD; render in
  `OnOpenGlRender` into Avalonia's FBO (flip Y), at the control's pixel size;
- mpv's update callback posts `RequestNextFrameRendering` to the UI thread;
- render with `MPV_RENDER_PARAM_BLOCK_FOR_TARGET_TIME = 0` so mpv never blocks the UI thread waiting for a frame's
  display time (the spike didn't set it; measure smoothness with it on);
- ordering: mpv is created and initialized, the render context is created before `loadfile`, and the render context
  is freed **before** mpv is destroyed (the reverse of Windows, where the window must outlive mpv). The player's close
  path must wait for the render context to be released (or release it itself with the GL context current) before
  `MpvPlayer.Dispose` destroys mpv.

`PlayerViewModel.StartWithAsync(nint videoWindow)` and `PlayerFactory: Func<nint, IPlayer>` generalise from a window
handle to "the video target" (Windows: the HWND; Linux: the GL control's render hookup), so `AppServices.CreateMpvPlayer`
picks `ChildWindowSurface` or `OpenGlSurface`. Avalonia's X11 options pin EGL first
(`X11PlatformOptions.RenderingMode = [Egl, Glx]`), because VA-API interop needs EGL.

**3. Controls in the same window.** On Linux, `PlayerView` lays `PlayerOverlayView` over the GL control in one grid.
`PlayerOverlayWindow`, `OverlayLink`, `OverlayPlacement` and `ActivationTracker` stay Windows-only. What the overlay
window does today on Windows and must still happen on Linux: keys go to `PlayerViewModel.HandleKey` (already via the
main window's tunnel handler), mouse back button closes the player, pointer-exit hides controls, cursor hiding,
double-click toggles fullscreen (give the video area a hit-testable background — the spike's double-click failed
without one). "App is active" (main OR overlay on Windows) is just `MainWindow.IsActive` on Linux.

**4. Layout without the custom title bar.** One switch, `UseSystemTitleBar` (true on Linux, false on Windows for now;
the owner's later Windows change flips it). When on:
- `MainWindow` doesn't extend the client area and doesn't use `MatineeWindowDecorations`; the `TitleBar` row is
  hidden;
- the window title carries what the custom caption shows today (`RootViewModel.TitleText`, e.g. "Matinee" or what's
  playing);
- the back button moves to the top of the rail, in the 72-DIP column it already lines up with;
- during playback (the rail is hidden then), a back arrow at the top left of the player's top bar
  (`PlayerOverlayView`, before the existing pin / Episodes buttons) closes the player through the same command the
  title bar's back button uses (`RootViewModel.GoBackCommand`); shown in windowed and fullscreen playback, only when
  the switch is on. Esc / mouse back keep working as today;
- the player's top inset (`PlayerView.TitleBarHeight`, used for the overlay link) is 0.

**5. Platform services.** `AppEnvironment.ForCurrentUser()` picks per OS instead of throwing:
- **Token: Secret Service** over D-Bus (`org.freedesktop.secrets`, the GNOME Keyring / KWallet API), using
  `Tmds.DBus.Protocol` (already in the app through Avalonia.FreeDesktop; add a direct reference). One secret item,
  attributes `application=matinee`, `kind=access-token`. If no Secret Service answers (minimal desktop, no keyring),
  the token isn't stored: the user stays signed in for this run and signs in again next start; this is logged once,
  and the next start's login screen says why ("No keyring found, so Matinee can't remember your sign-in"). Never a
  plain-text file (owner).
- **Keep-awake:** the `org.freedesktop.portal.Inhibit` portal (works inside and outside Flatpak on GNOME/KDE, idle
  inhibit flag), falling back to `org.freedesktop.ScreenSaver.Inhibit`; a failure is logged and playback goes on.
- **Data folder:** unchanged code (`LocalApplicationData/Matinee` → `~/.local/share/Matinee`, or
  `~/.var/app/<app-id>/data/Matinee` inside the Flatpak). Images and previews stay under it, as on Windows.
- **Updater:** `UpdateServiceFactory` already returns null off Windows; the Settings "Check for updates" row is already
  bound to `CanCheckForUpdates`. Check nothing else assumes an update service.
- **Memory diagnostics:** `ProcessMemory.PrivateWorkingSet` reads `RssAnon` from `/proc/self/status` on Linux.
- **Texts that say Windows:** e.g. Settings' "next to Matinee.exe" (SettingsView.axaml:187) gets a platform-neutral
  wording.

**6. Fonts.** Typography uses the system font (Segoe UI Variable on Windows). On Linux Avalonia picks fontconfig's
default (Cantarell/Ubuntu/Noto). Check it in the VM; if it looks wrong, the builder may bundle Inter
(`Avalonia.Fonts.Inter`) for Linux only.

**7. CI.**
- `portable` (Ubuntu) job adds `Matinee.Mpv.Tests` and `Matinee.App.Tests`, with `libmpv2` from apt (the Ubuntu
  runner's version; it differs from the Flatpak's pinned mpv, accepted). `TestVideo` encodes with libx264 through
  libmpv; Ubuntu's libmpv has it.
- Tests that need Windows (DPAPI, `ProcessMemory` on Windows, overlay/activation, updater Windows host/uninstall/
  layout, the shipped-DLL capability baseline and `PublishLayoutTests`) are marked Windows-only (the repo has a
  `WindowsFact`); the `native (win-x64)` job runs only those plus one smoke playback test against the shipped DLL.
  It keeps running on PRs (Windows code still changes in PRs), just smaller.
- Linux-only tests (Secret Service, inhibit) are skipped when there's no session bus.

**8. Manual checks (PR 1)** in the owner's VM, from a framework-dependent `linux-x64` build with the distro libmpv:
sign in (token survives a restart with GNOME Keyring), browse, play a Jellyfin title (header auth, direct stream),
seek, track switching, previews, fullscreen in and out, pin on top, controls/cursor hide, keep-awake (screen doesn't
blank during playback), resume, close while playing, window placement restore, rail back button, fonts. Plus a
Windows regression pass limited to: the app starts, plays, title bar unchanged (nothing else on Windows changes).

### PR 2 — Flatpak

- **App id:** `io.github.mtfarkas.Matinee` (Flathub accepts `io.github.<user>` ids verified through the GitHub
  account). Claude's call; the owner can change it before Flathub.
- **Manifest** in the repo (`build/flatpak/io.github.mtfarkas.Matinee.yml`):
  - runtime `org.freedesktop.Platform` (current branch at build time, 25.08 or newer) + SDK, with the
    `org.freedesktop.Sdk.Extension.dotnet10` extension for the build and `org.freedesktop.Platform.codecs-extra` for
    FFmpeg's patent-encumbered decoders (H.264/HEVC), if the chosen runtime branch splits them out;
  - modules built from pinned sources (URL + sha256): mpv as a library only (`-Dlibmpv=true -Dcplayer=false`), plus
    whatever mpv needs that the runtime lacks (expected: libplacebo, libass; the builder checks the runtime);
  - Matinee itself: framework-dependent against the dotnet extension's runtime (the usual Flathub pattern) or
    self-contained, whichever the .NET 10 extension supports cleanly — builder's call;
  - NuGet packages listed as sources by `flatpak-dotnet-generator.py` (offline build), regenerated when packages change;
  - `finish-args`: `--share=network`, `--socket=x11`, `--share=ipc`, `--device=dri`, `--socket=pulseaudio`,
    `--talk-name=org.freedesktop.secrets` (token), portal access is implicit. No home-folder access.
- **Desktop integration:** a `.desktop` file, an AppStream `metainfo.xml` (description, screenshots, release notes,
  OARS rating, licence GPL-3.0-or-later), icons as PNG (and SVG if there's a source; today only `matinee.ico` exists —
  the builder exports PNGs from it or asks the owner for a source).
- **CI:** a `package (linux-x64)` job on `ubuntu-latest` in `release-please.yml`, using the Flatpak builder container,
  producing `Matinee-<version>-linux-x64.flatpak` as a release asset next to the Windows zip. Not on PRs (packaging
  isn't built on PRs today); a manual workflow run builds it for testing. The flatpak-builder cache is kept between
  runs so mpv isn't rebuilt every release.
- **GPL sources:** the release also gets the source archives flatpak-builder fetched for Matinee's own modules (mpv,
  libplacebo, libass, …) as one tarball, plus the manifest; FFmpeg and the rest come from the Freedesktop runtime,
  whose sources the runtime project publishes. `THIRD-PARTY-NOTICES.md` and `ReleaseNotes.cs` say so.
- **Updater data:** `release.json` gets no Linux entry (nothing reads it on Linux).
- **README:** a Linux install section (`flatpak install ./Matinee-….flatpak`, Flathub once live), that a bundle from a
  release doesn't update itself (install the next release the same way), known limits (no HDR, XWayland, GPU decoding
  depends on VA-API drivers, sign-in not remembered without a keyring).
- **Manual checks:** install the bundle in the VM, run the PR 1 list inside the sandbox (keyring through the sandbox,
  inhibit portal, network, GPU), uninstall leaves nothing but `~/.var/app/<id>`.

### PR 3 — Flathub (when the owner flips the repo public)

- Verify the app id with Flathub (GitHub org/user verification), submit the manifest as a PR to
  `flathub/flathub` per Flathub's submission guide, answer review, then keep the Flathub repo's manifest in step with
  releases (by hand at first; automation later if releases get frequent).
- Outward-facing steps (submission, review replies) are the owner's or done with the owner's yes each time.
- README points to Flathub.

## Left to the builder

- How the "video target" type looks (interface vs union) and how the render-context release is sequenced on close.
- Exact D-Bus calls (Secret Service sessions/collections, portal request handles), and test seams for them.
- Where `UseSystemTitleBar` lives (setting vs build-time vs OS check) — just keep it one switch.
- Whether the Mpv/App test projects need a runtime identifier split, and how `WindowsFact` is applied.
- Flatpak runtime branch and module list, from what the runtime actually ships at build time.
- Bundled font for Linux, only if the VM shows a problem.

## Calls Claude made (owner to check while reading)

- App id `io.github.mtfarkas.Matinee`.
- Secret Service through `Tmds.DBus.Protocol`; keep-awake through the Inhibit portal with the ScreenSaver fallback.
- Avalonia pinned to EGL first on X11.
- The Windows CI job keeps running on PRs, slimmed to Windows-only tests plus one smoke playback test.
- Linux CI uses Ubuntu's `libmpv2`, a different mpv version from the Flatpak's pinned one.
- The Flatpak package is built only for releases (and by hand), not on PRs.
- GPL sources for the Flatpak: a tarball of the modules Matinee builds, per release; the runtime's own sources are
  the runtime project's.
- Images and previews stay under the data folder on Linux, as on Windows (not moved to `~/.cache`).

## Open for the owner

Nothing. The builder check's three questions were answered (see "Decided by the owner").
