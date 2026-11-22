VERDICT: render API video in OpenGlControlBase (EGL) works; Linux uses the system title bar

# Spike: Linux video (mpv render API in Avalonia) and the title bar on X11

Date: 2026-11-21 · Linux support planning (`docs/superpowers/notes/2026-11-21-linux-support-planning.md`) · Code:
`spikes/LinuxVideoSpike/` (throwaway, never referenced from `src/`, not in the solution)

**Questions:**
1. Does Matinee's custom title bar (extended client area + `MatineeWindowDecorations`) work on X11, or do we get a
   double title bar?
2. Can mpv's render API draw into an Avalonia `OpenGlControlBase` with Avalonia controls on top, smoothly, with
   hardware decoding where there's a GPU?

**What the spike is:** one Avalonia 12.1.6 window, Matinee's title bar and caption-button theme copied in, a
`VideoControl : OpenGlControlBase` that creates an mpv render context (`vo=libmpv`, API `opengl`, the X11 `Display*`
passed for VA-API) and renders into Avalonia's FBO on each update callback. Controls over the video: seek bar, play /
pause, fullscreen, pin on top, "move window to 100,100", and a status block (GL vendor/renderer/version,
`hwdec-current`, rendered fps, drops, window state/position/scaling) also printed to the console every 2 s. Uses the
system `libmpv.so.2`.

