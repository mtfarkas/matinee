# Matinee Settings, Performance and Packaging Implementation Plan (plan 4 of 4)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Finish v1: a Settings page for everything the design lists, a measured performance pass against the four "snappy" targets, and a portable Windows build that runs on a machine without .NET. Along the way, fix the deferred review minors that touch the same code.

**Architecture:**
- **Core:** settings gain the skip-intro chapter keywords and clamping, and `SettingsStore` gains a serialized read-modify-write (`UpdateAsync`), so the Settings page and the player never overwrite each other's changes.
- **App:** a `SettingsViewModel`/`SettingsView` replaces the account-only page. A small `Diagnostics` area adds an opt-in startup trace and a `--perf-probe` mode that measures startup, scrolling and memory on a real library and writes the numbers to a file.
- **Packaging:** `build/publish.ps1` makes a self-contained, ReadyToRun `win-x64` folder and zip, with libmpv, an app icon, the license and third-party notices.

**Tech Stack:** .NET 10, C#, Avalonia 12.1.6, CommunityToolkit.Mvvm 8.4.2, libmpv (pinned), xUnit (2 for Core/Jellyfin/Mpv, v3 for App), PowerShell (Windows PowerShell 5.1 compatible) for the publish script.

**Spec:** `docs/superpowers/specs/2026-11-17-matinee-design.md`

**Inputs:**
- Plans 1–3, merged to `main` (`e8e3920`).
- Deferred minors from plan 2 (`docs/superpowers/notes/2026-11-17-plan2-feedback.md`) and plan 3 (its final review). **Decided by the user (2026-11-18):** plan 4 folds in only the minors related to what it changes; the rest stay logged.

## Calls made in this plan (reviewable, not the user's)

- **Packaging is a portable zip:** a self-contained folder (no .NET needed), published ReadyToRun, zipped as `Matinee-{version}-win-x64.zip`. No installer and no auto-update in v1: the design allows "minimal", and the GitHub repo is private, so a release-based updater couldn't fetch without a token. The About section shows the version.
- **Version** goes to 0.4.0. Calling it 1.0 is left to the user.
- **App icon:** a flat rounded square in `Accent` (`#F0B44C`) with a play triangle in `OnAccent` (`#111318`), generated once from code and committed as `.ico`.
- **Settings apply from the next video.** The page saves each change at once; the player reads settings when a video starts. That's said on the page.
- **Skip-intro chapter keywords become settings** (the design calls the list "small configurable"). They're edited as comma-separated text and applied when the field loses focus.
- **"Visible hitch" means a frame longer than 50 ms.** The scrolling target passes with no such frame and a 95th-percentile frame of 20 ms or less while scrolling a 1,000+ item library end to end.
- **"RAM" means the process working set**, measured after browsing Home and scrolling a whole library, with no video having played.
- **The two playback targets are already met.** "Seeking within an already-buffered range feels instant" and "Track switches don't restart playback" passed the user's plan 3 acceptance checks (items 1 and 3), so this plan doesn't re-measure them.
- **Measurements run on the user's PC**, which is faster than "mid-range" (RTX 4080 SUPER). To leave headroom, cold start must come in at 1.0 s or less there, not 1.5 s.

## Global Constraints

- **Build settings (from plans 1–3):**
  - `net10.0`, `Nullable` enabled, `TreatWarningsAsErrors`.
  - Library projects are `IsAotCompatible`.
  - The App uses compiled bindings and the hand-written composition root (no reflection, no DI container).
- **Settings in the design (exact list):**
  - seek step;
  - autoplay next on or off;
  - default audio and subtitle languages;
  - subtitle size;
  - hardware decoding on or off (passed through to mpv `hwdec`);
  - server and account.

  Plus, from the design's other sections: the skip-intro chapter keyword list, and the network cache size ("configurable, with sensible defaults").
- **Performance targets (exact, from the design):**
  - Cold start: under 1.5 s to an interactive Home with a warm image cache, on a mid-range PC.
  - RAM: under 150 MB while browsing, not counting mpv's video buffers during playback.
  - Scrolling: smooth (no visible hitches) through a library of 1,000+ posters.
  - Seeking: a seek within an already-buffered range feels instant. Track switches don't restart playback.
  - "Trimming and NativeAOT are optional later polish": not in this plan.
