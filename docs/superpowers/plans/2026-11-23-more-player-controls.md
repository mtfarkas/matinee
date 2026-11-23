# More player controls — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:executing-plans. Steps use checkbox (`- [ ]`) syntax.

**Goal:** Chapter keys and buttons, percent seek, track cycling, key help and auto-skip in the player (issue #36).

**Spec:** `docs/superpowers/specs/2026-11-23-more-player-controls-design.md`

## Global Constraints

- Don't use `I` (issue #37). Keep `PlayerKeys.Map(Key, KeyModifiers)` working as it is for callers and tests.
- New UI in new files where reasonable (`KeyHelpView`); additive edits elsewhere.
- Every key test in `PlayerKeysTests`; behaviour tests in `PlayerViewModelTests` / `PlaybackSessionTests`.

### Task 1: Key table and help

**Files:** `PlayerKeys.cs`, `tests/Matinee.App.Tests/PlayerKeysTests.cs`

- [ ] Tests: PageUp/PageDown, D0–D9 and NumPad0–9, S, A, Shift+OemQuestion, symbol `?`; every binding shows up in
  `Help()`; digits collapse to "0–9"; an undescribed command falls back to its split name.
- [ ] `PlayerKeyBinding` table, `Map` over it, `Describe`, `KeyName`, `Help()`.

### Task 2: View model commands

**Files:** `PlayerViewModel.cs`, `tests/Matinee.App.Tests/PlayerViewModelTests.cs`

- [ ] Tests: chapter next/previous (3 s rule, notes, no chapters), percent seek, S/A cycling with memory save and notes,
  key help toggle and Esc order.
- [ ] Implement; `HasChapters`, `IsKeyHelpOpen`, `KeyHelp`.

### Task 3: Auto-skip

**Files:** `AppSettings.cs`, `SettingsStore.cs`, `PlaybackSession.cs`, `PlayerViewModel.cs`, Settings page, tests.

- [ ] Tests: setting round-trip and unknown-value fallback; session skips once per item by mode, raises `AutoSkipped`,
  undo seeks back without re-skipping; view model shows "Skipped intro" with undo and clears it after 5 s.
- [ ] Implement, plus the Settings row.

### Task 4: Overlay UI

**Files:** `PlayerOverlayView.axaml`, `KeyHelpView.axaml(.cs)`, `PlayerOverlayWindow.cs`, `Icons.axaml`

- [ ] Chapter buttons, key help button and card, skipped note with Undo; pass `KeySymbol` to `HandleKey`.

### Task 5: Docs

- [ ] README key table and features; deferred note with manual checks and the playback speed decision.
