# Linux support, PR 1 — Matinee runs on Linux: Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Matinee builds, runs and plays on `linux-x64` (X11/XWayland) with the system libmpv, with Windows unchanged.

**Architecture:** libmpv resolves per OS; Linux video goes through libmpv's render API into an Avalonia
`OpenGlControlBase` (`MpvGlView`) with `PlayerOverlayView` laid over it in the same window; platform services
(token, keep-awake, memory) get Linux implementations picked in `AppEnvironment`; a `UseSystemTitleBar` switch
(on for Linux) replaces the custom title bar with the system one. Mpv and App tests move to the Ubuntu CI job.

**Tech Stack:** .NET 10, Avalonia 12.1.6 (X11 backend, EGL), libmpv (`libmpv.so.2`), Tmds.DBus.Protocol (D-Bus:
Secret Service, Inhibit portal), xunit 2 / xunit.v3 + Avalonia.Headless, GitHub Actions.

**Spec:** `docs/superpowers/specs/2026-11-22-linux-support-design.md` (PR 1 section). Spike:
`docs/superpowers/spikes/2026-11-21-linux-video.md`, code `spikes/LinuxVideoSpike/` (working render-API reference:
`VideoControl.cs`, `Mpv.cs`).

## Global Constraints

- .NET 10 / Avalonia 12.1.6; `TreatWarningsAsErrors`; code under `src/` stays AOT-compatible (no reflection-based
  D-Bus proxies: use `Tmds.DBus.Protocol`'s message API).
- **Windows must not change visibly:** same video path (child window + overlay window, D3D11, HDR), custom title bar,
  window `Title` "Matinee", updater. Every Windows-only behaviour stays behind `OperatingSystem.IsWindows()` or the
  `UseSystemTitleBar` switch (false on Windows).
- The access token is never written to a plain file and never logged; neither is the `Authorization` header.
- Linux libmpv names, in order: `libmpv.so.2`, `libmpv.so`. Windows: `libmpv-2.dll` (pinned, hash-checked, bundled).
- Exact texts:
  - `PlayerViewModel.MissingPlayerMessage` = `Can't play: libmpv is missing or broken.`
  - `PlayerViewModel.VideoUnavailableMessage` = `Can't play: video output isn't available (no OpenGL).`
  - `SecretServiceStore.NoKeyringNotice` = `No keyring found, so Matinee can't remember your sign-in.`
  - Settings licence line (`SettingsView.axaml:187`): `Plays video through libmpv (GPL). See THIRD-PARTY-NOTICES.md next to the app.`
- D-Bus: Secret Service `org.freedesktop.secrets` at `/org/freedesktop/secrets`; item attributes
  `application=matinee`, `kind=access-token`; label `Matinee sign-in`. Inhibit portal
  `org.freedesktop.portal.Desktop` `/org/freedesktop/portal/desktop` `org.freedesktop.portal.Inhibit.Inhibit`, flags
  `8` (idle), reason `Playing a video`; fallback `org.freedesktop.ScreenSaver` `/org/freedesktop/ScreenSaver`
  `Inhibit("Matinee", reason)` / `UnInhibit(cookie)`.
- Timeouts: GL attach `5 s`, GL detach `3 s`, Secret Service unlock prompt `60 s`.
- CI: Windows runners only for Windows-only tests (owner rule). Windows-only tests carry
  `[Trait("Job", "Windows")]`; the Windows job runs `--filter Job=Windows`.
- Local Linux runs use WSL `Ubuntu-24.04` (dotnet 10 SDK and `libmpv2` installed; passwordless sudo). Build Linux
  output outside the Windows `bin/obj`: always pass `--artifacts-path /tmp/matinee-linux`.
  `LINUX` below means: `wsl -d Ubuntu-24.04 -- bash -lc 'cd "$(wslpath -u "<worktree path>")" && <command>'`.
- The owner's VM (manual checks): `ssh -i ~/.ssh/matinee_vm_ed25519 mate@192.168.72.128`; GUI apps run in the
  owner's session via the env that `~/spike-run.sh` in the VM sets.

## Review Focus

1. **No OpenGL** (VM without 3D, broken driver, Avalonia fell back to software): the player closes with
   `VideoUnavailableMessage` within 5 s; the app doesn't hang. Test in Task 7.
2. **Closing the player while the window is minimized or hidden** (no GL render callbacks arrive): close finishes
   within ~3 s; mpv is leaked and logged rather than destroyed with a live render context. Tests in Tasks 5 and 7.
3. **No session D-Bus / no keyring** (minimal desktop, `ssh -X`): the app starts, sign-in works for the run, the
   login screen shows `NoKeyringNotice` next start, keep-awake failure is logged only. Tests in Tasks 3 and 4.
4. **Locked keyring whose unlock prompt is dismissed or can't show:** `ReadToken` returns null within the prompt
   timeout, never throws, never loops. Test in Task 3.
5. **HiDPI / fractional scaling and resizing:** mpv renders at the control's pixel size (bounds × scaling), not
   its DIP size; a zero-size control renders nothing. Test in Task 7.

---

### Task 1: libmpv on Linux

**Files:**
- Create: `src/Matinee.Mpv/Native/LibmpvResolver.cs`
- Modify: `src/Matinee.Mpv/Matinee.Mpv.csproj` (bundle/check only for Windows targets)
- Modify: `src/Matinee.App/Features/Player/PlayerViewModel.cs` (`MissingPlayerMessage`)
- Move: `tests/Matinee.Core.Tests/WindowsFactAttribute.cs` stays; link it into `tests/Matinee.Mpv.Tests` and
  `tests/Matinee.App.Tests` (`<Compile Include=... Link="Shared\WindowsFactAttribute.cs" />`, as the App tests
  already link shared helpers)
- Modify: `tests/Matinee.Mpv.Tests/LibmpvCapabilityTests.cs`, `PublishLayoutTests.cs` (Windows-only)
- Test: `tests/Matinee.Mpv.Tests/LibmpvResolverTests.cs`, `tests/Matinee.App.Tests/PlayerIntegrationTests.cs:212-217`

**Interfaces:**
- Produces: `internal static class LibmpvResolver { static IReadOnlyList<string> Candidates(OSPlatform os); static void Register(); }`
  registered once by a `[ModuleInitializer]` in `Matinee.Mpv`. `WindowsFactAttribute(string reason = "Windows only")`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void LinuxCandidates() =>
    Assert.Equal(["libmpv.so.2", "libmpv.so"], LibmpvResolver.Candidates(OSPlatform.Linux));
[Fact] public void WindowsCandidates() =>
    Assert.Equal(["libmpv-2.dll"], LibmpvResolver.Candidates(OSPlatform.Windows));
```
In `PlayerIntegrationTests` the missing-libmpv test asserts `"Can't play: libmpv is missing or broken."`.

- [ ] **Step 2: Run on Windows to verify they fail**

Run: `dotnet test tests/Matinee.Mpv.Tests -c Release --filter LibmpvResolverTests` → FAIL (type missing).

- [ ] **Step 3: Implement**

`LibmpvResolver.Register()` calls `NativeLibrary.SetDllImportResolver(typeof(MpvHandle).Assembly, …)`: for the
import name `libmpv-2.dll` on non-Windows, try each candidate with `NativeLibrary.TryLoad` and return the first;
otherwise return `0` (default probing). Keep `const string Lib = "libmpv-2.dll"` in `MpvNative`/`MpvRender`.
csproj: a `MpvBundled` property, `true` when `'$(RuntimeIdentifier)' == ''` and the host is Windows
(`$([MSBuild]::IsOSPlatform('Windows'))`), or when `$(RuntimeIdentifier)` starts with `win`; the `None` item copying
`libmpv-2.dll` and the `CheckLibMpv` target get `Condition="'$(MpvBundled)' == 'true'"`.
`MissingPlayerMessage` gets the new text. `LibmpvCapabilityTests` and `PublishLayoutTests` (they check the shipped
win-x64 DLL) become `[WindowsFact("Checks the shipped win-x64 libmpv")]` + `[Trait("Job", "Windows")]`.

- [ ] **Step 4: Verify on Windows and Linux**

Run: `dotnet test tests/Matinee.Mpv.Tests -c Release` → PASS (Windows).
Run: `LINUX dotnet test tests/Matinee.Mpv.Tests -c Release --artifacts-path /tmp/matinee-linux` → PASS, capability
and publish-layout tests skipped, `MpvHandleTests`/`MpvPlayerTests` ran against `libmpv.so.2`.

- [ ] **Step 5: Commit** — `feat(mpv): load libmpv.so.2 on Linux; bundle and pin the DLL only for Windows`

### Task 2: App tests on Linux and the CI move

**Files:**
- Create: `build/ci/linux-test-session.sh` (executable; runs its arguments in a private D-Bus session with an
  unlocked GNOME Keyring)
- Modify: `.github/workflows/ci.yml` (portable job: apt deps, Mpv + App tests in the session; native job: filter)
- Modify: Windows-only App tests: `DpapiSecretStoreTests`, `ActivationTrackerTests`, `OverlayPlacementTests`,
  `PlayerOverlayWindowTests` → `[WindowsFact]` (or the class-level equivalent) + `[Trait("Job", "Windows")]`
- Modify: one playback smoke test in `tests/Matinee.Mpv.Tests/MpvPlayerTests.cs` (one that loads `TestVideo` and
  reaches playing) gets `[Trait("Job", "Windows")]` (it still runs on Linux too)

**Interfaces:**
- Produces: `build/ci/linux-test-session.sh <command...>`, used by CI and local Linux runs from here on.

- [ ] **Step 1: Run the App tests on Linux to see what fails**

Run: `LINUX sudo apt-get install -y gnome-keyring dbus && dotnet test tests/Matinee.App.Tests -c Release --artifacts-path /tmp/matinee-linux`
Expected: failures only in Windows-only tests (DPAPI, overlay, activation). Any other failure is a portability bug:
fix it in this task.

- [ ] **Step 2: Mark the Windows-only tests and write the session script**

```bash
#!/usr/bin/env bash
# Runs a command the way a Linux desktop session would: a private D-Bus session bus with an unlocked GNOME Keyring
# (Secret Service). Used by CI and for local Linux test runs.
set -euo pipefail
exec dbus-run-session -- bash -c 'printf matinee | gnome-keyring-daemon --unlock --components=secrets >/dev/null; exec "$@"' _ "$@"
```

- [ ] **Step 3: Verify on Linux**

Run: `LINUX build/ci/linux-test-session.sh dotnet test tests/Matinee.App.Tests -c Release --artifacts-path /tmp/matinee-linux` → PASS (Windows-only skipped).
Run: `dotnet test tests/Matinee.App.Tests -c Release --filter Job=Windows` (Windows) → PASS, only the traited tests ran.

- [ ] **Step 4: Change CI**

Portable job: add a step `sudo apt-get update && sudo apt-get install -y libmpv2 gnome-keyring dbus`; the test loop
becomes `Core Jellyfin Build Update Updater Mpv App`, each run as
`build/ci/linux-test-session.sh dotnet test "tests/Matinee.$project.Tests" -c Release --logger trx --results-directory TestResults`.
Native job: keep the full-solution build (Windows-only projects must compile); tests become
`dotnet test "tests/Matinee.$project.Tests" -c Release --no-build --filter Job=Windows …` for `Mpv App Update Updater`.
Update the job comments to say what each job covers. Run `actionlint` locally if available, else rely on the
`workflows` job.

- [ ] **Step 5: Commit** — `ci: run the libmpv and App tests on Ubuntu; the Windows job runs only Windows-only tests`

### Task 3: Token storage on Linux (Secret Service) and the Linux environment

**Files:**
- Create: `src/Matinee.App/Platform/Linux/SecretServiceStore.cs`, `src/Matinee.App/Platform/Linux/DBusNames.cs`
- Modify: `src/Matinee.Core/Account/ISecretStore.cs` (add `UnavailableNotice`)
- Modify: `src/Matinee.App/AppServices.cs` (`AppEnvironment.ForCurrentUser` Linux branch; startup login notice; log wiring)
- Modify: `src/Matinee.App/Diagnostics/ProcessMemory.cs` (Linux), `src/Matinee.App/Features/Settings/SettingsView.axaml:187`
- Modify: `src/Matinee.App/Matinee.App.csproj` (direct `Tmds.DBus.Protocol` reference, the version Avalonia 12.1.6
  already resolves — `0.94.1` in the NuGet cache; check `obj/project.assets.json`)
- Test: `tests/Matinee.App.Tests/SecretServiceStoreTests.cs`, `tests/Matinee.App.Tests/StartupTests.cs`,
  `tests/Matinee.App.Tests/ProcessMemoryTests.cs`

**Interfaces:**
- Produces:
  - `ISecretStore.UnavailableNotice` — `string? UnavailableNotice => null;` (default member).
  - `[SupportedOSPlatform("linux")] public sealed class SecretServiceStore(string? busAddress = null) : ISecretStore`
    with `public const string NoKeyringNotice`, `public Action<string>? Log { get; set; }`. `busAddress` null = the
    session bus. Never throws from `ReadToken`/`WriteToken`/`DeleteToken`.
  - `SecretServiceFactAttribute` (test project): skips unless running on Linux with a Secret Service on the session bus.
  - `LinuxFactAttribute` (test project, next to the linked `WindowsFactAttribute`): skips unless `OperatingSystem.IsLinux()`.

- [ ] **Step 1: Write the failing tests**

`SecretServiceStoreTests` (`[SecretServiceFact]` unless noted):
- `RoundTrip`: `WriteToken("tok-1")` then a new store's `ReadToken()` == `"tok-1"`.
- `WriteReplaces`: write `"a"`, write `"b"` → read `"b"`; `SearchItems` finds exactly one item (helper).
- `DeleteThenReadIsNull`.
- `LockedKeyringDoesNotThrow` (Review Focus 4): write, lock the default collection via `Service.Lock` (helper), then
  `ReadToken()` returns (null or the token) within 65 s and doesn't throw.
- `[LinuxFact] NoBusIsUnavailable` (Review Focus 3): `new SecretServiceStore("unix:path=/nonexistent")` →
  `ReadToken()` null, `WriteToken("x")` doesn't throw, `UnavailableNotice == SecretServiceStore.NoKeyringNotice`.
Each test deletes its item at the end (`DeleteToken`).
`StartupTests`: `UnavailableSecretStoreShowsNoticeOnLogin` — an `ISecretStore` fake with `UnavailableNotice` set and
no token → `Root` shows login with that message.
`ProcessMemoryTests`: run on Windows **and** Linux (drop the early return for Linux): `InRange(1, WorkingSet64 + 64 MiB)`.

- [ ] **Step 2: Run to verify they fail** — `LINUX build/ci/linux-test-session.sh dotnet test tests/Matinee.App.Tests -c Release --artifacts-path /tmp/matinee-linux --filter "SecretServiceStoreTests|StartupTests|ProcessMemoryTests"` → FAIL.

- [ ] **Step 3: Implement**

`SecretServiceStore`, each public method running its async D-Bus work on the thread pool
(`Task.Run(...).GetAwaiter().GetResult()`, so the UI thread's context is never captured):
- connect (`DBusConnection` to `busAddress ?? DBusAddress.Session`); `OpenSession("plain", <"">)` → session;
  `ReadAlias("default")` → collection; `/` or any failure → unavailable (`UnavailableNotice` set, logged once
  through `Log`, without the token).
- read: `SearchItems({application, kind})` → (unlocked, locked); if only locked: `Unlock(locked)` → prompt; a prompt
  other than `/` → `Prompt.Prompt("")`, wait for `Completed` up to 60 s; dismissed/timeout → null.
  `GetSecrets(items, session)` → UTF-8 of the first item's value.
- write: `CreateItem` on the collection with `{Label: "Matinee sign-in", Attributes: {…}}`, secret
  `(session, [], utf8, "text/plain")`, `replace: true`; a returned prompt is handled as above.
- delete: every matching item's `Delete()`.
- Unavailable → read null, write/delete no-ops.
`AppEnvironment.ForCurrentUser()`: Windows as today; Linux → data dir the same way
(`LocalApplicationData/Matinee`), `new SecretServiceStore()`, handlers, `CreateUpdates: null`; other OS → throw
`PlatformNotSupportedException("Matinee runs on Windows and Linux.")`. `AppServices` sets
`store.Log = line => Log.Write("secrets", line)` when `Secrets is SecretServiceStore`, and `Start()` shows login with
`Secrets.UnavailableNotice` when there's no token. `ProcessMemory.PrivateWorkingSet()` on Linux: `RssAnon` from
`/proc/self/status` (kB × 1024), 0 when unreadable. Settings licence line: the exact text from Global Constraints.

- [ ] **Step 4: Verify** — the Step 2 command → PASS; `dotnet test tests/Matinee.App.Tests -c Release` (Windows) → PASS.

- [ ] **Step 5: Commit** — `feat(linux): keep the sign-in token in the Secret Service keyring; Linux app environment`

### Task 4: Keep-awake on Linux

**Files:**
- Create: `src/Matinee.App/Platform/Linux/LinuxKeepAwake.cs` (`LinuxKeepAwake`, `IInhibitor`, `PortalInhibitor`,
  `ScreenSaverInhibitor`, `FallbackInhibitor`)
- Modify: `src/Matinee.App/AppServices.cs` (`AppEnvironment` gets `Func<Action<string, Exception>, IKeepAwake?>? KeepAwake = null`;
  Windows → `WindowsKeepAwake`, Linux → `LinuxKeepAwake` over `FallbackInhibitor(Portal, ScreenSaver)`; `_keepAwake`
  comes from it)
- Test: `tests/Matinee.App.Tests/LinuxKeepAwakeTests.cs`

**Interfaces:**
- Produces: `public interface IInhibitor { Task<IAsyncDisposable> InhibitAsync(string reason); }`;
  `public sealed class LinuxKeepAwake(IInhibitor inhibitor, Action<Exception> log) : IKeepAwake` with
  `internal Task Idle { get; }` (completes when queued work is done; tests await it).

- [ ] **Step 1: Write the failing tests** (fake inhibitor counting active holds and calls; runs on any OS)

```csharp
// SetTrueTwiceInhibitsOnce: Set(true); Set(true); await Idle → Calls == 1, Active == 1, reason "Playing a video"
// SetFalseReleases: Set(true); Set(false); await Idle → Active == 0
// FailureIsLoggedNotThrown (Review Focus 3): fake throws → one logged exception; Set(false) afterwards doesn't throw
// FallbackUsesSecondaryWhenPrimaryFails: FallbackInhibitor(throwing, fake) → fake.Active == 1
```

- [ ] **Step 2: Run to verify they fail** — `dotnet test tests/Matinee.App.Tests -c Release --filter LinuxKeepAwakeTests` → FAIL.

- [ ] **Step 3: Implement** — `Set` (UI thread) chains work on a single `Task` so on/off stay ordered; `PortalInhibitor`
`Inhibit("", 8, {reason})` → request path; dispose = `org.freedesktop.portal.Request.Close` on it.
`ScreenSaverInhibitor` `Inhibit("Matinee", reason)` → cookie; dispose = `UnInhibit(cookie)`. Both open the session
bus lazily and share one connection.

- [ ] **Step 4: Verify** — the Step 2 command → PASS (Windows), and on Linux through the session script.

- [ ] **Step 5: Commit** — `feat(linux): keep the screen awake during playback through the Inhibit portal`

### Task 5: Render API in Matinee.Mpv

**Files:**
- Modify: `src/Matinee.Mpv/Native/MpvRender.cs` (OpenGL params: `ParamOpenGlInitParams = 2`, `ParamOpenGlFbo = 3`,
  `ParamFlipY = 4`, `ParamX11Display = 8`, `ParamBlockForTargetTime = 12`; `OpenGlInitParams`, `OpenGlFbo` structs —
  as in the spike's `Mpv.cs`)
- Create: `src/Matinee.Mpv/MpvRenderContext.cs`, `src/Matinee.Mpv/VideoOutputException.cs`
- Modify: `src/Matinee.Mpv/IVideoSurface.cs` (`ReleaseAsync`, `OpenGlSurface`), `src/Matinee.Mpv/MpvPlayer.cs`
  (keep the surface; release it before destroying)
- Test: `tests/Matinee.Mpv.Tests/OpenGlSurfaceTests.cs`

**Interfaces:**
- Produces:
  - `IVideoSurface.ReleaseAsync()` — `ValueTask<bool> ReleaseAsync() => ValueTask.FromResult(true);` (true = safe to destroy mpv).
  - `public sealed class OpenGlSurface : IVideoSurface { MpvHandle? Mpv { get; } Func<ValueTask<bool>>? Release { get; set; } }`
    — `Configure` sets `vo=libmpv` and keeps the handle; `ReleaseAsync` → `Release?.Invoke() ?? true`.
  - `public sealed class MpvRenderContext : IDisposable` — `static MpvRenderContext CreateOpenGl(MpvHandle mpv, Func<string, nint> getProcAddress, nint x11Display)`
    (throws `VideoOutputException` on failure), `event Action? Updated` (raised on mpv's thread),
    `void Render(int fbo, int width, int height)` (flip Y, block-for-target-time 0), `Dispose()` (GL context current).
  - `public sealed class VideoOutputException(string message) : Exception(message)`.
  - `MpvPlayer.DisposeAsync`: `await surface.ReleaseAsync()` first; if false, log through `PlayerOptions.Log`
    ("render context still alive; mpv left undestroyed") and never call `Destroy`.

- [ ] **Step 1: Write the failing tests**

```csharp
// OpenGlSurfaceSelectsLibmpvVo: MpvPlayer.Create(new OpenGlSurface(), NullAudio options, post) →
//   player.Handle option/property "vo" == "libmpv"
// DisposeReleasesSurfaceBeforeDestroy: recording surface notes player.Destroyed inside ReleaseAsync → false;
//   after DisposeAsync, player.Destroyed == true
// DisposeLeavesMpvWhenSurfaceCantRelease (Review Focus 2): surface returns false → after DisposeAsync,
//   player.Destroyed == false and the log got one line
// RenderContextWithoutGlThrows: CreateOpenGl(handle with vo=libmpv, _ => 0, 0) → throws VideoOutputException
```

- [ ] **Step 2: Run to verify they fail** — `dotnet test tests/Matinee.Mpv.Tests -c Release --filter OpenGlSurfaceTests` → FAIL.

- [ ] **Step 3: Implement** — follow the spike's `VideoControl.cs` for the create/render calls; the update callback is
an `[UnmanagedCallersOnly]` static with a `GCHandle` to the context, raising `Updated`. Context creation sets the
update callback; `Dispose` clears it, then `mpv_render_context_free`.

- [ ] **Step 4: Verify** — Step 2 command → PASS on Windows; `LINUX dotnet test tests/Matinee.Mpv.Tests -c Release --artifacts-path /tmp/matinee-linux` → PASS.

- [ ] **Step 5: Commit** — `feat(mpv): OpenGL render-API surface and render context`

### Task 6: Video targets and an async player factory

**Files:**
- Create: `src/Matinee.App/Features/Player/VideoTarget.cs`
- Modify: `src/Matinee.App/Features/Player/PlayerViewModel.cs` (`PlayerFactory`, `StartWithAsync`, `VideoUnavailableMessage`),
  `src/Matinee.App/Features/Player/PlayerView.cs` (Windows branch passes `NativeWindowTarget`),
  `src/Matinee.App/AppServices.cs` (`CreateMpvPlayerAsync`)
- Test: `tests/Matinee.App.Tests/PlayerIntegrationTests.cs`, `PlayerViewModelTests.cs` (update the 4 factory uses)

**Interfaces:**
- Consumes: `OpenGlSurface`, `VideoOutputException` (Task 5); `MpvGlView.AttachAsync`/`DetachAsync` (Task 7 — this
  task only references the type through `GlVideoTarget`; create `MpvGlView` here as an empty
  `OpenGlControlBase` subclass with those two methods throwing `NotImplementedException`, Task 7 fills it).
- Produces:
  - `public abstract record VideoTarget;` `public sealed record NativeWindowTarget(nint Handle) : VideoTarget;`
    `public sealed record GlVideoTarget(MpvGlView View) : VideoTarget;`
  - `PlayerViewModel.PlayerFactory : Func<VideoTarget, Task<IPlayer>>?`; `Task StartWithAsync(VideoTarget target)`;
    `public const string VideoUnavailableMessage`.
  - `MpvGlView`: `Task AttachAsync(OpenGlSurface surface)`, `Task<bool> DetachAsync()`.

- [ ] **Step 1: Write the failing tests**

```csharp
// StartWithPassesTheTargetToTheFactory: factory records its argument → same NativeWindowTarget instance
// VideoOutputFailureClosesWithMessage: factory throws VideoOutputException → Root.Notice == VideoUnavailableMessage
// MissingLibmpvClosesWithMessage (existing, now with the async factory) → MissingPlayerMessage
```

- [ ] **Step 2: Run to verify they fail** — `dotnet test tests/Matinee.App.Tests -c Release --filter "PlayerIntegrationTests|PlayerViewModelTests"` → FAIL (compile).

- [ ] **Step 3: Implement** — `StartWithAsync` awaits the factory; `VideoOutputException` → close with
`VideoUnavailableMessage`; the existing missing-libmpv exceptions → `MissingPlayerMessage`.
`AppServices.CreateMpvPlayerAsync(VideoTarget)`: `NativeWindowTarget` → today's `ChildWindowSurface` player;
`GlVideoTarget` → `OpenGlSurface`, `MpvPlayer.Create`, `surface.Release = () => new(view.DetachAsync())`,
`await view.AttachAsync(surface)`; if attach throws, `await player.DisposeAsync()` and rethrow.

- [ ] **Step 4: Verify** — Step 2 command → PASS; whole `tests/Matinee.App.Tests` → PASS (Windows).

- [ ] **Step 5: Commit** — `refactor(player): video targets and an async player factory`

### Task 7: The Linux video view

**Files:**
- Modify: `src/Matinee.App/Features/Player/MpvGlView.cs` (fill in), `src/Matinee.App/Features/Player/PlayerView.cs`
  (non-Windows branch), `src/Matinee.App/Program.cs` (X11 options)
- Create: `src/Matinee.App/Platform/Linux/X11.cs` (`XOpenDisplay(null)` once per process, `0` when unavailable)
- Test: `tests/Matinee.App.Tests/MpvGlViewTests.cs`, `tests/Matinee.App.Tests/LinuxPlayerViewTests.cs`

**Interfaces:**
- Consumes: Task 5's `MpvRenderContext`, Task 6's `MpvGlView` contract and `GlVideoTarget`.
- Produces: `MpvGlView` — `internal static PixelSize RenderSize(Size bounds, double scaling)`;
  `internal TimeProvider Time { get; init; } = TimeProvider.System`; `AttachTimeout = 5 s`, `DetachTimeout = 3 s`.

- [ ] **Step 1: Write the failing tests**

```csharp
// RenderSize (Review Focus 5): (1280,720)@2.0 → (2560,1440); (640,360)@1.25 → (800,450); (0,500)@1.0 → (0,500)
//   and OnOpenGlRender skips Render when either side is 0 (assert via RenderSize contract only)
// [LinuxFact] NoGlClosesThePlayerWithMessage (Review Focus 1): headless (no GL) PlayerView with a player whose
//   factory is AppServices' real GL path or a stub calling view.AttachAsync; FakeTimeProvider advanced 5 s →
//   Root.Notice == VideoUnavailableMessage
// DetachWithoutGlGivesUp (Review Focus 2): a view with a context marked attached (internal test seam) and no GL
//   callbacks → DetachAsync() returns false after the FakeTimeProvider passes 3 s
// DetachWhenNothingAttachedIsImmediate: → true at once
// [LinuxFact] LinuxPlayerViewHasOverlayInWindow: PlayerView's visual tree holds an MpvGlView and a
//   PlayerOverlayView; no PlayerOverlayWindow is created
```

- [ ] **Step 2: Run to verify they fail** — `LINUX build/ci/linux-test-session.sh dotnet test tests/Matinee.App.Tests -c Release --artifacts-path /tmp/matinee-linux --filter "MpvGlViewTests|LinuxPlayerViewTests"` → FAIL.

- [ ] **Step 3: Implement**
- `MpvGlView`: keeps `GlInterface` from `OnOpenGlInit`; `AttachAsync` stores the surface and requests a frame; the
  next `OnOpenGlRender` (context current) creates `MpvRenderContext.CreateOpenGl(surface.Mpv, gl.GetProcAddress,
  X11.Display)` and completes the attach; no GL callback within 5 s → `VideoOutputException`. `Updated` posts
  `RequestNextFrameRendering` to the UI thread. `OnOpenGlRender` renders at `RenderSize(Bounds, TopLevel scaling)`.
  `DetachAsync` frees on the next GL callback or in `OnOpenGlDeinit`; none within 3 s → false (logged by the caller).
  Background: black, hit-testable.
- `PlayerView` non-Windows branch: `Grid { MpvGlView, PlayerOverlayView }`; on attach + view model, start with
  `new GlVideoTarget(view)`; mouse back button closes the player and `PointerExited` calls `vm.OnPointerExited()`
  (what `PlayerOverlayWindow` does on Windows); keys already reach the player through `MainWindow`'s tunnel handler.
  No `OverlayLink`, no top inset. Wherever app code asks `ActivationTracker` whether the app is active (main OR
  overlay window), Linux answers with `MainWindow.IsActive` — grep for its uses and keep them working on both.
- `Program.BuildAvaloniaApp()`: `.With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Egl, X11RenderingMode.Glx, X11RenderingMode.Software] })`
  (EGL first for VA-API; Software last so the UI still runs without GL).

- [ ] **Step 4: Verify** — Step 2 command → PASS; Windows `dotnet test tests/Matinee.App.Tests -c Release` → PASS.
Smoke on WSLg: `LINUX dotnet run --project src/Matinee.App -c Release --artifacts-path /tmp/matinee-linux` starts
and shows login (look at the console for errors; sign-in and playback are checked in Task 9).

- [ ] **Step 5: Commit** — `feat(linux): play video through mpv's render API in the main window`

