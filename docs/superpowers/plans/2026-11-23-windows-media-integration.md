# Windows media integration — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** The media flyout, media keys and taskbar thumbnail buttons drive the player (issue #32).

**Architecture:** `PlayerKeys` maps the extra media keys; `PlayerViewModel` runs every command through one `Execute`
and gates media commands with `MediaCommandGate`; `MediaControlsBridge` follows the view model and drives an
`IMediaControls`; `WindowsMediaControls` implements it with SMTC (`SystemMediaControls`, raw WinRT) and the taskbar
(`ThumbBar`, `ITaskbarList3`). `AppServices` attaches a bridge to each player when media controls exist.

**Tech Stack:** .NET 10, Avalonia 12, CommunityToolkit.Mvvm, SkiaSharp, xUnit v3, FakeTimeProvider.

**Spec:** `docs/superpowers/specs/2026-11-23-windows-media-integration-design.md`

## Global Constraints

- The app stays `net10.0`; Windows code under `src/Matinee.App/Platform/Windows/`, `[SupportedOSPlatform("windows")]`.
- Every `IMediaControls` member and event runs on the UI thread; SMTC's worker-thread callback is posted.
- A failure in Windows' media controls never breaks playback: it's logged and that part turns off.
- Keep `PlayerViewModel` changes small (issue #33 works next door).

## Review Focus

- A media key that reaches both the window and SMTC acts once (gate test).
- The flyout clears when the player closes, including a failed start (bridge tests).
- An artwork load that finishes after the item changed doesn't show the old picture (bridge test).
- COM lifetimes in `SystemMediaControls` / `ThumbBar`: every pointer released once; the delegate's GCHandle freed.

---

### Task 1: Keys and commands

**Files:** `src/Matinee.App/Features/Player/PlayerKeys.cs`, `tests/Matinee.App.Tests/PlayerKeysTests.cs`

- [ ] Tests: MediaNextTrack → NextEpisode, MediaStop → Stop, MediaPreviousTrack → Restart; `IsMediaKey` true for the
  four media keys only.
- [ ] Add `Stop`, `Restart`, `Play`, `Pause` to `PlayerCommand`; map the keys; add `IsMediaKey`.

### Task 2: Media command gate

**Files:** `src/Matinee.App/Features/Player/MediaCommandGate.cs`, `tests/Matinee.App.Tests/MediaCommandGateTests.cs`

- [ ] Tests: same command from the other source within 500 ms dropped; same source allowed; after 500 ms allowed;
  Play/Pause/TogglePause count as one; different commands don't block each other.
- [ ] Implement over `TimeProvider`.

### Task 3: View model

**Files:** `PlayerViewModel.cs`, `tests/Matinee.App.Tests/PlayerViewModelTests.cs`

- [ ] Tests: `HandleMediaCommand(Play/Pause)` idempotent; `Restart` seeks to 0; `Stop` closes; media key then the same
  command from Windows within 500 ms acts once; `CurrentItem` follows episode switches.
- [ ] `Execute(PlayerCommand)` shared by `HandleKey` and `HandleMediaCommand`; `CurrentItem` observable.

### Task 4: Bridge

**Files:** `src/Matinee.App/Platform/IMediaControls.cs`, `src/Matinee.App/Features/Player/MediaControlsBridge.cs`,
`tests/Matinee.App.Tests/MediaControlsBridgeTests.cs`

- [ ] Tests (fake controls): nothing shown while loading; shown after start with text for episode/movie; pause/next
  state follow; artwork shown when loaded, stale artwork ignored; cleared on close (and on failed start); buttons map
  to commands.
- [ ] Implement; `ImageLoader.GetBytesAsync` for the artwork bytes (test in `ImageLoaderTests`).

### Task 5: Windows

**Files:** `Platform/Windows/WinRt.cs`, `SystemMediaControls.cs`, `ThumbBar.cs`, `ThumbBarIcons.cs`,
`WindowsMediaControls.cs`, `Win32.cs`; tests `SmtcIidTests.cs` (IID derivation, every OS), `ThumbBarTests.cs`
(`[WindowsFact]`: struct layout, icon rendering).

- [ ] SMTC wrapper (verified with the scratch harness, see the spec).
- [ ] Taskbar buttons: add after `TaskbarButtonCreated`, update on state changes, hide on clear, clicks via
  `WM_COMMAND`/`THBN_CLICKED` through Avalonia's wndproc hook.
- [ ] `WindowsMediaControls`: lazy creation, diffed display updates, errors logged and the part disabled.

### Task 6: Wiring and docs

- [ ] `App.axaml.cs` creates `WindowsMediaControls` for the main window; `AppServices.CreatePlayer` attaches a bridge.
- [ ] README features and key table; deferred note with the owner's manual checks; mark player-controls deferred
  minor 4 (next-track key) done.