- **Local data** stays in `%LOCALAPPDATA%\Matinee`. Diagnostics files (`trace.log`, `perf-probe.json`) go there too, and are written only when asked for. They never contain the token, the server address or user names.
- **libmpv** stays pinned (`libmpv-2.dll` sha256 `88504ee5560942a955405e99dfb5971368e4cf851321f36565bf2a667271db1b`). Distributing it means distributing GPL code: the zip carries the GPL notice and where the source is.
- **No new runtime dependencies.** The publish script uses only the .NET SDK and built-in PowerShell cmdlets (`Compress-Archive`, `Get-FileHash`).
- **Theme:** plan 2's tokens. Settings uses the existing card look (`Surface`, `CardRadius`, `title`/`caption` text). Toggles are Fluent `ToggleSwitch`es restyled with `Accent`.

## Review Focus

1. **An old or hand-edited `settings.json` with out-of-range values** (seek step 0 or −5, cache −1, subtitle scale 40, volume 300, an empty keyword list written as `null`).
   - Expected: each value is clamped into range on load; the app never crashes and never shows "libmpv-2.dll is missing or broken."
   - Pinned in Task 1 (`OutOfRangeValuesAreClamped`).
2. **Two writers to `settings.json` at once:** the Settings page saving a change while the player saves the volume as it closes.
   - Expected: both changes survive.
   - Pinned in Task 1 (`ConcurrentUpdatesKeepBothChanges`) and Task 2 (`PageSaveDoesNotRevertTheVolume`).
3. **A stored default language that isn't in the picker's list** (`"tlh"`, a code from an older version).
   - Expected: it shows as its code, stays selected, and isn't silently reset.
   - Pinned in Task 2 (`UnknownStoredLanguageIsKeptAndShown`).