### Task 8: Layout without the custom title bar

**Files:**
- Modify: `src/Matinee.App/Navigation/RootViewModel.cs` (`UseSystemTitleBar`, `ShowsCustomTitleBar`, `ShowsRailBackButton`)
- Modify: `src/Matinee.App/MainWindow.axaml(.cs)` (title bar row, client area, window title)
- Modify: `src/Matinee.App/Features/Shell/ShellView.axaml` (rail back button)
- Modify: `src/Matinee.App/Features/Player/PlayerOverlayView.axaml`, `PlayerViewModel.cs` (`ShowsBackButton`), `AppServices.cs` (pass it)
- Test: `tests/Matinee.App.Tests/RootViewModelTests.cs`, `tests/Matinee.App.Tests/SystemTitleBarTests.cs`

**Interfaces:**
- Produces: `RootViewModel.UseSystemTitleBar { get; init; } = OperatingSystem.IsLinux();`
  `bool ShowsCustomTitleBar` (= `!UseSystemTitleBar && !IsFullscreenPlayback`, notifies with `IsFullscreenPlayback`);
  `bool ShowsRailBackButton` (= `UseSystemTitleBar && CanGoBack`, notifies with `CanGoBack`);
  `PlayerViewModel.ShowsBackButton { get; init; }`. Named controls: `RailBackButton`, `PlayerBackButton`.

