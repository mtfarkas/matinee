# Linux support PR 1 ("Matinee runs on Linux"): checks and deferred items

**Status (2026-11-22):** open — 1 owner check (short Windows pass), 6 items below. Plan:
`docs/superpowers/plans/2026-11-22-linux-runs.md`, design `docs/superpowers/specs/2026-11-22-linux-support-design.md`.
Final-review findings are added below when the review is done.

## Owner's VM check (2026-11-22) — done

VMware, Ubuntu 26.04.1, GNOME on Wayland (XWayland), distro libmpv2 0.41, self-contained `linux-x64` build driven
over SSH (`~/matinee-run.sh` in the VM). All passed: single native title bar; rail back button; sign-in remembered
across restarts (GNOME Keyring); playback, seek, tracks, previews; window title shows what's playing; player back
arrow (windowed and fullscreen); fullscreen in/out; pin on top; controls and cursor hide; screen stays on during
playback; close while minimized quits within seconds; window placement restored; fonts and look.

Found and fixed during the check: card rows had no spacing (also on Windows, since PR #20) — 37dc8b1.

## Open

1. **Short Windows pass (owner).** Where: the Windows build of this branch. What to check: the app starts, signs in,
   plays; the custom title bar and window title ("Matinee") are unchanged; card rows now have 16 px gaps (37dc8b1
   changes Windows too). Nothing else on Windows should look different.
2. **Hardware decoding and high frame rates on Linux are untested.** Where: `Features/Player/MpvGlView.cs`,
   `Platform/Linux/X11.cs`. What the user would notice: on a real Intel/AMD GPU, `hwdec` should be VA-API through EGL;
   4K or 60 fps smoothness through Avalonia's compositor is unproven (the VM has no VA-API and was checked at 24 fps).
   Fix idea: a check on real Linux hardware (live USB) before or with the Flatpak PR.
3. **A locked keyring at startup blocks the UI up to 60 s.** Where: `Platform/Linux/SecretServiceStore.cs`
   (`ReadToken` waits for the unlock prompt on the UI thread's call; `PromptTimeout`). What the user would notice: with
   an autologin desktop whose keyring is locked, Matinee's window appears only after the unlock dialog is answered (or
   60 s). Fix idea: read the token off the UI thread at startup and show a "waiting for the keyring" state.
4. **Keep-awake gives up for the run after one failed connection.** Where: `Platform/Linux/LinuxKeepAwake.cs`
   (`ForSession`: the `Lazy<Task<DBusConnection>>` keeps a failed task). What the user would notice: if the session bus
   wasn't reachable once, the screen may blank during later videos until restart. Fix idea: retry the connection when
   the cached task faulted.
5. **Keyring tests run only in CI.** Where: `tests/Matinee.App.Tests/SecretServiceStoreTests.cs`,
   `build/ci/linux-test-session.sh`. GNOME Keyring was removed from the owner's WSL again (installed, it put unlock
   prompts on the Windows desktop through WSLg), so these tests skip locally. Fix idea: none needed; CONTRIBUTING.md
   explains it.
6. **CI's libmpv differs from the shipped one.** Where: `.github/workflows/ci.yml` (Ubuntu 24.04's `libmpv2` 0.37);
   `MpvPlayerTests.StreamThatDiesMidFileFailsInsteadOfEnding` needed a 30 s load timeout for its older FFmpeg. What the
   user would notice: nothing; a regression specific to the Flatpak's newer mpv wouldn't show in CI. Fix idea: run the
   Mpv tests inside the Flatpak SDK in PR 2.
