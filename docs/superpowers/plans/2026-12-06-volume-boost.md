# Volume Boost Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let the player's volume go from 0% to 150% (software gain, like VLC), remembered across playbacks as today.

**Architecture:** One constant in `Matinee.Core` replaces every hard-coded 100 ceiling: mpv's `volume-max` option and
`SetVolume` clamp, the settings-load clamp, the test fake, and the overlay slider's `Maximum`.

**Tech Stack:** .NET 10, Avalonia 12, libmpv, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-06-volume-boost-design.md`

## Global Constraints

- Ceiling is exactly 150 (`PlayerVolume.Max`); floor stays 0. No hard-coded 100 or 150 for volume anywhere else.
- Up/Down key step stays 5 (`PlayerViewModel.VolumeStep`).
- The volume is saved and restored exactly as today, boosted or not — no capping on start.
- No new settings, filters (`af`) or OSD.
- `PlayerOverlayView.axaml` becomes UTF-8 without BOM, CRLF line endings kept.

## Review Focus

- A saved boosted volume (e.g. 140) must load back as 140, not be clamped to 100 — pinned in Task 1.
- Dragging the slider above 100 must reach the player (the `OnVolumeChanged` path, not only keys) — pinned in Task 1.
- Up at 150 must stay at 150, not overshoot to 155 — pinned in Task 1.
- mpv must actually accept 150 (the `volume-max` option, not just our clamp) — pinned in Task 2 against real libmpv.
- The slider must still show the player's real value after a key press above 100 (binding range) — checked by hand in Task 3.

---

### Task 1: Shared ceiling in Core, settings and the fake player

**Files:**
- Create: `src/Matinee.Core/Playback/PlayerVolume.cs`
- Modify: `src/Matinee.Core/Playback/IPlayer.cs:78` (doc comment on `SetVolume`: "Clamped to 0–`PlayerVolume.Max`.")
- Modify: `src/Matinee.Core/Settings/SettingsStore.cs:127` (clamp to `PlayerVolume.Max`)
- Modify: `src/Matinee.Core/Settings/AppSettings.cs:36` (doc: "0–150; above 100 is a software boost")
- Modify: `tests/Matinee.Core.Tests/Fakes/FakePlayer.cs:56` (clamp to `PlayerVolume.Max`)
- Test: `tests/Matinee.Core.Tests/SettingsStoreTests.cs`, `tests/Matinee.App.Tests/PlayerViewModelTests.cs`

**Interfaces:**
- Produces: `public static class PlayerVolume { public const int Max = 150; }` in namespace `Matinee.Core.Playback`,
  with a one-line doc comment (above 100 is software gain and can clip).

- [ ] **Step 1: Write the failing tests**

In `SettingsStoreTests.OutOfRangeValuesAreClamped` change the volume assertion to `Assert.Equal(150, settings.Volume);`
(the file still holds `"Volume": 300`). Add:

```csharp
[Fact]
public async Task BoostedVolumeRoundTrips()
{
    var store = new SettingsStore(_dir);
    await store.SaveAsync(AppSettings.Default with { Volume = 140 }, CancellationToken.None);
    Assert.Equal(140, new SettingsStore(_dir).Load().Volume);
}
```

In `PlayerViewModelTests` add:

```csharp
[Fact]
public async Task VolumeKeysBoostPastHundredAndClampAtMax()
{
    var vm = await Started();
    Emit(s => s with { Volume = 145 });
    vm.HandleKey(Key.Up, KeyModifiers.None);
    Assert.Equal(150, _player.State.Volume);
    vm.HandleKey(Key.Up, KeyModifiers.None);
    Assert.Equal(150, _player.State.Volume);
    Assert.Equal(150, vm.Volume);
}