- [ ] **Step 1: Write the failing tests**

```csharp
// RootViewModel: with UseSystemTitleBar=true → ShowsCustomTitleBar false (also in fullscreen);
//   false → true, and false while IsFullscreenPlayback; ShowsRailBackButton follows CanGoBack only when the switch is on
// SystemTitleBarTests (headless):
//   WindowsLayoutUnchanged: switch off → ExtendClientAreaToDecorationsHint true, TitleBar visible, Title == "Matinee"
//     after opening a page with a different TitleText
//   SystemLayout: switch on → ExtendClientAreaToDecorationsHint false, TitleBar hidden, Title == root.TitleText
//     ("Matinee" at start, the playing item's caption while playing)
//   RailBackButtonGoesBack: switch on, a page pushed → RailBackButton visible; click → TryGoBack happened
//   PlayerBackButtonCloses: ShowsBackButton true → PlayerBackButton visible in windowed and fullscreen; executing its
//     command closes the player; ShowsBackButton false → not visible
```

- [ ] **Step 2: Run to verify they fail** — `dotnet test tests/Matinee.App.Tests -c Release --filter "RootViewModelTests|SystemTitleBarTests"` → FAIL.

- [ ] **Step 3: Implement**
- `MainWindow`: `TitleBar.IsVisible` binds to `ShowsCustomTitleBar`; when `Root.UseSystemTitleBar` (on
  `OnDataContextChanged`): `ExtendClientAreaToDecorationsHint = false` and bind `Title` to `TitleText` in code (the
  Windows window title stays the fixed "Matinee").
