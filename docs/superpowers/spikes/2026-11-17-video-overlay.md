VERDICT: child-window + overlay window

# Spike: video overlay architecture (Windows)

Date: 2026-11-17 · Plan 1, Task 1 · Code: `spikes/VideoOverlaySpike/` (throwaway, never referenced from `src/`)

**Setup:**
- Windows 11 Pro 26200, RTX 4080 SUPER. Two monitors: 2560×1440 landscape (primary) and 1440×2560 portrait; one monitor's scaling was changed for the DPI test.
- .NET 10.0.401, Avalonia 12.1.6.
- libmpv `libmpv-2.dll` from shinchiro mpv-winbuild-cmake release `20261111`, asset `mpv-dev-x86_64-20261111-git-bcde6b93cc.7z`, sha256 `273c079b11ea5575822f972756f4c9a71149a5c10130353abeb8586738938452`.
- mpv options: `wid=<child HWND>`, `vo=gpu-next`, `gpu-api=d3d11`, `hwdec=auto-safe`, `osc=no`, `input-default-bindings=no`, plus `input-vo-keyboard=no`, `keep-open=yes`, `cache=yes`, `demuxer-max-bytes=300MiB`.
- Video: Avalonia `NativeControlHost` hosting a plain `STATIC` child HWND that fills the main window. mpv renders into it with D3D11 flip-model presentation.
- Overlay: an owned Avalonia window with `WindowDecorations=None` (Avalonia 12's new name for `SystemDecorations`), `TransparencyLevelHint=Transparent`, `ShowInTaskbar=false`, `ShowActivated=false` and a 1/255-alpha background so it gets hit-tested. It shows Play/Pause, a seek slider, the time and debug lines.

**Sources tested:**
- A local 1080p24 H.264 test clip.
- A Jellyfin direct-stream URL (`/Videos/{id}/stream?static=true&mediaSourceId=…`), with the token sent only in the `Authorization` header.

## Checklist

| Item | Result | Notes |
|---|---|---|
| Drag-moving and live resizing, no visible overlay lag or flicker | PASS | Checked by the user. |
| Maximize, minimize, restore | PASS after fix | First build: after maximize the overlay kept its old size. Fix 1 below. After the fix, overlay and video rects matched exactly, measured by script (1280×720 ⇄ 2560×1369). |
| Fullscreen in and out (F11, double-click, Esc) | PASS after fix | Same cause and fix as maximize. Checked by the user after the fix. |
| Two monitors with different DPI | PASS | Checked by the user with one monitor's scaling changed. That test ran on the build before fix 1. The fix only changes which HWND's rect is read (both in physical pixels), so it isn't expected to affect DPI, but it wasn't re-tested. |
| Keyboard input reaches the app whichever window has focus | PASS after fix | Keys were handled from both windows from the start (both `KeyDown` handlers go to one handler). But clicking the overlay deactivated the main window. Fix 2 below. Checked by the user after the fix. |
| Alt+Tab shows one entry | PASS | Checked by the user. |
| Overlay hides with the main window | PASS | Checked by the user. Also measured: the overlay isn't visible while the main window is minimized. |
| HDR content still looks right | NOT TESTED | The user deferred HDR. Check it at the start of plan 3 with a real HDR10 file on an HDR display. |
| CPU stays near plain mpv while playing | PASS (no baseline) | Local 1080p H.264 with `d3d11va`: 0.13 % of all 16 cores (~2 % of one core) over 20 s, including the overlay's 4 Hz position updates. No mpv.exe was installed, so there's no side-by-side baseline. The user reported the Jellyfin stream run as about the same. |
| Jellyfin direct stream with header auth | PASS | Played after fix 3. |

## Workarounds needed (plan 3 must carry these over)

1. **Sync the overlay from the main window's client rect, in physical pixels, on `WM_WINDOWPOSCHANGED`.**
   - The cause of the maximize/fullscreen bug: reading the `NativeControlHost` child HWND's rect returns stale values. Avalonia only resizes that child later, in its layout pass.
   - The fix: hook the main window with `Win32Properties.AddWndProcHookCallback`. On `WM_WINDOWPOSCHANGED`, take `GetClientRect` + `ClientToScreen` of the main HWND and call `SetWindowPos` on the overlay HWND (`SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER`).
   - Keep Avalonia's `PositionChanged`, `Resized`, `ScalingChanged` and `WindowState` handlers, plus one `Dispatcher.Post(Background)` resync after a `WindowState` change, and a resync on the video host's `LayoutUpdated`. All of these were active in every passing run.
   - Physical pixels avoid any DIP conversion between the two windows when they sit on different DPI monitors.
   - If the video area ever stops filling the whole client area, offset from the client rect rather than reading the child HWND.
2. **Treat main + overlay as one activation unit.**
   - At startup, `Show(owner)` activates the overlay. Set `ShowActivated = false`.
   - Neither `WS_EX_NOACTIVATE` nor answering `WM_MOUSEACTIVATE` with `MA_NOACTIVATE` is enough on its own. Avalonia's button-down handling calls `SetFocus` on the overlay HWND anyway, which activates it. `WindowImpl.ShouldTakeFocusOnClick` is internal, and only popups turn it off.
   - Keep `WS_EX_NOACTIVATE` on the overlay anyway (set in `Opened`). Every passing run had it, together with the steps below; dropping it hasn't been tested.
   - Working approach:
     - when the overlay gets `WM_MOUSEACTIVATE`, set a flag;
     - while that flag is set, the main window answers `WM_NCACTIVATE(FALSE)` with TRUE and no default processing, so its frame stays drawn as active;
     - when the overlay gets `WM_ACTIVATE(WA_INACTIVE)` toward a window other than main, send main `WM_NCACTIVATE(FALSE)` so it paints inactive.
   - Keyboard: both windows forward `KeyDown` to one handler.
   - Consequence: Avalonia still raises `Deactivated` on the main window while the overlay is active. App code must decide "app is active" from main OR overlay, not from `MainWindow.IsActive`.
3. **mpv HTTP header.**
   - `mpv_set_option_string("http-header-fields-append", …)` fails with "option not found": the `-append` suffix only works on the command line.
   - Plain `http-header-fields` would split the `MediaBrowser Client="…", …, Token="…"` header at its commas.
   - Use the `change-list http-header-fields append <header>` command after `mpv_initialize` and before `loadfile` (or set a `MPV_FORMAT_NODE` string list).
4. **Don't write mpv's log file at debug level in the real app.** `log-file` logs at debug level and includes the full `Authorization` header, token included. Either leave it off, or capture log messages through `mpv_request_log_messages` at `warn` and redact.

## Fallback

The render API fallback (`mpv_render_context_create` with OpenGL into an `OpenGlControlBase`) wasn't tried. Every move/resize, fullscreen and DPI item passes with the child-window + overlay design, once the workarounds above are in place.

## Plan 3 re-check (2026-11-18)

Run by the user on the spike after the resize fix (fix 1), with the debug `log-file` option removed first.

| Item | Result | Notes |
|---|---|---|
| Two monitors with different DPI | PASS | Dragging across the boundary, maximize and restore, and fullscreen on each monitor: the overlay matched the window. |
| HDR10 content looks right | PASS | Windows HDR on, a real HDR10 file, with `target-colorspace-hint=auto`. No need for `yes`. |

**Chosen value:** `target-colorspace-hint=auto` (the app's `ChildWindowSurface`).

The real app also passed maximize: with the 40-DIP title bar kept above the video, the overlay stays below the title bar (the off-screen margin of a maximized window is skipped).
