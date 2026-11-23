# Codebase review (quality, flaky tests, test speed): findings

**Status 2026-11-23 (later):** items 1–10 fixed on branch `claude/codebase-review-quality-tests-488c0b` (see "Fixes"
at the end). Open: **A**, the changed `ci.yml` hasn't run on GitHub yet (both jobs' commands were run locally: Windows
directly, Linux in WSL).

**Status 2026-11-23:** open: all 10 items below. Nothing was fixed; this was a read-only review, on `main` at 8680998.

Scope: production code quality (maintainability, dead code, overengineering), CI flakiness, test speed and value.
Evidence: the last ~60 `ci.yml` runs, the failed runs' logs, one local full run with TRX timings, and 25 local loops of
the mpv tests (`MpvFrameGrabberTests` + `MpvPlayerTests`).

**Summary.** The production code is in good shape: small, hand-wired, well commented, with little dead code. Fixing
it isn't where the payoff is. The test suite is fast: about 1,280 tests take about 16 s locally. The flakiness comes
from one place: the mpv tests run against Ubuntu's libmpv in the Linux job. One of those flakes also points at a real
bug in the preview grabber (item 2). Most CI time goes to building and starting processes, not to running tests.

## Flakiness

1. **The Linux job runs the mpv tests against a libmpv that doesn't ship.** Where: `.github/workflows/ci.yml` (the
   `portable` job's `Linux libraries` step and `Mpv` in its loop), `src/Matinee.Mpv/Native/LibmpvResolver.cs`. Of the 4
   CI failures since 2026-11-19, 2 came from this (run 45123025808 `MpvPlayerTests.LoadStartsAtRequestedPositionAndKnowsDuration`,
   run 45124479637 `MpvFrameGrabberTests.GrabsDifferentFramesAtDifferentTimes`, both `tests (linux)`). Ubuntu 24.04's
   older mpv/FFmpeg behaves differently: the tests already work around it (`StreamThatDiesMidFileFailsInsteadOfEnding`'s
   30 s wait, the pause-event comment). Since Linux was shelved, a pass there proves nothing about what ships, and a
   failure there is noise. What the owner notices: red CI on PRs and on `main` that a re-run fixes. Fix idea: run all of
   `Matinee.Mpv.Tests` in the existing Windows job, against the pinned DLL (drop `--filter Job=Windows` for that one
   project). Drop `Mpv` from the Linux loop, the `apt-get install libmpv2` step (~35 s), `LibmpvResolver` and
   `LibmpvResolverTests`. Cost: about +10 s on the Windows job's test step, and no new runner. This fits "Windows only
   where needed": testing the shipped native library is a real Windows need.

2. **A preview grab can return the previous position's frame (likely a real bug, not just a flaky test).** Where:
   `src/Matinee.Mpv/MpvFrameGrabber.cs` (`OpenAsync` ~L132, `GrabAsync` ~L154). `GrabAsync` resets `_restarted`, seeks,
   then waits for `_restarted && framed`. But a `PlaybackRestart` already in mpv's queue still counts, and nothing ties
   it to this seek. `OpenAsync` waits for the file and a first frame, never for the load's own restart event, so that
   event can still be queued when the first grab starts. Then the first grab takes the stale restart, and its own
   seek's restart is left queued for the next grab. So each grab can finish on the event of the grab before it, and
   render whatever frame is current. That matches run 45124479637: the frames at 5 s and 40 s were byte-identical.
   What the user would notice: a seek-bar thumbnail showing the wrong moment. Matinee-made previews are saved to the
   disk cache (`PreviewDiskCache`), so it comes back on every rewatch. Seen only with Ubuntu's libmpv so far: 0
   failures in 25 local Windows loops, so the shipped DLL's event order seems to hide it. Fix idea: in `OpenAsync`,
   reset `_restarted` before `loadfile` and wait for `_restarted` too. In `GrabAsync`, drain queued events
   (`while (Pump(0)) {}`) before resetting and seeking. Add a test that grabs right after open at two far-apart
   positions in a loop.