- `ShellView`: `RailBackButton` at the top of the rail (`DockPanel.Dock="Top"`, the rail button style, `IconBack`,
  tooltip `Back (Esc)`), command and visibility from the window's `RootViewModel`
  (`$parent[Window].((nav:RootViewModel)DataContext)`: `GoBackCommand`, `ShowsRailBackButton`).
- `PlayerOverlayView`: `PlayerBackButton` (class `player`, `IconBack`, tooltip `Back (Esc)`) at the left of the top
  bar before `TitleArea`, `IsVisible="{Binding ShowsBackButton}"`, command = the player's existing close command
  (the one Esc uses; add `[RelayCommand] Task Close()` calling `CloseAsync()` if there is none).
- `AppServices.CreatePlayer` sets `ShowsBackButton = Root.UseSystemTitleBar`.

- [ ] **Step 4: Verify** — Step 2 command → PASS; full App tests on Windows and via `LINUX build/ci/linux-test-session.sh …` → PASS.

- [ ] **Step 5: Commit** — `feat(linux): system title bar layout with the back button in the rail and the player`

### Task 9: Check it in the VM, document, record what's left

**Files:**
- Create: `docs/superpowers/notes/2026-11-22-linux-runs-deferred.md`
- Modify: `CONTRIBUTING.md` (a "Building and testing on Linux" section: `libmpv2`, `gnome-keyring`/`dbus`,
  `build/ci/linux-test-session.sh`, `--artifacts-path`, WSL for Windows developers)

