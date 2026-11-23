# Linux support PR 1 ("Matinee runs on Linux"): checks and deferred items

**Status (2026-11-23): closed, shelved.** Linux support was dropped (owner) and PR 1's Linux-only code removed
(branch `claude/remove-linux-support`), so items 2–6 and 8–12 no longer apply; they stay here as history for whoever
picks Linux up again. Item 7 is done: PR #25's CI was green on its first run. Item 13 (the system title bar on
Windows) is still the owner's plan; the switch is kept for it.

**Status (2026-11-22):** open — CI not yet run on GitHub (item 7) and the deferred items below; all owner checks done.
Plan: `docs/superpowers/plans/2026-11-22-linux-runs.md`, design `docs/superpowers/specs/2026-11-22-linux-support-design.md`.
Final review (Opus, 2026-11-22): 4 findings fixed before the PR (the keyring test session isolated from the real
keyring; closing while the player is being created; the Windows title-bar test back in the Windows CI job;
CONTRIBUTING's CI section). The rest are items 3, 4 and 7–12 below.

## Owner's VM check (2026-11-22) — done

VMware, Ubuntu 26.04.1, GNOME on Wayland (XWayland), distro libmpv2 0.41, self-contained `linux-x64` build driven
over SSH (`~/matinee-run.sh` in the VM). All passed: single native title bar; rail back button; sign-in remembered
across restarts (GNOME Keyring); playback, seek, tracks, previews; window title shows what's playing; player back
arrow (windowed and fullscreen); fullscreen in/out; pin on top; controls and cursor hide; screen stays on during
playback; close while minimized quits within seconds; window placement restored; fonts and look.

Found and fixed during the check: card rows had no spacing (also on Windows, since PR #20) — 37dc8b1.

## Open

1. **Done (owner, 2026-11-22): Windows looks good.** Short Windows pass: Where: the Windows build of this branch. What to check: the app starts, signs in,
   plays; the custom title bar and window title ("Matinee") are unchanged; card rows now have 16 px gaps (37dc8b1
   changes Windows too). Nothing else on Windows should look different.
2. **Hardware decoding and high frame rates on Linux are untested.** Where: `Features/Player/MpvGlView.cs`,
   `Platform/Linux/X11.cs`. What the user would notice: on a real Intel/AMD GPU, `hwdec` should be VA-API through EGL;
   4K or 60 fps smoothness through Avalonia's compositor is unproven (the VM has no VA-API and was checked at 24 fps).
   Fix idea: a check on real Linux hardware (live USB) before or with the Flatpak PR.
3. **A locked keyring blocks the UI up to 60 s, at startup and right after sign-in.** Where:
   `Platform/Linux/SecretServiceStore.cs` (`ReadToken` and `WriteToken` wait for the unlock prompt on the caller's
   thread; `PromptTimeout`). What the user would notice: with an autologin desktop whose keyring is locked, Matinee's
   window appears only after the unlock dialog is answered (or 60 s), and right after signing in the desktop may call
   Matinee "not responding". Fix idea: do keyring work off the UI thread and show a "waiting for the keyring" state.
4. **Keep-awake gives up for the run after one failed connection.** Where: `Platform/Linux/LinuxKeepAwake.cs`
   (`ForSession`: the `Lazy<Task<DBusConnection>>` keeps a failed task). What the user would notice: if the session bus
   wasn't reachable once, the screen may blank during later videos until restart, and the same failure is logged on
   every play and unpause. Fix idea: retry the connection when the cached task faulted.
5. **Keyring tests run only in CI.** Where: `tests/Matinee.App.Tests/SecretServiceStoreTests.cs`,
   `build/ci/linux-test-session.sh`. GNOME Keyring was removed from the owner's WSL again (installed, it put unlock
   prompts on the Windows desktop through WSLg), so these tests skip locally. Fix idea: none needed; CONTRIBUTING.md
   explains it.
6. **CI's libmpv differs from the shipped one.** Where: `.github/workflows/ci.yml` (Ubuntu 24.04's `libmpv2` 0.37);
   `MpvPlayerTests.StreamThatDiesMidFileFailsInsteadOfEnding` needed a 30 s load timeout for its older FFmpeg. What the
   user would notice: nothing; a regression specific to the Flatpak's newer mpv wouldn't show in CI. Fix idea: run the
   Mpv tests inside the Flatpak SDK in PR 2.
7. **CI hasn't run this branch yet.** Where: `.github/workflows/ci.yml`. The Ubuntu job's Mpv/App tests with apt
   `libmpv2`, the keyring session and the Windows job's `--filter Job=Windows` have only run locally (Windows + WSL).
   Fix idea: push and get `ci` green before merging.
8. **mpv stays alive for the rest of the run after a detach timeout.** Where: `src/Matinee.Mpv/MpvPlayer.cs`
   (`DisposeAsync`), `Features/Player/MpvGlView.cs`. What the user would notice: each video that ends while the window
   is minimized keeps one stopped mpv in memory until Matinee quits, though once the view is gone `OnOpenGlDeinit`
   frees the context and mpv could be destroyed. Fix idea: on timeout, keep awaiting the release in the background and
   destroy mpv when it completes.
9. **The render size may differ by a pixel from Avalonia's framebuffer.** Where: `MpvGlView.RenderSize` (rounds).
   What the user would notice: at fractional scaling, a one-pixel row cropped or stale at the top or bottom of the
   video. Fix idea: read `GL_VIEWPORT` in `OnOpenGlRender`, or use Avalonia's exact formula.
10. **Only `VideoOutputException` is caught when the render context is created.** Where: `MpvGlView.Attach`. What the
    user would notice: an unexpected exception there would escape Avalonia's render callback and could crash the app.
    Fix idea: catch everything and wrap it in `VideoOutputException`.
11. **A timed-out unlock prompt stays on screen.** Where: `Platform/Linux/SecretServiceClient.PromptAsync`. Fix idea:
    call `org.freedesktop.Secret.Prompt.Dismiss` on timeout.
12. **No "default" keyring collection counts as "no keyring" for the run.** Where: `SecretServiceStore.Run`. What the
    user would notice: on a fresh profile (login keyring never created, or KWallet with no wallet) Matinee says "No
    keyring found" where libsecret apps would offer to create one. Fix idea: `CreateCollection` with alias "default"
    (it prompts) before giving up. KWallet/KDE is otherwise untested.
13. **The owner's later idea, not part of this work:** drop the custom title bar on Windows too, by flipping
    `RootViewModel.UseSystemTitleBar` on Windows (see the planning note's follow-ups).
