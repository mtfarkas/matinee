# Linux support: planning so far

**Status (2026-11-21):** planning in progress, no design approved yet. Decided: **Flatpak** packaging. Next: a
throwaway spike (title bar on X11 + mpv render-API video in Avalonia), checked by the owner in a Linux VM, then the
design doc (`docs/superpowers/specs/YYYY-MM-DD-linux-support-design.md`), then the plan.

This note keeps the planning conversation's findings so they survive the session. When the design doc exists, it
supersedes this note; keep this one as history.

## Context (from earlier decisions)

- Linux comes before going public (owner, 2026-11-21). No macOS port (owner uses Infuse on Apple devices).
- Earlier sketch (public-release-prep design): `linux-x64`, video through mpv's **render API inside Avalonia**, no
  separate overlay window, owner checks in a VM. Windows keeps its child-window + overlay path (D3D11, HDR proven) —
  my assumption, not yet confirmed by the owner.
- The libmpv packaging survey (`2026-11-21-libmpv-packaging-survey.md`) found that pinned Linux shippers use Flatpak
  manifests; AppImages it surveyed copy a distro's `/usr/lib` (unpinned, ~400 MB).

## Decision: Flatpak (owner, 2026-11-21)

Picked over AppImage after an explanation of Flatpak. What follows from it:
- A manifest in the repo builds mpv (and any small deps the runtime lacks, e.g. libplacebo/libass) from pinned
  sources; FFmpeg comes from the runtime's codecs extension. .NET NuGet packages are listed via the dotnet
  generator script (offline build).
- Distribution: Flathub (updates through the software center / `flatpak update`; needs the repo public + a one-time
  review) plus a `.flatpak` bundle on GitHub Releases. **Matinee's in-app updater is off on Linux.**
- Token storage and keep-awake go through portals / D-Bus (Secret Service, ScreenSaver inhibit).
- Data lives in `~/.var/app/<app-id>/` inside the sandbox (`LocalApplicationData` maps there).
- Open: whether Flathub publishes the source archives for us or only the manifest (survey open item 2). Decides
  whether we mirror sources for GPL compliance.

## What's Windows-only today (survey of the code)

| Piece | Where | Linux replacement |
|---|---|---|
| Video output | `Matinee.Mpv/IVideoSurface.cs` (`ChildWindowSurface`: `wid`, `gpu-api=d3d11`), `Platform/Windows/VideoHost.cs` | Avalonia `OpenGlControlBase` + mpv render API (OpenGL). `MpvRender.cs` already wraps the render API, software target only. |
| Controls overlay window | `Features/Player/PlayerOverlayWindow.cs`, `Platform/Windows/OverlayLink.cs`, `OverlayPlacement.cs`, `ActivationTracker.cs` | Not needed: controls drawn in the same window over the GL control. |
| libmpv name + pin | `Matinee.Mpv/Native/MpvNative.cs`, `MpvRender.cs` (`"libmpv-2.dll"`), `Matinee.Mpv.csproj` (`CheckLibMpv` hash check) | `libmpv.so.2` (DllImport resolver or per-OS name); csproj check per platform. |
| Token storage | `Platform/Windows/DpapiSecretStore.cs` | Secret Service (D-Bus; Tmds.DBus already a dependency) / portal. |
| Keep awake | `Platform/Windows/WindowsKeepAwake.cs` | `org.freedesktop.ScreenSaver.Inhibit` / inhibit portal. |
| Startup environment | `AppServices.cs` `AppEnvironment.ForCurrentUser()` throws off Windows | Per-OS environment. |
| Updater | `Matinee.Updater` (Windows AOT exe, task dialog), `Updates/UpdaterLauncher.cs` | Off under Flatpak (`UpdateService` null). |
| Memory diagnostics | `Diagnostics/ProcessMemory.cs` (private working set) | Check what it reads on Linux. |
| Publish / CI | `build/Matinee.Build/Publish.cs`, `.github/workflows/ci.yml` (native job is Windows only) | Flatpak build job on ubuntu; App/Mpv tests that don't need Win32 could run on Linux. |

Portable already: Core, Jellyfin, Update library (`release.json` keyed by platform), data folder paths.

## X11 / Wayland findings

**Avalonia 12.1.6 has no Wayland backend** (`Avalonia.Desktop` depends on `Avalonia.X11` only). On Wayland desktops
Matinee runs through XWayland. Flatpak needs `--socket=x11` (not `fallback-x11`), `--share=ipc`, `--device=dri`.

| Area | Where | Risk |
|---|---|---|
| Custom title bar (extended client area, Avalonia-drawn caption buttons) | `MainWindow.axaml:11`, `Theme/WindowDecorations.axaml` | **High — spike.** Unknown whether Avalonia 12 draws decorations on X11; failure = double title bar. |
| GPU-decoded video via render API | new code | **High — spike.** VA-API interop needs Avalonia on **EGL**, not GLX. VM has no real GPU (CPU decode there). |
| Mixed DPI / fractional scaling | `Images/RemoteImage.cs`, `MainWindow.axaml.cs:55` | Medium: XWayland gives one scale; blurry on GNOME fractional scaling. Compositor-side; document in README. |
| Window placement restore | `MainWindow.axaml.cs:55-65` | Low: X11 positioning honoured under XWayland by GNOME/KDE. |
| Pin on top (`Topmost`) | `MainWindow.axaml.cs:131` | Low: `_NET_WM_STATE_ABOVE` honoured by GNOME/KDE. |
| Fullscreen, hidden cursor, keys, mouse back | MainWindow, PlayerOverlayView | Low. |
| Future native-Wayland Avalonia backend | — | Would break positioning and Topmost (Wayland forbids both). Not a concern now. |

## Spike (agreed 2026-11-21)

Throwaway, under `spikes/`, never referenced from `src/`. Checks in the owner's VM:
1. The Matinee title bar (extended client area + decorations theme) on X11: looks right, drag, double-click
   maximize, min/max/close, edge resize, no double bar.
2. mpv render API into an Avalonia OpenGL control, controls drawn over it, Jellyfin stream with header auth;
   which GL backend Avalonia picked (EGL/GLX), `hwdec-current`, smoothness, CPU.
3. Fullscreen, Topmost, cursor hiding.

Results go into `docs/superpowers/spikes/` like the Windows overlay spike.

**Spike status:** code in `spikes/LinuxVideoSpike/`, write-up and owner checklist in
`docs/superpowers/spikes/2026-11-21-linux-video.md`. WSLg smoke test: render API + EGL works (~24 fps, no drops,
software GL). Title bar: by default Avalonia asks the WM for full decorations → **double title bar**; Avalonia's
`EnableDrawnDecorations` fixes that but is **experimental** in 12.1.6. Owner's VM run is open (checklist in the spike
doc). The design must pick: experimental drawn decorations, or a Linux layout that uses the system title bar.

## Still open (for the design)

- Confirm Windows keeps its current video path (assumed).
- Flathub app id / name; whether Flathub publishing is in scope before going public or a bundle-only first release.
- GPL source publication under Flatpak (above).
- Which Flatpak runtime (Freedesktop vs GNOME vs KDE) — depends on what mpv's deps need.
