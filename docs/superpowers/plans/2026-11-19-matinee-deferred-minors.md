# Matinee Deferred Minors Implementation Plan (plan 5)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fix all 22 minors deferred by the final reviews of plans 2–4, each with a test that fails first where the defect can be reproduced.

**Architecture:** No new features and no new projects. Fixes stay in the files that own the behaviour. Three small seams are extracted only where a Win32 or timing behaviour can't be tested otherwise:
- `PostThrottle` (mpv state posting);
- `ActivationTracker` (the overlay's activation flag);
- an injectable join timeout in `MpvPlayer`.

**Tech Stack:** .NET 10, C#, Avalonia 12.1.6, CommunityToolkit.Mvvm 8.4.2, libmpv (pinned), xUnit (2 for Core/Jellyfin/Mpv, v3 for App), Microsoft.Extensions.TimeProvider.Testing, PowerShell 5.1/7 for `build/publish.ps1`.

**Spec:** `docs/superpowers/specs/2026-11-17-matinee-design.md`

**Inputs:** the plan 2 minors in `docs/superpowers/notes/2026-11-17-plan2-feedback.md`, and the minors deferred by the final reviews of plans 3 and 4. The numbers (#1–#22) are the list the user saw on 2026-11-19:
- **#1–#8, plan 2:**
  - #1 image cache races;
  - #2 root factories off the UI thread;
  - #3 unobserved fire-and-forget faults;
  - #4 a Quick Connect timeout stops polling;
  - #5 dead placeholder view models;
  - #6 a weak startup test;
  - #7 catch and dispose gaps;
  - #8 the ComboBox teardown check.
- **#9–#15, plan 3:**
  - #9 a stale clock after quick seeks;
  - #10 a slow segment fetch delays Playing;
  - #11 a sticky activation flag;
  - #12 the mpv destroy fallback;
  - #13 saving the volume writes every default;
  - #14 unescaped URLs;
  - #15 a weak countdown race test.
- **#16–#22, plan 4:**
  - #16 a seek back during the end report;
  - #17 keyword edits lost;
  - #18 publish script fragilities;
  - #19 perf probe library choice and hang;
  - #20 an out-of-enum subtitle mode;
  - #21 a leftover `.tmp`;
  - #22 a misplaced doc comment.

## Calls made in this plan (reviewable, not the user's)

- **Background faults:** a fire-and-forget task that faults is reported through the same handler as dispatcher exceptions (`AppServices.HandleUnhandled`, the notice "Something went wrong."). Cancellations are ignored.
- **Sparse `settings.json`:** a member equal to its default isn't written. So a file only pins what the user changed, and later default changes reach them.
- **Keyword fields commit when the page is left** (rail switch, Ctrl+F, closing the window), not just on focus loss or Enter, and only when the text changed. On window close this is best effort: the save is started, not awaited.
- **mpv destroy without a join:** if mpv's event thread hasn't stopped within 5 s, `DisposeAsync` returns, and destroying the handle waits in the background for the thread. It never runs while the thread may still be inside `mpv_wait_event`.
- **The startup test:** it proves "no network before the first frame" by running only the dispatcher work at Render priority and above, then everything. Its name says what it checks.
- **#9** didn't reproduce against real mpv. It's fixed at the source anyway (a trailing post when a position update is throttled), with a deterministic test on the extracted throttle.
- **#15** is a test-only change: the code already handles the race by inspection. The new test pins it and is expected to pass on the current code.

## Global Constraints

- **Build settings:** `net10.0`, `Nullable` enabled, `TreatWarningsAsErrors`. Library projects are `IsAotCompatible`. The App keeps compiled bindings and the hand-written composition root.
- **No behaviour from the spec changes.** These are robustness and correctness fixes. The settings page, the player and packaging keep their documented behaviour.
- **The token never appears in a URL, a log line, an exception message or a notice.** Escaping URLs (#14) must not change that: the token stays in the Authorization header only.
- **Local data** stays in `%LOCALAPPDATA%\Matinee`, written atomically (tmp file, then a move).
- **libmpv rules from plan 3:** never call into an mpv handle after `mpv_terminate_destroy`, and never destroy it while another thread is in `mpv_wait_event`.

## Review Focus

1. **Fast scrolling past posters and straight back** (a load cancelled, then requested again before its cleanup ran).
   - Expected: the poster shows. No permanent placeholder, no exception.
   - Pinned in Task 2 (`JoiningACancelledDownloadStartsANewOne`).
2. **Typing chapter keywords and leaving with Ctrl+F**, or switching rail items.
   - Expected: the typed keywords are kept.
   - Pinned in Task 1 (`LeavingThePageCommitsTypedKeywords`).
3. **The token expiring while a request runs on a background continuation.**
   - Expected: the login screen is built on the UI thread; no cross-thread exception.
   - Pinned in Task 3 (`ShowLoginFromABackgroundThreadBuildsOnTheUiThread`).
4. **A slow or briefly unreachable server during Quick Connect** (an HTTP timeout).
   - Expected: polling continues, and approval still signs in.
   - Pinned in Task 3 (`QuickConnectPollTimeoutKeepsPolling`).
5. **External subtitle files or stream paths with spaces or non-ASCII characters.**
   - Expected: they load, and the subtitle is selectable.
   - Pinned in Task 5 (`SubtitleWithSpaceInItsPathLoadsAndMaps`, `ExternalSubtitleMapsByEscapedUrl`).

---

### Task 1: Settings and storage (#13, #17, #20, #21)

**Files:**
- Modify: `src/Matinee.Core/Settings/SettingsStore.cs` (`SettingsFile`), `src/Matinee.Core/Settings/SettingsJsonContext.cs`, `src/Matinee.Core/Storage/AtomicJsonFile.cs`
- Modify: `src/Matinee.App/Navigation/PageViewModel.cs`, `src/Matinee.App/Features/Settings/SettingsViewModel.cs`, `src/Matinee.App/MainWindow.axaml.cs`
- Test: `tests/Matinee.Core.Tests/SettingsStoreTests.cs`, `tests/Matinee.App.Tests/SettingsPageTests.cs`

**Interfaces:**
- Produces:
```csharp
// PageViewModel:
protected virtual void OnClosed() { }   // called once by Close(), after the lifetime token is cancelled
// SettingsJsonContext: [JsonSourceGenerationOptions(..., DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
```
**Rules:**
- **#13, sparse file:** `SettingsFile.From` sets a member to null when it equals `AppSettings.Default`'s value (keyword lists compared with `SequenceEqual`). `ToSettings` already maps null to the default.
- **#20, invalid subtitle mode:** in `ToSettings`, a `DefaultTracks.SubtitleMode` outside `Enum.IsDefined` becomes `SubtitleMode.Off`.
- **#21, leftover tmp file:** `AtomicJsonFile.Write`/`WriteAsync` delete their `.tmp` file when the write or the move throws, then rethrow.
- **#17, keyword edits:**
  - `SettingsViewModel` overrides `OnClosed` to call `CommitKeywords()`.
  - `CommitKeywords` saves only when the normalized lists differ from the last loaded or saved ones (the VM keeps them).
  - `MainWindow.OnClosed` calls `(Root.Current as IClosable)?.Close()`, which closes the shell's pages.

- [ ] **Step 1: Write failing tests:**
  - `SettingsStoreTests.FileHoldsOnlyChangedSettings`: `SaveAsync(Default with { Volume = 40 })` → the JSON text contains `"Volume"` and not `"SeekStepSeconds"`, `"IntroKeywords"` or `"DefaultTracks"`; `Load()` equals `Default with { Volume = 40 }`.
  - `SettingsStoreTests.UnknownSubtitleModeLoadsAsOff`: `{"DefaultTracks":{"AudioLanguage":null,"SubtitleMode":7,"SubtitleLanguage":null}}` → `SubtitleMode.Off`.
  - `SettingsStoreTests.FailedSaveLeavesNoTmpFile`: make `settings.json` a directory → `SaveAsync` throws → no `*.tmp` in the data directory.
  - `SettingsPageTests.LeavingThePageCommitsTypedKeywords` (Review Focus 2): set `IntroKeywordsText = "prologue"` without committing, then close the page (`Navigator.Reset` to another page, or the page's internal `Close()`) → the saved `IntroKeywords == ["prologue"]`.
  - `SettingsPageTests.CommittingUnchangedKeywordsDoesNotWrite`: load, then `CommitKeywords()` → `PendingSave` is null and the file's last-write time is unchanged.
- [ ] **Step 2: Run** `dotnet test Matinee.slnx --filter "FileHoldsOnlyChangedSettings|UnknownSubtitleModeLoadsAsOff|FailedSaveLeavesNoTmpFile|LeavingThePageCommitsTypedKeywords|CommittingUnchangedKeywordsDoesNotWrite"`. Expected: FAIL.
- [ ] **Step 3: Implement** per the rules.
- [ ] **Step 4: Run** `dotnet test Matinee.slnx`. Expected: all PASS.
- [ ] **Step 5: Commit** `fix: sparse settings file, unknown subtitle mode, no leftover tmp, keywords kept when leaving Settings`

---

### Task 2: Image pipeline races (#1, plus #7's image parts)

**Files:**
- Modify: `src/Matinee.App/Images/DiskImageCache.cs`, `src/Matinee.App/Images/ImageLoader.cs`, `src/Matinee.App/Images/RemoteImage.cs`
- Test: `tests/Matinee.App.Tests/DiskImageCacheTests.cs`, `tests/Matinee.App.Tests/ImageLoaderTests.cs` (create)

**Interfaces:**
- Produces: `internal long TrackedBytes { get; }` on `DiskImageCache` (tests only).

**Rules:**
- **Joining a download:** a caller never joins a download whose cancellation was requested. It starts a new one and replaces the entry.
- **Registration and cleanup:** the entry is added to `_inFlight` before the download task starts. On completion, the entry is removed only if it's still this download (`_inFlight.TryGetValue(key, out var d) && d == this`).
- **Disposing the download's cancellation source:** the download's `CancellationTokenSource` is disposed when the download finishes.
- **Eviction:** one evictor at a time. A second `Evict` while one is running returns at once, and the running one re-checks the total before it ends.
- **Catches:**
  - `Touch` and `TryDelete` catch `IOException` and `UnauthorizedAccessException`.
  - `RunAsync`'s catch also covers `UnauthorizedAccessException` (it returns null).
- **`ImageLoader.AcquireAsync`:** when decoding fails because the file is gone (`FileNotFoundException`/`DirectoryNotFoundException`: it was evicted after the hit), call `GetFileAsync` once more and decode the new file.
- **`RemoteImage.LoadAsync`:** catches any exception except cancellation, and shows the placeholder (an image failing to load is normal on a flaky network). The load's `CancellationTokenSource` is disposed in `Clear` after it's cancelled.

- [ ] **Step 1: Write failing tests:**
  - `DiskImageCacheTests.JoiningACancelledDownloadStartsANewOne` (Review Focus 1): a blocking stub; caller A starts and cancels its token; immediately (before releasing the stub) caller B asks for the same key with no cancellation; release → B gets a path, and the stub saw two requests.
  - `DiskImageCacheTests.ConcurrentEvictionsCountEachFileOnce`: capacity 10 KB, 40 parallel 1 KB downloads → after all complete, `TrackedBytes` equals the sum of the `*.img` sizes on disk, and that sum is at most 10 KB.
  - `DiskImageCacheTests.UnwritableCacheReturnsNull`: a cache directory where `File.Create` fails with `UnauthorizedAccessException` (a read-only attribute on the directory, or a directory occupying the `.tmp` path) → `GetFileAsync` returns null and doesn't throw.
  - `ImageLoaderTests.EvictedFileIsDownloadedAgain`: the cached file is deleted between `GetFileAsync` and decoding (a stub whose second request is served normally, with the test deleting the first file before decode through a `DiskImageCache` seam such as an internal `AfterHit` hook) → `AcquireAsync` returns a bitmap and the stub saw two requests.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.App.Tests --filter "DiskImageCacheTests|ImageLoaderTests"`. Expected: the new tests FAIL.
- [ ] **Step 3: Implement** per the rules.
- [ ] **Step 4: Run** `dotnet test Matinee.slnx`. Expected: PASS.
- [ ] **Step 5: Commit** `fix(app): image cache races, evicted files re-downloaded, image loads never fault`

---

### Task 3: Navigation and login (#2, #4, #5, #6, #8)

**Files:**
- Modify: `src/Matinee.App/Navigation/RootViewModel.cs`, `src/Matinee.App/Features/Login/LoginViewModel.cs`, `src/Matinee.App/Features/Details/DetailsViewModel.cs`, `src/Matinee.App/Navigation/ViewLocator.cs`, `src/Matinee.App/AppServices.cs`, `src/Matinee.App/Features/Shell/ShellViewModel.cs`
- Test: `tests/Matinee.App.Tests/RootViewModelTests.cs`, `LoginViewModelTests.cs`, `StartupTests.cs`, `DetailsViewTests.cs` (create)

**Rules:**
- **#2, factories on the UI thread:** `ShowLogin` and `ShowShell` call their factories inside `OnUi`, not before it.
- **#4, Quick Connect timeouts:** an `OperationCanceledException` that isn't the poll's own cancellation (an HTTP timeout) counts as a network blip: it keeps polling, like `HttpRequestException` with no status. The poll's `CancellationTokenSource` is disposed in `Dispose`.
- **#5, dead placeholders:** delete `PlaceholderPageViewModel` (`ShellViewModel.cs`), `PlaceholderScreenViewModel` (`AppServices.cs`) and their two `ViewLocator` cases. The locator's fallback (`No view registered.`) stays.
- **#6, the startup test:** `StartupWithSavedSessionDoesNotTouchNetwork` is replaced by `StartupDefersNetworkUntilAfterTheFirstRenderPass`.
- **#8, a null track pick:** in `DetailsViewModel`, a null `SelectedAudio` or `SelectedSubtitle`, which a ComboBox sets when it's torn down, never reaches `Remember()`. "Off" is `TrackOption.Off`, not null.

- [ ] **Step 1: Write failing tests:**
  - `RootViewModelTests.ShowLoginFromABackgroundThreadBuildsOnTheUiThread` (Review Focus 3, headless): a root created on the UI thread whose login factory records `Dispatcher.UIThread.CheckAccess()`; `await Task.Run(() => root.ShowLogin("x"))`, then `Dispatcher.UIThread.RunJobs()` → the factory ran, and it ran on the UI thread.
  - `LoginViewModelTests.QuickConnectPollTimeoutKeepsPolling` (Review Focus 4): the first poll's stub throws `TaskCanceledException` (an HTTP timeout) → no error message, and the step stays `QuickConnect`; the next poll (after `PollInterval`) answers approved → `SignedIn` is raised once.
  - `StartupTests.StartupDefersNetworkUntilAfterTheFirstRenderPass` (headless):
    - with a saved session and an empty `StubHttpHandler`, show the `MainWindow` and run `Dispatcher.UIThread.RunJobs(DispatcherPriority.Render)` → no requests;
    - then `RunJobs()` → at least one request (proving the test can see them).
    - Delete the old test.
  - `DetailsViewTests.TearingDownThePickersKeepsSeriesMemory` (headless): an episode with remembered `("jpn", Full, "eng", "Basic")`; render `DetailsView` over a loaded `DetailsViewModel`, then remove the view from its window and run jobs → `TrackMemory.Get(seriesId)` is unchanged and `PendingSave` is null.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.App.Tests --filter "ShowLoginFromABackgroundThread|QuickConnectPollTimeoutKeepsPolling|StartupDefersNetwork|TearingDownThePickersKeepsSeriesMemory"`. Expected: FAIL. If the startup test or the teardown test passes at once, the behaviour was already right and only the old check was missing: record that in the ledger and keep the test.
- [ ] **Step 3: Implement** per the rules.
- [ ] **Step 4: Run** `dotnet test Matinee.slnx`. Expected: PASS. `git grep -n "Placeholder.*ViewModel" src tests` finds nothing.
- [ ] **Step 5: Commit** `fix(app): root screens built on the UI thread, Quick Connect survives timeouts, no null track picks, honest startup test`

---

### Task 4: Fire-and-forget faults and catch gaps (#3, #7)

**Files:**
- Create: `src/Matinee.App/Diagnostics/TaskExtensions.cs`
- Modify:
  - every `_ = …` site in `src/Matinee.App`: `App.axaml.cs` (2), `LibraryViewModel.cs`, `PagedItemSource.cs`, `PlayerOverlayWindow.cs`, `PlayerView.cs`, `ShellView.axaml.cs`, `RemoteImage.cs`, `MainWindow.axaml.cs`, `RootViewModel.cs` (2);
  - the two `async void` handlers, `AppServices.OnSignedIn` and `HomeView.OnLoaded`, which keep their own catches but route anything else to the reporter;
  - the `IOException`-only catches: `AppServices.cs` (account save), `DetailsViewModel.cs` (memory save), `ImageLoader.cs` (decode cleanup), `PlaybackSession.cs` (memory save).
- Test: `tests/Matinee.App.Tests/TaskExtensionsTests.cs`

**Interfaces:**
- Produces:
```csharp
static class TaskExtensions {   // namespace Matinee.App.Diagnostics
  static Action<Exception>? FaultReporter { get; set; }   // AppServices sets it to HandleUnhandled, posted to the UI thread
  static void Forget(this Task task);                     // observes the task; a fault (not a cancellation) goes to FaultReporter
}
```
**Rules:**
- **Replacing fire-and-forget sites:** each `_ = X()` becomes `X().Forget()`.
- **App-wide backstop:** `App` also hooks `TaskScheduler.UnobservedTaskException`: it reports through `FaultReporter` and calls `SetObserved()`.
- **Catch gaps:** each `IOException`-only catch listed under Files also catches `UnauthorizedAccessException`.

- [ ] **Step 1: Write failing tests:**
  - `TaskExtensionsTests.ForgetReportsAFault`: `Task.FromException(new InvalidOperationException("x")).Forget()` → the reporter gets that exception.
  - `TaskExtensionsTests.ForgetIgnoresCancellation`: `Task.FromCanceled(new CancellationToken(true)).Forget()` → the reporter isn't called.
  - `TaskExtensionsTests.ForgetReportsALaterFault`: a `TaskCompletionSource` faulted after `Forget()` → reported.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.App.Tests --filter TaskExtensionsTests`. Expected: FAIL (does not compile).
- [ ] **Step 3: Implement** `TaskExtensions`, wire `FaultReporter` and the unobserved-task hook, replace every site, and widen the catches.
- [ ] **Step 4: Run** `dotnet test Matinee.slnx`. Expected: PASS. `git grep -n " _ = " src/Matinee.App` finds no fire-and-forget left, and `git grep -n "catch (IOException)" src` finds none.
- [ ] **Step 5: Commit** `fix(app): background faults are reported, file catches cover access errors`

---

### Task 5: mpv player (#9, #10, #12, #14, #22)

**Files:**
- Create: `src/Matinee.Mpv/PostThrottle.cs`
- Modify: `src/Matinee.Mpv/MpvPlayer.cs`, `src/Matinee.Mpv/TrackMap.cs`, `src/Matinee.Core/Playback/PlaybackSession.cs`
- Modify: `tests/Matinee.Mpv.Tests/Matinee.Mpv.Tests.csproj` (add `Microsoft.Extensions.TimeProvider.Testing` 10.11.0)
- Test: `tests/Matinee.Mpv.Tests/PostThrottleTests.cs`, `MpvPlayerTests.cs`, `TrackMapTests.cs`, `tests/Matinee.Core.Tests/PlaybackSessionTests.cs`

**Interfaces:**
- Produces:
```csharp
internal sealed class PostThrottle(Action<Action> post, TimeProvider time, TimeSpan interval) {
  /// Delivers `deliver` through `post` now, unless a post is pending or a position-only signal came within `interval`
  /// of the last post; then one trailing post is scheduled for when the interval ends, delivering the latest state.
  void Signal(bool positionOnly, Action deliver);
}
// MpvPlayer: internal static TimeSpan JoinTimeout { get; set; } = TimeSpan.FromSeconds(5);   // tests shorten it
//            internal bool Destroyed { get; }   // true once mpv_terminate_destroy has run
```
**Rules:**
- **#9, trailing post:** `MpvPlayer.SchedulePost` is replaced by a `PostThrottle` with `TimeProvider.System` and 250 ms.
- **#10, segments no longer block the start:** `PlaybackSession.StartAsync` starts the reporter right after the load. Segments resolve when their fetch completes, back on the session's `post`. `StartAsync` doesn't wait for the fetch.
- **#12, mpv destroyed only after its thread stops:** `DisposeAsync` sends `quit`, then `Wakeup()`, then joins with `JoinTimeout`.
  - Joined → destroy.
  - Not joined → return. A background task joins with no limit, then destroys.
  - `Destroyed` reports it.
- **#14, escaped URLs:** `loadfile`, `sub-files` and the `TrackMap` comparison use `Uri.AbsoluteUri`, never `ToString()`.
- **#22, a misplaced comment:** `RaiseEndedOnce`'s doc comment goes back above `RaiseEndedOnce`.

- [ ] **Step 1: Write failing tests:**
  - `PostThrottleTests.QuickPositionSignalsEndWithATrailingPost`: `FakeTimeProvider`, inline post; signal at t=0 (posted), signal at t=50 ms (held) → after advancing to 250 ms, exactly one more post, carrying the latest state.
  - `PostThrottleTests.NonPositionSignalPostsAtOnce`.
  - `MpvPlayerTests.SubtitleWithSpaceInItsPathLoadsAndMaps` (Review Focus 5): the local server serves `/Videos/v1/my%20subs.srt`, the media's `ExternalUri` is `Url("/Videos/v1/my subs.srt")` → the server saw that request with the header, and `SelectSubtitle(1)` sets `sid` to 1.
  - `TrackMapTests.ExternalSubtitleMapsByEscapedUrl`: `ExternalUri = new Uri("http://x/a%20b.srt")`, `MpvTrack.ExternalFilename = "http://x/a%20b.srt"` → mapped.
  - `MpvPlayerTests.DisposeWaitsForTheEventThreadBeforeDestroying`: `JoinTimeout = 200 ms`; the post delegate blocks on a gate once loaded, and a state change is triggered so the event thread is inside it → `DisposeAsync` completes in under 1 s with `Destroyed == false`; release the gate → `Destroyed` becomes true within 5 s.
  - `PlaybackSessionTests.PlayingIsReportedBeforeSegmentsArrive`: `GetSegmentsAsync` held through `BeforeCall` → after `StartAsync` completes, one `Playing` report and empty `Segments`; release → `Segments` filled and `Changed` raised.
- [ ] **Step 2: Run** `dotnet test Matinee.slnx --filter "PostThrottleTests|SubtitleWithSpaceInItsPathLoadsAndMaps|ExternalSubtitleMapsByEscapedUrl|DisposeWaitsForTheEventThread|PlayingIsReportedBeforeSegmentsArrive"`. Expected: FAIL.
- [ ] **Step 3: Implement** per the rules. If the disposal test can't block the event thread through `post`, block it through the `Log` delegate on a forced warning instead, and record which in the ledger.
- [ ] **Step 4: Run** `dotnet test Matinee.slnx`. Expected: PASS. Run `tests/Matinee.Mpv.Tests` three times to rule out flakiness.
- [ ] **Step 5: Commit** `fix: trailing position post, segments don't hold up Playing, mpv destroyed only after its thread stops, escaped URLs`

---

### Task 6: Session end screen and overlay activation (#11, #15, #16)

**Files:**
- Create: `src/Matinee.App/Platform/Windows/ActivationTracker.cs`
- Modify: `src/Matinee.App/Platform/Windows/OverlayLink.cs`, `src/Matinee.Core/Playback/PlaybackSession.cs`
- Test: `tests/Matinee.App.Tests/ActivationTrackerTests.cs`, `tests/Matinee.Core.Tests/PlaybackSessionEpisodeTests.cs`

**Interfaces:**
- Produces:
```csharp
sealed class ActivationTracker {   // pure; OverlayLink feeds it window messages
  void OverlayMouseActivate();                   // overlay WM_MOUSEACTIVATE
  bool KeepMainFrameActive(bool activating);     // main WM_NCACTIVATE(wParam): true = answer TRUE without default processing
  void OverlayDeactivated();                     // overlay WM_ACTIVATE(WA_INACTIVE)
  void MainActivated();                          // main WM_ACTIVATE(active)
}
```
**Rules:**
- **#11, the sticky flag:**
  - The flag is set by `OverlayMouseActivate`.
  - It's consumed by `KeepMainFrameActive(false)`, which returns true once.
  - It's cleared by `OverlayDeactivated` and `MainActivated`.
  - `OverlayLink` keeps its messages and side effects (the `SendMessage` on deactivation, the foreground switch) but asks the tracker instead of holding the bool.
- **#16, seeking back while the end is still being reported:** after `OnEndedAsync` sets `Next` (and its countdown), it checks `SeekedBackFromEnd(_player.State)`. If true, it calls `ResumeAfterEnd()` at once.
- **#15, the countdown race:** a test-only change.

- [ ] **Step 1: Write failing tests:**
  - `ActivationTrackerTests.MouseActivateOnAnActiveOverlayDoesNotOutliveMainActivation`: `OverlayMouseActivate(); MainActivated();` → `KeepMainFrameActive(false)` is false.
  - `ActivationTrackerTests.OverlayClickKeepsMainFrameActiveOnce`: `OverlayMouseActivate()` → `KeepMainFrameActive(false)` is true, then false.
  - `ActivationTrackerTests.OverlayDeactivationClearsTheFlag`.
  - `PlaybackSessionEpisodeTests.SeekBackDuringTheEndReportCancelsAutoplay`: the Stopped report held through `BeforeCall`; `RaiseEnded`; emit position 60 s; release → after `PendingEnd`, `Next` is null; advancing 30 s loads nothing.
  - `PlaybackSessionEpisodeTests.QueuedCountdownTickAfterPlayNowDoesNothing` (#15): the session's `post` captures actions instead of running them; end of E1; advance 10 s, so the final tick is queued, not run; `PlayNextNowAsync()` → E2 loads; run the queued actions → still exactly two loads. Expected to pass on the current code (see Calls).
- [ ] **Step 2: Run** `dotnet test Matinee.slnx --filter "ActivationTrackerTests|SeekBackDuringTheEndReportCancelsAutoplay|QueuedCountdownTickAfterPlayNowDoesNothing"`. Expected: FAIL, except `QueuedCountdownTickAfterPlayNowDoesNothing`.
- [ ] **Step 3: Implement** the tracker, wire `OverlayLink` to it, and the session check.
- [ ] **Step 4: Run** `dotnet test Matinee.slnx`. Expected: PASS.
- [ ] **Step 5: Commit** `fix: overlay activation flag can't stick; seeking back during the end report cancels autoplay`

---

### Task 7: Tools (#18, #19), notes and docs

**Files:**
- Modify: `build/publish.ps1`, `src/Matinee.App/Diagnostics/PerfProbe.cs`, `src/Matinee.App/App.axaml.cs`, `src/Matinee.App/Features/Shell/ShellViewModel.cs` (`RailItem.Library`)
- Modify: `docs/superpowers/notes/2026-11-17-plan2-feedback.md` (mark every plan 2 minor done)
- Test: `tests/Matinee.App.Tests/PerfProbeTests.cs`

**Interfaces:**
- Produces:
```csharp
// RailItem gains: MediaLibrary? Library { get; }   (set for library rail items, null otherwise)
// PerfProbe:
static MediaLibrary? ChooseLibrary(IReadOnlyList<(MediaLibrary Library, int Count)> sizes);   // largest; ties → first; empty → null
Task StartAsync(TimeSpan homeTimeout);   // waits for StartupTrace.HomeInteractive (or the timeout), then measures
```
**Rules:**
- **#19, the perf probe:**
  - It selects the rail item by `Library.Id`, never by label.
  - `App` starts the probe once with `StartAsync(TimeSpan.FromSeconds(60))`.
  - When Home never becomes interactive in time, the probe writes `{"error": "Home didn't load."}` and closes.
  - The login screen gives `"Sign in first."` as before.
- **#18, `publish.ps1`:**
  - **Version:** read the version with `Select-Xml -XPath '//Version'` (first match), not the PropertyGroup pipeline.
  - **Zip entries:** build the zip with `[System.IO.Compression.ZipFile]::CreateFromDirectory` (`Add-Type -AssemblyName System.IO.Compression.FileSystem`), so entries use forward slashes on both PowerShell editions.
  - **Debug symbols:** the check fails if any `Matinee*.pdb` exists *before* the native `.pdb` files are removed (our own symbols must never be published). The tautological after-the-fact check goes.

- [ ] **Step 1: Write failing tests:**
  - `PerfProbeTests.ChooseLibraryPicksTheLargestByIdNotName`: two libraries named "Movies" with counts 3 and 9 → the second one's id.
  - `PerfProbeTests.ChooseLibraryOfNothingIsNull`.
  - `PerfProbeTests.ProbeGivesUpWhenHomeNeverLoads` (headless): `AppServices` with a saved session over a `StubHttpHandler` that fails every request, a `MainWindow`, and `new PerfProbe(services, window).StartAsync(TimeSpan.FromMilliseconds(300))` → `perf-probe.json` in the temp data dir has `"error": "Home didn't load."`.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.App.Tests --filter PerfProbeTests`. Expected: FAIL.
- [ ] **Step 3: Implement** the probe changes and the script changes. Update the plan 2 notes.
- [ ] **Step 4: Run** `dotnet test Matinee.slnx` (PASS), then `powershell -File build/publish.ps1` (PASS, prints the zip). Then check the zip's entry names contain no backslash: `python -I -c "import zipfile,sys; print(sum(chr(92) in n for n in zipfile.ZipFile(sys.argv[1]).namelist()))" artifacts/Matinee-0.4.0-win-x64.zip`. Expected: `0`.
- [ ] **Step 5: Commit** `fix: perf probe picks libraries by id and gives up when Home never loads; sturdier publish script; plan 2 notes closed`