Flags: `--glx` (default EGL), `--drawn-decorations` (forces Avalonia's experimental drawn decorations),
`--no-x11-display`, `--hwdec=MODE` (default `auto-safe`), `--header="Name: value"`, then the URL or file.

## Smoke test in WSLg (Claude, 2026-11-21)

Ubuntu 24.04 under WSL2/WSLg (Weston + XWayland), distro `libmpv2` 0.37.0, source
`av://lavfi:testsrc2=size=1920x1080:rate=24`. WSLg is not a real desktop: no DRI3, so GL is software (llvmpipe), and
the window's pixels couldn't be captured (EGL buffer not visible to `xwd`). The owner's VM run is the real check.

| Item | Result |
|---|---|
| Avalonia on EGL | PASS: `Mesa | llvmpipe (LLVM 20.1.2) | 4.5 Core Mesa 25.2.8` |
| mpv render API into `OpenGlControlBase` | PASS: renders; 23.4–24.7 fps for a 24 fps source, 0 VO / 0 decoder drops after start-up (8 VO drops in one run's first seconds) |
| `hwdec-current` | `no` (expected: no GPU decode in WSLg) |
| Title bar, default options | **FAIL (double title bar).** Avalonia sets `_MOTIF_WM_HINTS` decorations `0x7e` (title, border, menu, min, max) even with `ExtendClientAreaToDecorationsHint`, so the window manager adds its own title bar above ours. |
| Title bar, `--drawn-decorations` | Promising: `_MOTIF_WM_HINTS` decorations `0x0`, so no system frame; Avalonia draws its own. **But `EnableDrawnDecorations` is experimental** in 12.1.6 (`AVALONIA_X11_CSD`: "Experimental, used mostly for testing"). Look/resize/drag unverified. |
| Window position | Default mode: Avalonia reports `Position = -22,-22` while X11 says the client is at 16,37 (frame-extent confusion). Drawn mode: 10,10, consistent. Matters for placement restore. |
| Missing system libraries | WSL's minimal Ubuntu lacked `libICE.so.6`/`libSM.so.6` (Avalonia X11 session management) — any desktop has them; the Flatpak runtime will. |

## Owner's VM checklist

VM: Hyper-V Quick Create didn't work properly for the owner (2026-11-21); the owner is setting up **VMware
Workstation Pro** instead (3D acceleration for Linux guests, normal Wayland session). Use Ubuntu 24.04+ desktop.

Setup in the VM (Ubuntu/Fedora desktop): install libmpv (`sudo apt install libmpv2` / `sudo dnf install mpv-libs`;
on Ubuntu 22.04 the package is `libmpv1`: install it and run `ln -s /usr/lib/x86_64-linux-gnu/libmpv.so.1 libmpv.so.2`
inside the spike folder),
copy `artifacts/LinuxVideoSpike-linux-x64.tar.gz` (git-ignored; rebuild with
`dotnet publish spikes/LinuxVideoSpike -c Release -r linux-x64 --self-contained -o artifacts/LinuxVideoSpike-linux-x64`),
then:

```
tar -xzf LinuxVideoSpike-linux-x64.tar.gz && cd LinuxVideoSpike-linux-x64 && chmod +x LinuxVideoSpike
./LinuxVideoSpike --drawn-decorations --header='Authorization: MediaBrowser Token="<token>"' '<jellyfin stream url>'
```

(A local file works too: `./LinuxVideoSpike --drawn-decorations ~/Videos/clip.mkv`.) Note the distro, desktop
(GNOME/KDE), session (Wayland/X11) and the console's `[spike]` lines.

| # | Check | Run with |
|---|---|---|
| 1 | Default: is there a double title bar? (expected yes) | no flags |
| 2 | Drawn: one title bar, ours; min / max / close work; hover colours right | `--drawn-decorations` |
| 3 | Drawn: drag by the title bar; double-click maximizes/restores; resize from every edge and corner; window has a shadow/border you can find | `--drawn-decorations` |
| 4 | Video plays smoothly, controls draw over it, seek works, Space / arrows / F11 / Esc work | both |
| 5 | Fullscreen (F11, double-click video): title bar hidden, covers the screen, back out cleanly | `--drawn-decorations` |
| 6 | Controls and cursor hide after 3 s without mouse movement, come back on move | any |
| 7 | "Pin on top": window stays above another app | any |
| 8 | "Move window to 100,100": window lands there; status `pos` agrees | both |
| 9 | `--glx` also works (status shows GL info) | `--drawn-decorations --glx` |
| 10 | If the VM has GPU passthrough/virgl: `hwdec-current` (vaapi?) | default |
| 11 | CPU use while playing (`top`), rough | any |

## VM run over SSH (Claude, 2026-11-22)

VMware Workstation, Ubuntu 26.04.1 LTS, kernel 7.0, GNOME on Wayland (XWayland `:0`), distro `libmpv2` 0.41.0,
VMware SVGA3D GL. Driven over SSH (`~/spike-run.sh` in the VM sets the session's DISPLAY/XAUTHORITY/WAYLAND/DBus);
test-pattern source.

| Item | Result |
|---|---|
| Avalonia on EGL | PASS: `VMware, Inc. | SVGA3D | 4.3 Core Mesa 26.0.8` (accelerated, not llvmpipe) |
| Render API video | PASS: 24.0–24.6 fps for 24 fps, 6 VO drops at start, 0 decoder drops |
| `hwdec-current` | `no` (no VA-API in the VM; `Cannot load libcuda.so.1` is mpv probing, harmless) |
| Title bar, default options | **FAIL: double title bar on GNOME too** (owner saw it). The app window asks for full decorations (`_MOTIF_WM_HINTS` decorations `0x7e`), and mutter wraps it in a server-side frame (`mutter-x11-frames` window, 1330×887 around the 1280×800 client). |
| Title bar, `--drawn-decorations` | No system frame: the window tree has only the app window, `_MOTIF_WM_HINTS` decorations `0x0`, no `_GTK_FRAME_EXTENTS` (so likely no shadow or outer resize margin). Look and behaviour: owner checking. |

Correction: a first reading said the default mode had no double title bar. That was wrong: the script read the
properties of mutter's frame window (`_GTK_FRAME_EXTENTS` 25 on each side, decorations `0x0` are the *frame's*),
not the app's. Same behaviour as WSLg, then: without the experimental option, X11 gets system decorations.

## Results (owner, 2026-11-22, VMware / Ubuntu 26.04 / GNOME Wayland)

| # | Check | Result |
|---|---|---|
| 1 | Default mode: double title bar? | Yes — double title bar (GNOME frame + ours). |
| 2 | `--drawn-decorations`: one title bar, buttons | PASS: single bar, min/max/close work. Owner: "a little weird that it looks like a Windows title bar". |
| 3 | `--drawn-decorations`: drag / double-click / edge resize | Drag PASS; **double-click maximize FAIL; edge/corner resize FAIL.** |
| 4 | Video + controls over it | PASS (test pattern; see the SSH run above for fps). |
| 5 | Fullscreen | F11 in and Esc out PASS. Double-click on the video didn't toggle — most likely a spike bug (`DoubleTapped` on an `OpenGlControlBase`, which has no hit-test background), not a platform issue; Matinee's player takes input elsewhere. |
| 6 | Controls + cursor hide after 3 s | PASS |
| 7 | Pin on top | PASS |

Not run: a real Jellyfin stream with header auth (owner's choice to leave it; covered by the implementation's manual
checks), `--glx`, VA-API (no GPU in the VM).

## Verdict

- **Video: mpv render API into Avalonia's `OpenGlControlBase` on EGL works** (accelerated GL in VMware, 24 fps, no
  steady drops), with Avalonia controls drawn over it in the same window. Use this for Linux.
- **Title bar: on Linux, drop Matinee's custom title bar and use the system one** (owner, 2026-11-22). Avalonia's
  default puts a system frame around the extended client area (double bar), and its experimental drawn decorations
  can't double-click-maximize or resize from the edges and look like Windows on GNOME.
- The owner may later drop the custom title bar on Windows too (follow-up in the planning note).