- [ ] **Step 1: Build and copy to the VM**

```bash
dotnet publish src/Matinee.App -c Release -r linux-x64 --self-contained -o artifacts/linux-x64
tar -czf artifacts/Matinee-linux-x64.tar.gz -C artifacts linux-x64
scp -i ~/.ssh/matinee_vm_ed25519 artifacts/Matinee-linux-x64.tar.gz mate@192.168.72.128:~
```
In the VM (over SSH): unpack to `~/matinee`, `chmod +x ~/matinee/linux-x64/Matinee`, start it in the owner's session
with the env `~/spike-run.sh` sets. Check the log (`~/.local/share/Matinee/logs`) and the console for errors.

- [ ] **Step 2: Owner's manual checks** (owner at the VM; Claude runs, reads logs and X11 properties over SSH):
sign in → restart → still signed in (GNOME Keyring); browse; play a Jellyfin title (direct stream with header
auth); seek; audio/subtitle switch; seek-bar previews; fullscreen in/out (F11, double-click, Esc); pin on top;
controls and cursor hide; screen doesn't blank during a 10+ min playback (keep-awake); resume position; close while
playing; close while the window is minimized (Review Focus 2); window placement restored on restart; rail back
button; player back arrow; fonts look right; a single, native title bar.
Plus a short Windows pass (owner): the app starts, plays, title bar and window title unchanged.

- [ ] **Step 3: Record** results and anything not fixed in `docs/superpowers/notes/2026-11-22-linux-runs-deferred.md`
(status line at the top; each item: what, where `file:line`, what the user notices, fix idea), per the repo's
CLAUDE.md. Fix what the owner reports as broken before the PR, or record it there with the owner's OK.

- [ ] **Step 4: Commit** — `docs: Linux build/test notes; PR 1 manual check results and deferred items`