4. **The published build on a PC without the .NET runtime and without the repo's `lib\mpv`.**
   - Expected: the zip runs as is; libmpv is inside it with the pinned hash.
   - Pinned in Task 6 (the publish script's own verification, plus `PublishOutputCarriesPinnedLibmpv`).
5. **Keyword input with odd spacing, case and empty entries** (`" OP, ,Opening ,op "`).
   - Expected: it's stored as `["op", "opening"]`. A cleared field means "none", and Reset brings back the defaults.
   - Pinned in Task 2 (`KeywordsAreTrimmedLowercasedAndDeduplicated`).

---

### Task 1: Settings model: keywords, clamping and serialized updates

**Files:**
- Modify: `src/Matinee.Core/Settings/AppSettings.cs`, `src/Matinee.Core/Settings/SettingsStore.cs` (and the internal `SettingsFile` in it)
- Modify: `src/Matinee.Core/Playback/PlaybackSession.cs` (keywords from settings)
- Modify: `src/Matinee.App/Features/Player/PlayerViewModel.cs` (`SaveVolumeAsync` uses `UpdateAsync`)
- Test: `tests/Matinee.Core.Tests/SettingsStoreTests.cs`, `tests/Matinee.Core.Tests/PlaybackSessionTests.cs`

**Interfaces:**
- Consumes: `ChapterKeywords` and `SegmentDetector` (plan 1); `SettingsFile` (plan 3).
- Produces:
```csharp
// AppSettings gains:
IReadOnlyList<string> IntroKeywords { get; init; } = ChapterKeywords.Default.Intro;
IReadOnlyList<string> OutroKeywords { get; init; } = ChapterKeywords.Default.Outro;
ChapterKeywords ChapterKeywords => new(IntroKeywords, OutroKeywords);   // computed; SettingsFile stores the two lists
static class SettingsLimits {   // namespace Matinee.Core.Settings
  const int MinSeekStep = 1, MaxSeekStep = 600, MinCacheMiB = 32, MaxCacheMiB = 4096;
  const double MinSubtitleScale = 0.5, MaxSubtitleScale = 3.0;
}
// SettingsStore gains (one SemaphoreSlim per store instance; Load + modify + SaveAsync inside it):
Task<AppSettings> UpdateAsync(Func<AppSettings, AppSettings> change, CancellationToken ct);
```
- **`SettingsFile.ToSettings` rules:**
  - clamp `SeekStepSeconds`, `CacheMiB`, `SubtitleScale` to `SettingsLimits`, and `Volume` to 0–100;
  - `IntroKeywords`/`OutroKeywords` null → the defaults; an empty list stays empty ("none");
  - every keyword is trimmed and lowercased, and empty entries are dropped.
- **`PlaybackSession`:** resolves segments with `_settings().ChapterKeywords` instead of `ChapterKeywords.Default`.

- [ ] **Step 1: Write failing tests:**
  - `OutOfRangeValuesAreClamped` (Review Focus 1): a file with `"SeekStepSeconds": 0, "CacheMiB": -1, "SubtitleScale": 40, "Volume": 300` loads 1, 32, 3.0, 100.
  - `KeywordsRoundTripAndNullMeansDefault`: `["op"]` round-trips; `"IntroKeywords": null` loads `ChapterKeywords.Default.Intro`; `[]` loads empty.
  - `ConcurrentUpdatesKeepBothChanges` (Review Focus 2): `Task.WhenAll` of 20 `UpdateAsync` calls, half setting `Volume = i`, half toggling `AutoplayNext`. The final file has the last values of both, and no call throws (the `.tmp` file is never shared).
  - `PlaybackSessionTests.SegmentsUseConfiguredKeywords`: settings with `IntroKeywords = ["prologue"]` and a chapter "Prologue" → an Intro segment; with the defaults → none.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.Core.Tests --filter "SettingsStoreTests|SegmentsUseConfiguredKeywords"`. Expected: FAIL (does not compile).
- [ ] **Step 3: Implement** the members, `SettingsLimits`, the clamping in `ToSettings` and `UpdateAsync`. `PlayerViewModel.SaveVolumeAsync` becomes `UpdateAsync(s => s with { Volume = volume })`, keeping its catch of `IOException`/`UnauthorizedAccessException`.
- [ ] **Step 4: Run** `dotnet test Matinee.slnx`. Expected: all PASS.
- [ ] **Step 5: Commit** `feat(core): configurable chapter keywords, clamped settings, serialized settings updates`

---

### Task 2: The Settings page

**Files:**
- Create: `src/Matinee.App/Features/Settings/SettingsViewModel.cs`, `SettingsView.axaml(.cs)`, `src/Matinee.App/Formatting/LanguageNames.cs`
- Delete: `src/Matinee.App/Features/Settings/AccountViewModel.cs`, `AccountView.axaml(.cs)` (their account section and sign-out move into Settings)
- Modify: `src/Matinee.App/Features/Shell/ShellViewModel.cs` (the Settings rail item creates `SettingsViewModel`), `src/Matinee.App/Navigation/ViewLocator.cs`, `src/Matinee.App/Theme/Controls.axaml` (`ToggleSwitch` in `Accent`)
- Test: rename `tests/Matinee.App.Tests/AccountViewModelTests.cs` → `SettingsViewModelTests.cs`, keeping its sign-out tests; extend `ViewSmokeTests.cs`

**Interfaces:**
- Consumes: `SettingsStore.UpdateAsync`, `SettingsLimits`, `AppSettings` (Task 1); `ShellContext` (plan 2); `LanguageCodes.Normalize`.
- Produces:
```csharp
sealed record LanguageOption(string? Code, string Label);   // Code null = "File default" / no language
static class LanguageNames {
  /// Neutral .NET cultures, codes folded to ISO 639-2/B with LanguageCodes.Normalize, "und" dropped,
  /// distinct by code, sorted by English name: e.g. ("eng", "English"), ("hun", "Hungarian"), ("jpn", "Japanese").
  static IReadOnlyList<LanguageOption> All { get; }
  static LanguageOption For(string? code);   // a known code → its option; unknown → (code, code); null → (null, "File default")
}
sealed partial class SettingsViewModel(ShellContext context) : PageViewModel {
  // Playback
  IReadOnlyList<int> SeekStepChoices;  int SeekStepSeconds { get; set; }        // 5, 10, 15, 30, 60 (+ the stored value if different)
  bool AutoplayNext { get; set; }   bool HardwareDecoding { get; set; }
  // Languages
  IReadOnlyList<LanguageOption> AudioLanguages;     LanguageOption AudioLanguage { get; set; }      // "File default" first
  IReadOnlyList<SubtitleMode> SubtitleModes;        SubtitleMode SubtitleMode { get; set; }         // Off, ForcedOnly, Full
  IReadOnlyList<LanguageOption> SubtitleLanguages;  LanguageOption SubtitleLanguage { get; set; }   // "None" first
  // Subtitles and network
  int SubtitleSizePercent { get; set; }   // 50–200 step 10 ↔ SubtitleScale
  IReadOnlyList<int> CacheChoices;  int CacheMiB { get; set; }   // 150, 300, 500, 1000 (+ stored if different)
  // Skip intro
  string IntroKeywordsText { get; set; }  string OutroKeywordsText { get; set; }   // comma-separated
  void CommitKeywords();   IRelayCommand ResetKeywordsCommand { get; }
  // Account (moved from AccountViewModel, same behaviour)
  string ServerName, UserName, ServerAddress;  IAsyncRelayCommand SignOutCommand;
  // About
  string VersionLabel;   // "Matinee 0.4.0"
  Task? PendingSave { get; }   // tests await it
}
static string Labels.SubtitleMode(SubtitleMode mode);   // "Off", "Forced only", "Full"
```
**Behaviour:**
- **Loading:** `OnNavigatedToAsync` loads the settings; setting the properties during the load doesn't save.
- **Saving:** every property change calls `UpdateAsync` with only that member changed (`s => s with { AutoplayNext = value }`). It never writes a whole snapshot back, so a volume saved by the player in between survives (Review Focus 2). Default tracks are saved as `DefaultTracks = s.DefaultTracks with { … }`.
- **Keywords:** split on `,`, trimmed, lowercased, empty entries dropped, de-duplicated; committed on `LostFocus` and Enter. Reset → `ChapterKeywords.Default`.
- **Layout:** one column, max width 640, cards in this order:
  - **Playback:** seek step "10 s", "Play the next episode automatically", "Hardware decoding" with the caption "Turn off if video shows glitches.";
  - **Languages:** "Audio", "Subtitles" mode, "Subtitle language";
  - **Subtitles:** size slider with "100 %";
  - **Network:** "Cache" with "300 MB" and the caption "More helps remote playback; uses memory while a video plays.";
  - **Skip intro and credits:** two text boxes ("Intro chapters", "Credits chapters") and Reset;
  - **Account:** as before;
  - **About:** the version.

  Under the page title: "Changes apply from the next video." in `caption`.

- [ ] **Step 1: Write failing tests** (`ShellFixture`, temp settings dir):
  - `LoadsCurrentSettingsWithoutSaving`: no write happens during the load (the file's last-write time is unchanged).
  - `ChangingAToggleSavesOnlyThatSetting`
  - `PageSaveDoesNotRevertTheVolume` (Review Focus 2): load the page, then the store gets `Volume = 40` from elsewhere, then the page toggles autoplay → the file has `Volume == 40`.
  - `LanguagesSaveIntoDefaultTracks`: picking English audio and Full Hungarian subtitles → `DefaultTracks == ("eng", Full, "hun")`.
  - `FileDefaultAudioSavesNull`
  - `UnknownStoredLanguageIsKeptAndShown` (Review Focus 3): `DefaultTracks.AudioLanguage = "tlh"` → `AudioLanguage == ("tlh", "tlh")`, and it's in `AudioLanguages`.
  - `StoredSeekStepOutsideChoicesIsOffered`: 20 → `SeekStepChoices` contains 20 and it's selected.
  - `SubtitleSizeMapsToScale`: 150 % → `SubtitleScale == 1.5`.
  - `KeywordsAreTrimmedLowercasedAndDeduplicated` (Review Focus 5): `" OP, ,Opening ,op "`, then `CommitKeywords()` → `["op", "opening"]`; `""` → `[]`; Reset → the defaults.
  - `LanguageNamesFoldTerminologyCodes`: `All` contains `("ger", "German")` and not `deu`; `For("xx")` is `("xx", "xx")`.
  - the existing sign-out tests, now against `SettingsViewModel`;
  - `ViewSmokeTests.EveryPageRenders` renders `SettingsViewModel`.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.App.Tests --filter "SettingsViewModelTests|ViewSmokeTests"`. Expected: FAIL.
- [ ] **Step 3: Implement** `LanguageNames`, the VM, the view and the rail wiring. Delete the account page.
- [ ] **Step 4: Run** `dotnet test Matinee.slnx`. Expected: PASS. Then run the app: change each setting, check `settings.json`, play a video, and check that the seek step and subtitle size apply.
- [ ] **Step 5: Commit** `feat(app): settings page`

---

### Task 3: Browsing minors: loading indicator, Ctrl+F, posters across DPI changes

**Files:**
- Modify: `src/Matinee.App/Features/Shell/ShellView.axaml(.cs)`, `src/Matinee.App/Features/Shell/ShellViewModel.cs`, `src/Matinee.App/Features/Search/SearchViewModel.cs`, `SearchView.axaml.cs`, `src/Matinee.App/Images/RemoteImage.cs` (only if Step 1's scaling test fails)
- Test: `tests/Matinee.App.Tests/LayoutBehaviourTests.cs`, `SearchViewModelTests.cs`

**Interfaces:**
- Consumes: `PageViewModel.IsLoading` (plan 2), `ShellViewModel.Select` (plan 2).
- Produces:
  - `SearchViewModel.FocusRequested` (`event Action?`), raised by `ShellViewModel` when Ctrl+F selects Search while it's already selected. `SearchView` focuses and selects `QueryBox` on it.
  - In `ShellView`: a 2-DIP indeterminate `ProgressBar` (class `thin`, `Accent`) along the top of the page area, visible while `Pages.Current.IsLoading`.

- [ ] **Step 1: Write failing tests:**
  - `LoadingPageShowsTheProgressLine`: a page whose load is held through `FakeMediaServer.BeforeCall` → the line is visible; release the load → it's hidden.
  - `CtrlFOnSearchRefocusesTheBox`: on Search with the focus moved to a card, `KeyPress(Ctrl+F)` → `QueryBox` is focused, with its text selected.
  - `ScalingChangeReloadsPostersAtTheNewSize`: a poster shown at render scaling 1.0, then `SetRenderScaling(1.5)` → the loader is asked for the larger bucket (240 rather than 160 for a 150-DIP poster).

  If this last test passes before any change, the plan 2 minor is already fixed: record that in the ledger, keep the test, and don't touch `RemoteImage`.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.App.Tests --filter "LoadingPageShowsTheProgressLine|CtrlFOnSearchRefocusesTheBox|ScalingChangeReloadsPostersAtTheNewSize"`. Expected: the first two FAIL.
- [ ] **Step 3: Implement.** If the scaling test failed: `RemoteImage` refreshes an image when its `TopLevel` raises `ScalingChanged` (subscribe on attach, unsubscribe on detach).
- [ ] **Step 4: Run** `dotnet test Matinee.slnx`. Expected: PASS.
- [ ] **Step 5: Commit** `fix(app): loading line, Ctrl+F refocuses search, posters follow DPI changes`

---

### Task 4: Player minors: seeking back from the end screen, back gestures while playing

**Files:**
- Modify: `src/Matinee.Mpv/MpvPlayer.cs`, `src/Matinee.Core/Playback/PlaybackSession.cs`, `src/Matinee.App/MainWindow.axaml.cs`, `src/Matinee.App/Features/Player/PlayerOverlayWindow.cs`
- Test: `tests/Matinee.Mpv.Tests/MpvPlayerTests.cs`, `tests/Matinee.Core.Tests/PlaybackSessionEpisodeTests.cs`, `tests/Matinee.App.Tests/PlayerIntegrationTests.cs` (`KeyRoutingTests`)

**Interfaces:**
- Consumes: `PlaybackSession`, `PlaybackReporter`, `MpvPlayer` (plan 3).
- Produces: no new public members.

**Rules:**
- **`MpvPlayer`:** when `eof-reached` turns false again after `Ended` (a seek back), the ended flag resets, so the next end raises `Ended` again.
- **`PlaybackSession`:** while `Next` is set (the end screen), a `PlayerState` whose position is more than 5 s before the duration means the user went back.
  - Stop the countdown, clear `Next`, reset `_ended`, and start a fresh reporter (Playing, then Progress), since the end already reported Stopped.
  - Then raise `Changed`.
- **Back gestures while playing:** Alt+Left in `MainWindow` closes the player (`Root.TryGoBack()`, as Esc does when it isn't fullscreen). Mouse XButton1 on the overlay window closes the player too.

- [ ] **Step 1: Write failing tests:**
  - `MpvPlayerTests.EndedFiresAgainAfterSeekingBackFromTheEnd`: a 6 s WAV played to its end → `Ended`; `Seek(1 s)` → the end is reached again → `Ended` a second time.
  - `PlaybackSessionEpisodeTests.SeekingBackFromEndScreenCancelsUpNextAndResumesReporting`: end of E1 → `Next` with a countdown; emit position 60 s → `Next == null`, advancing 30 s loads nothing, and there's a second `Playing(ep1)` report.
  - `KeyRoutingTests.AltLeftWhilePlayingClosesPlayer`
  - `KeyRoutingTests.MouseBackOnOverlayClosesPlayer`: an XButton1 press on a `PlayerOverlayWindow` showing the player → `Root.Player == null`.
- [ ] **Step 2: Run** `dotnet test Matinee.slnx --filter "EndedFiresAgainAfterSeekingBackFromTheEnd|SeekingBackFromEndScreen|AltLeftWhilePlayingClosesPlayer|MouseBackOnOverlayClosesPlayer"`. Expected: FAIL.
- [ ] **Step 3: Implement** per the rules.
- [ ] **Step 4: Run** `dotnet test Matinee.slnx`. Expected: PASS.
- [ ] **Step 5: Commit** `fix: seeking back from the end screen resumes the episode; Alt+Left and mouse back close the player`

---

### Task 5: Measuring tools: startup trace and perf probe

**Files:**
- Create: `src/Matinee.App/Diagnostics/StartupTrace.cs`, `Diagnostics/FrameStats.cs`, `Diagnostics/PerfProbe.cs`
- Modify: `src/Matinee.App/Program.cs`, `App.axaml.cs`, `AppServices.cs`, `src/Matinee.App/Features/Home/HomeViewModel.cs` (or `HomeView`, to mark "home-interactive")
- Test: `tests/Matinee.App.Tests/StartupTraceTests.cs`, `FrameStatsTests.cs`

**Interfaces:**
- Produces (namespace `Matinee.App.Diagnostics`):
```csharp
static class StartupTrace {
  static void Mark(string name);                          // time since process start (Process.StartTime), first mark per name wins
  static IReadOnlyList<(string Name, TimeSpan Elapsed)> Marks { get; }
  static string Format();                                  // "main 41 ms\nservices 88 ms\n…"
  static bool Enabled { get; }                             // MATINEE_TRACE=1, or --perf-probe
}
sealed record FrameSummary(int Frames, double P50Ms, double P95Ms, double MaxMs, int Over50Ms);
static class FrameStats { static FrameSummary Summarize(IReadOnlyList<TimeSpan> intervals); }
sealed class PerfProbe(AppServices services, MainWindow window) { Task RunAsync(); }   // --perf-probe
```
- **Marks, in order:**
  - `main` (`Program.Main`);
  - `services` (`AppServices` created);
  - `window-shown` (`MainWindow.Opened`);
  - `first-frame` (the first `RequestAnimationFrame` after Opened);
  - `home-interactive`: Home's load completed and its next frame rendered, so the Next Up and Continue Watching cards are on screen with cached images.
- **Trace file:** when `Enabled`, `StartupTrace.Format()` is written to `%LOCALAPPDATA%\Matinee\trace.log` at `home-interactive`. Nothing else in it: no server, no user, no token.
- **`PerfProbe.RunAsync`** (needs a saved session):
  1. Wait for `home-interactive`.
  2. Open the library with the largest `TotalCount`.
  3. Scroll its grid from top to bottom: one viewport every 100 ms through the `ScrollViewer` offset. While scrolling, record the frame intervals with a `TopLevel.RequestAnimationFrame` loop.
  4. Go back to Home, wait 2 s, run `GC.Collect()`, then sample `Process.WorkingSet64` and `GC.GetTotalMemory(false)`.
  5. Write `%LOCALAPPDATA%\Matinee\perf-probe.json`: `{ marks, scroll: FrameSummary, items, workingSetMb, managedMb }`.
  6. Close the app.

  Without a saved session it writes `{ "error": "Sign in first." }` and closes.

- [ ] **Step 1: Write failing tests:**
  - `FrameStatsTests.SummarizesPercentilesAndHitches`: intervals of 100 × 16 ms, 4 × 30 ms and 1 × 80 ms → `Frames 105`, `P50 16`, `P95 30`, `Max 80`, `Over50Ms 1`.
  - `FrameStatsTests.EmptyIsZero`.
  - `StartupTraceTests.FirstMarkWinsAndFormatIsOneLinePerMark`.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.App.Tests --filter "FrameStatsTests|StartupTraceTests"`. Expected: FAIL.
- [ ] **Step 3: Implement** the three types and the marks. `Program.Main` parses `--perf-probe`; `App` starts the probe after the main window opens.
- [ ] **Step 4: Run** `dotnet test Matinee.slnx`. Expected: PASS. Then `$env:MATINEE_TRACE=1; dotnet run --project src/Matinee.App -c Release`: `trace.log` appears with five marks.
- [ ] **Step 5: Commit** `feat(app): opt-in startup trace and perf probe`

---

### Task 6: Packaging: icon, notices, publish script

**Files:**
- Create: `src/Matinee.App/Assets/matinee.ico`, `build/publish.ps1`, `THIRD-PARTY-NOTICES.md`, `COPYING.GPL.txt` (the GPL text matching the licence found)
- Modify: `src/Matinee.App/Matinee.App.csproj` (`ApplicationIcon`, `<AvaloniaResource Include="Assets\**" />`, `Version` 0.4.0), `src/Matinee.App/MainWindow.axaml` (`Icon="/Assets/matinee.ico"`), `src/Matinee.Mpv/Matinee.Mpv.csproj` (the libmpv item also gets `CopyToPublishDirectory="PreserveNewest"`), `.gitignore` (`artifacts/` is already ignored; confirm)
- Test: `tests/Matinee.Mpv.Tests/PublishLayoutTests.cs`

**Interfaces:**
- Produces: `build/publish.ps1`, which prints the zip path. Every later plan or release uses it.

**The script (`build/publish.ps1`)** must run in Windows PowerShell 5.1 and in pwsh. It:
1. Reads the version from `src/Matinee.App/Matinee.App.csproj`.
2. Runs `dotnet publish src/Matinee.App/Matinee.App.csproj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -p:DebugType=none -o artifacts/publish/Matinee`.
3. Copies `LICENSE`, `THIRD-PARTY-NOTICES.md`, `COPYING.GPL.txt` and `README.md` into the folder.
4. Verifies:
   - `Matinee.exe` and `libmpv-2.dll` exist;
   - `libmpv-2.dll`'s SHA256 equals the pin;
   - there are no `*.pdb` files;
   - there's no `mpv.log`, `trace.log` or `perf-probe.json`;
   - the libmpv source copy (below) is present in `{MpvDir}\source\`, where `MpvDir` comes from `dotnet msbuild src/Matinee.Mpv -getProperty:MpvDir`. If it's missing: "Keep the libmpv source for this build next to the release: see THIRD-PARTY-NOTICES.md."
   - the GPL text file named in the notices is in the folder.

   Any failure → exit 1 with the reason.
5. Writes `artifacts/Matinee-{version}-win-x64.zip` (overwriting it) and prints its path and size in MB.

**libmpv's actual licence** (this replaces any assumption; the notices state what was found):
- **Ask libmpv.** A one-off check (a throwaway program or test run, not committed) creates an `MpvHandle` and prints `GetString("mpv-configuration")` and `GetString("ffmpeg-version")`. mpv builds as GPL unless configured with `-Dgpl=false`. Record whether `gpl` is on.
- **Read the archive's licence files.** List `lib\mpv\_download\mpv-dev-x86_64-20261111-git-bcde6b93cc.7z` with 7-Zip (`7z l`, then extract any `LICENSE*`/`COPYING*`) if 7-Zip is already installed. Don't install it; if it's missing, ask the user.
- **The result decides the licence line:** GPL-3.0-or-later if any component found is GPL-3 (or `version3`), or if it can't be determined (the stricter label: GPL-3's duties cover GPL-2's here). GPL-2.0-or-later only if everything found says so.
- Record the evidence in the notes file (Task 7) and in the commit message.

**The libmpv source copy** (the GPL asks that the corresponding source be available to whoever gets the zip, and shinchiro prunes builds after about a month, so upstream links alone won't last):
- **Ask the user before downloading.** Then fetch the mpv source at commit `bcde6b93cc` (GitHub's tarball of that commit) and shinchiro's `mpv-winbuild-cmake` at tag `20261111` (the build scripts, which pin the bundled libraries' versions).
- Store both in `lib\mpv\source\` (git-ignored with `lib/`) with a `SHA256SUMS.txt`. They're kept alongside releases, not committed.

**`THIRD-PARTY-NOTICES.md`** covers:
- **libmpv:** the licence found above, as built by shinchiro mpv-winbuild-cmake, release `20261111`, mpv commit `bcde6b93cc`.
  - Where the source is: upstream (`https://github.com/mpv-player/mpv`, `https://github.com/shinchiro/mpv-winbuild-cmake`), plus a written offer to provide the kept copy on request, for at least three years, from the contact in the README.
  - That this zip, because it carries libmpv, is distributed under that GPL's terms; that Matinee's own source stays MIT; and that you may replace `libmpv-2.dll` with your own build.
  - The full GPL text ships as `COPYING.GPL.txt` in the zip.
- **Avalonia, CommunityToolkit.Mvvm, SkiaSharp, HarfBuzzSharp:** MIT, each with its copyright line and license link.

**The icon:** 16, 24, 32, 48, 64 and 256 px PNG frames packed into one `.ico`, drawn from code once (a throwaway program in the scratchpad, as in plan 3's render checks) and committed. The design is a 256-px rounded square (radius 56) in `#F0B44C`, with a centred play triangle in `#111318` (vertices at 38 %, 30 %; 38 %, 70 %; 72 %, 50 %).

- [ ] **Step 1: Write the failing test** `PublishLayoutTests.PublishOutputCarriesPinnedLibmpv` (Review Focus 4). It runs `dotnet publish src/Matinee.Mpv/Matinee.Mpv.csproj -c Release -o <temp>` (a library publish is enough to prove the item flows to publish output) and asserts `libmpv-2.dll` is there with the pinned hash. Mark it `[Trait("Category", "Publish")]` because it takes a few seconds.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.Mpv.Tests --filter PublishOutputCarriesPinnedLibmpv`. Expected: FAIL (the DLL is missing from the publish output).
- [ ] **Step 3: Implement.** Determine libmpv's licence and keep the source copy (asking before the download), then the csproj changes, the icon, the notices and the script. `publish.ps1` also copies `COPYING.GPL.txt`.
- [ ] **Step 4: Run** `dotnet test Matinee.slnx` (PASS), then `powershell -File build/publish.ps1`. Expected: it prints `artifacts/Matinee-0.4.0-win-x64.zip` and a size. Then unzip it to a temp folder outside the repo and start `Matinee.exe` from there: it opens, the window and taskbar show the icon, and a video plays.
- [ ] **Step 5: Commit** `build: portable self-contained package with icon and third-party notices`

---

### Task 7: Measure against the targets, then the docs

**Files:**
- Create: `docs/superpowers/notes/2026-11-18-perf-pass.md` (the numbers)
- Modify: `README.md` (Settings, installing from the zip, the publish script, measuring), `docs/superpowers/notes/2026-11-17-plan2-feedback.md` (mark the folded-in minors done)

This task measures and records. It changes code only for trivial misses: a single obvious cause with a one-file fix, each with a test or a before/after measurement. Anything bigger stops the task.

- [ ] **Step 1: Cold start, warm image cache.** Using the published folder from Task 6: start `Matinee.exe` once to warm the image cache, close it, then run it five times with `MATINEE_TRACE=1`, closing it each time. Record the `home-interactive` times. Target: median ≤ 1.0 s on this PC (see Calls).
- [ ] **Step 2: Scrolling and memory.** Run `Matinee.exe --perf-probe` three times. Record `scroll` and `workingSetMb` from each `perf-probe.json`. Targets: `Over50Ms == 0`, `P95Ms ≤ 20`, `items ≥ 1000` (if the largest library is smaller, record that the 1,000+ target couldn't be exercised), and `workingSetMb < 150`.
- [ ] **Step 3: Write the notes file:** the machine, the build (commit, Release, ReadyToRun), each run's numbers, and pass or miss per target.
  - **All pass:** go to Step 4.
  - **A target misses:** stop and report the numbers and the suspected causes to the user before changing anything, unless the miss is trivial as defined above.
- [ ] **Step 4: Update the README and the notes**, as listed in Files.
- [ ] **Step 5: Commit** `docs: performance pass results; README for settings and packaging`