[Fact]
public async Task SliderAboveHundredReachesThePlayer()
{
    var vm = await Started();
    vm.Volume = 130;
    Assert.Equal(130, _player.State.Volume);
}
```

The existing `VolumeKeysStepByFiveAndClamp` assumed a 100 ceiling (98 → Up → 100). Rename it `VolumeKeysStepByFive`
and change its assertions: Up from 98 gives 103, then Down gives 98 (both on `_player.State.Volume` and `vm.Volume`);
keep the mute part.

- [ ] **Step 2: Run the tests to see them fail**

Run: `dotnet test tests/Matinee.Core.Tests --filter "FullyQualifiedName~SettingsStoreTests"` and
`dotnet test tests/Matinee.App.Tests --filter "FullyQualifiedName~PlayerViewModelTests.Volume|FullyQualifiedName~PlayerViewModelTests.Slider"`
Expected: FAIL — volume comes back as 100 / clamped at 100.

- [ ] **Step 3: Add `PlayerVolume.Max` and use it in `SettingsStore`, `FakePlayer`; update the two doc comments**

- [ ] **Step 4: Run the same tests; expect PASS**

- [ ] **Step 5: Commit**

```bash
git add src/Matinee.Core tests/Matinee.Core.Tests tests/Matinee.App.Tests
git commit -m "feat(player): allow volume up to 150% in core and settings"
```

### Task 2: mpv accepts the boost

**Files:**
- Modify: `src/Matinee.Mpv/MpvPlayer.cs:114` (`("volume-max", PlayerVolume.Max.ToString(CultureInfo.InvariantCulture))`)
- Modify: `src/Matinee.Mpv/MpvPlayer.cs:187` (`Math.Clamp(percent, 0, PlayerVolume.Max)`)
- Test: `tests/Matinee.Mpv.Tests/MpvPlayerTests.cs`

**Interfaces:**
- Consumes: `PlayerVolume.Max` from Task 1.

- [ ] **Step 1: Write the failing test** (real libmpv, same setup as `PauseAndSeekUpdateState`)

```csharp
[Fact]
public async Task VolumeBoostsUpToMaxAndClampsAbove()
{
    await using var player = CreatePlayer();
    await player.LoadAsync(Media(), CancellationToken.None).WaitAsync(Timeout);

    player.SetVolume(150);
    await Wait.Until(() => player.State.Volume == 150, "volume 150");
    player.SetVolume(400);
    await Task.Delay(200);
    Assert.Equal(150, player.State.Volume);
}
```

- [ ] **Step 2: Run it; expect FAIL** (volume stays at 100 because mpv rejects >`volume-max`)

Run: `dotnet test tests/Matinee.Mpv.Tests --filter "FullyQualifiedName~VolumeBoostsUpToMaxAndClampsAbove"`

- [ ] **Step 3: Change the option and the clamp**

- [ ] **Step 4: Run it; expect PASS**

- [ ] **Step 5: Commit**

```bash
git add src/Matinee.Mpv tests/Matinee.Mpv.Tests
git commit -m "feat(player): let mpv amplify up to 150%"
```

### Task 3: Overlay slider to 150 with a 100% tick; file to UTF-8

**Files:**
- Modify: `src/Matinee.App/Features/Player/PlayerOverlayView.axaml:76` (encoding only) and `:344-345` (slider)

**Interfaces:**
- Consumes: `PlayerVolume.Max` from Task 1, via `{x:Static}` with an `xmlns:pb="using:Matinee.Core.Playback"`.

- [ ] **Step 1: Convert the file to UTF-8 (no BOM), as its own commit**

Re-encode from Windows-1252 (its only non-ASCII byte is `0xD7` = `×` on line 76), keeping CRLF. Verify:
`file src/Matinee.App/Features/Player/PlayerOverlayView.axaml` reports UTF-8, and `git diff --stat` shows one line changed.

```bash
git add src/Matinee.App/Features/Player/PlayerOverlayView.axaml
git commit -m "chore(player): save the overlay view as UTF-8"
```

- [ ] **Step 2: Slider `Maximum="{x:Static pb:PlayerVolume.Max}"`, a tick at 100, tooltip showing the percent**

Tick: `Ticks="100"` with `TickPlacement="BottomRight"` (or a style equivalent) — whatever reads well on the dark
overlay; it must not change the bar's height in the row. Add `ToolTip.Tip` bound to `Volume` with a `{0}%` format.

- [ ] **Step 3: Build and check by hand**

Run: `dotnet build` — expected: 0 warnings, 0 errors (warnings fail the build). Then run the app, play something:
drag the slider to the end → 150%, audibly louder than 100%; Up/Down move the thumb; the 100 tick sits at two thirds;
close and reopen a video → volume restored at the boosted level.

- [ ] **Step 4: Run all tests**

Run: `dotnet test` — expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add src/Matinee.App/Features/Player/PlayerOverlayView.axaml
git commit -m "feat(player): volume slider goes to 150% with a mark at 100%"
```