3. **Positive assertions after fixed sleeps.** This is the same pattern as the 2026-11-19 `PlaybackSessionTests` flake.
   None of these has failed yet, but each can on a slow runner:
   - `tests/Matinee.App.Tests/HomeViewModelTests.cs:77` (`HomeLoadsAllSectionsConcurrently`): 50 ms, then expects 3
     calls started.
   - `tests/Matinee.App.Tests/DiskImageCacheTests.cs:95` (`NeverMoreThanFourDownloadsInFlight`): 100 ms, then expects
     `MaxInFlight == 4`. Under load only 3 may have started, and after `Release()` the rest run too fast to overlap.
   - `tests/Matinee.App.Tests/DiskImageCacheTests.cs:124` (`CancelledDownloadLeavesNoPartialFile`) and `:228`
     (`CancelledDownloadThatStillMovesIntoPlaceIsCountedOnce`): 50 ms for cleanup to finish.
   - `tests/Matinee.App.Tests/StartupTests.cs:188` (`StartupDefersNetworkUntilAfterTheFirstRenderPass`): 50 ms, then
     expects a request.
   - `tests/Matinee.Mpv.Tests/MpvPlayerTests.cs:167` (`LastOfQuickSeeksWhilePausedReachesSubscribers`): 800 ms for an
     exact seek to land and post, then checks the position.

   What the owner notices: an occasional red run. Fix idea: wait on the condition with a timeout ("eventually")
   instead. The "still not done after 100 ms" checks (`SettingsStoreTests:207`, `SettingsViewModelTests:116`,
   `UpdateBannerViewModelTests:317`, `TrickplayServiceTests.Settle`) are fine: they can pass when they shouldn't, but
   never fail wrongly.

4. **Five different polling helpers.** Where: `MpvPlayerTests.Eventually`, `TrickplayServiceTests.Eventually`,
   `PlayerViewModelTests.Until`, `UpdateBannerViewModelTests.WaitFor`, `UpdateServiceTests` (an inline loop), plus
   `SpinWait.SpinUntil` in other places. Each has its own timeout. What the owner notices: the fixes in item 3 need a
   helper in each file. Fix idea: one `Eventually.cs` in `tests/Matinee.Core.Tests`, linked into the other test
   projects the way `StubHttpHandler.cs` and `FakePlayer.cs` already are.

## Speed

5. **One test takes 5 s.** Where: `tests/Matinee.Mpv.Tests/MpvFrameGrabberTests.cs`
   (`DisposeReturnsWithinTheBoundWhenDestroyHangs`). It waits out the real 5 s `JoinTimeout` const in
   `src/Matinee.Mpv/MpvFrameGrabber.cs:22`. That is about half of the Mpv project's wall time. Every other test is under
   2 s, and almost all are under 0.3 s. What the owner notices: slower local and CI runs of the Mpv tests. Fix idea:
   make the grabber's bound a per-instance parameter, as `MpvPlayer` already does (`joinTimeout`), and give the test
   200 ms.

6. **CI time is build and process startup, not tests.** Where: `.github/workflows/ci.yml`, the `portable` job. Its
   "Build and test" step takes 107–127 s, but the tests themselves take ~45 s. The 7 serial `dotnet test` calls each
   restore, build and start a test host, at about 8–10 s each. What the owner notices: about 3 minutes per PR, mostly
   waiting. Fix idea: one `dotnet build` of a solution filter listing the portable test projects, then
   `dotnet test <filter> --no-build` (which runs the projects in parallel). Together with item 1, the Linux job should
   drop from ~190 s to ~100 s. The tests themselves are not too many or too heavy: no cuts are recommended.

## Code quality

7. **Linux leftovers.** Where: `src/Matinee.Mpv/Native/LibmpvResolver.cs` and its tests (they exist only for item 1),
   and `spikes/` (1,566 lines across three throwaway spikes, including `LinuxVideoSpike`; not built by CI; the
   write-ups live in `docs/superpowers/spikes/`). What the owner notices: code that rots unseen. Fix idea: delete them
   with item 1 (git history keeps them). `RootViewModel.UseSystemTitleBar` stays: it's the owner's planned Windows
   change.

8. **Three ways to gate a test by platform, and a separate trait to route it.** Where: `[WindowsFact]` (two copies,
   `tests/Matinee.App.Tests/PlatformFacts.cs` and `tests/Matinee.Core.Tests/WindowsFactAttribute.cs`, because App.Tests
   is on xunit.v3 and the rest on xunit 2), early `return`s on the OS (about a dozen tests, which silently "pass" on
   the other OS), and `SkippableOnWindowsFact`. On top of these, each Windows-only test needs its own
   `[Trait("Job", "Windows")]` to run in the Windows job. What the owner notices: nothing today (every Windows-only
   test has the trait; checked). But a new Windows-only test without it would be skipped on Linux and filtered out on
   Windows, so it would never run in CI. Fix idea: move the xunit 2 projects to xunit.v3 (one attribute), and let
   `WindowsFact` carry the trait itself, or add a test that fails when a `WindowsFact` lacks it.

9. **`LruCache`'s `disposeEvicted` option is dead in production.** Where: `src/Matinee.App/Images/LruCache.cs:4`. Its
   only caller (`DisplayTrackedCache`) passes `false`, and only `LruCacheTests` uses `true`. Nit. Fix idea: drop the
   option and the dispose path, and the test for it.

10. **Global image loader set as a side effect.** Where: `src/Matinee.App/AppServices.cs:78` (`RemoteImage.Loader =`).
    Every `AppServices` built in a test replaces the process-wide loader. Today that's safe, because the tests that
    depend on it run in the non-parallel `StartupTraceTests` collection, and Avalonia's headless tests share one UI
    thread. What the owner notices: nothing yet; a future parallel test that renders images could pick up another
    test's loader. Fix idea: none needed now. If it bites, put the loader in an Avalonia resource or an attached
    property set on the window.

## Fixes (2026-11-23, branch `claude/codebase-review-quality-tests-488c0b`)

Checked locally: the whole solution builds with no warnings; all tests pass on Windows (1,275 tests, ~9 s wall), and 5
full runs in a row had no failures. The mpv tests passed 30 runs in a row. The Linux job's command, run in WSL on a
copy of the tree, passes too (Core, Jellyfin, Build, Update, Updater, App).

1. **Done.** `ci.yml`: the Linux job is one `dotnet test Matinee.slnx --filter "FullyQualifiedName!~Matinee.Mpv.Tests."`.
   There's no `apt-get install libmpv2` any more. The Windows job is one
   `dotnet test --filter "Job=Windows|FullyQualifiedName!~Matinee.App.Tests."`, which runs all of
   `Matinee.Mpv.Tests` against the pinned DLL. `LibmpvResolver` and its tests are deleted. The 30 s Ubuntu-only wait
   in `StreamThatDiesMidFileFailsInsteadOfEnding` is back to the usual 10 s.
2. **Done, and the cause turned out to be wider.** With `vo=libmpv`, mpv sends `PLAYBACK_RESTART` only after the app
   has *drawn* the new frame. So the old code could only finish a grab with the restart of the grab before it, and
   which frame it drew depended on timing. Now `OpenAsync` and `GrabAsync` drain any queued events before they start.
   While they wait for their own restart, they draw every frame mpv offers, then draw the result once the restart
   arrives (`MpvFrameGrabber.WaitForRestartAndFrame`, `Drain`). New test: `EachGrabDrawsItsOwnPosition` compares
   each grab with the same position grabbed by a fresh grabber. Side effect: grabs are several times faster, so
   previews in the app fill in sooner (the grabber test class went from ~6 s to ~2 s, not counting item 5).
3. **Done.** Each fixed sleep now waits on its condition (`Wait.Until`). The two disk-cache cleanup tests wait on a
   new `DiskImageCache.AfterDownload` test hook. `PlayerEpisodeMenuViewTests` had a 0.5 s polling cap; it now uses
   the same wait.
4. **Done.** `tests/Shared/Wait.cs` (`Wait.Until`, 10 s default) replaces the five helpers. It's compiled into every
   test project by the new `tests/Directory.Build.props`.
5. **Done.** `MpvFrameGrabber.Create(log, joinTimeout)` (internal). The test uses 200 ms.
6. **Done** (with item 1). Each job runs one `dotnet test` over the solution, so the test projects run in parallel.
   Locally the Windows job's test command takes ~7 s.
7. **Done.** Deleted `spikes/` and `LibmpvResolver`. The spikes' write-ups stay in `docs/superpowers/spikes/`.
8. **Done.** All test projects are on xunit.v3 now. Common packages and settings are in `tests/Directory.Build.props`.
   `coverlet.collector` is dropped (nothing collected coverage). There's one `[WindowsFact]` (`tests/Shared`), and it
   carries the `Job=Windows` trait itself. The early-`return` Windows tests are now `[WindowsFact]`, so they show as
   skipped on Linux instead of passing. Every other separate `[Trait("Job", "Windows")]` is gone: outside the App
   project the Windows job runs every test.
9. **Done.** `LruCache` never disposes; `onEvicted` hands evicted values back to the owner.
10. **Done.** `RemoteImage.Loader` is set in `App.OnFrameworkInitializationCompleted`, not in the `AppServices`
    constructor. So tests that build `AppServices` no longer replace it.

