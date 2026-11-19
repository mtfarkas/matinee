# Matinee Open Items Implementation Plan (plan 8)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Close every open code item known on 2026-11-19:
- the two items raised but not planned by plan 7 (no error log; the impossible shell fallback);
- the three minors deferred by plan 7's final review;
- the seven minors deferred by plan 5's final review.

**Architecture:** One new feature, a local error log (Task 10). Everything else is a fix in the file that owns the behaviour, each with a test that fails first. Two fixes use internal test hooks next to the existing `DiskImageCache.AfterHit` hook, because they need a step inside a download that no outside call can reach.

**Tech Stack:** .NET 10, C#, Avalonia 12.1.6, CommunityToolkit.Mvvm 8.4.2, libmpv (pinned), xUnit (v2 for Core/Jellyfin/Mpv, v3 for App), Microsoft.Extensions.TimeProvider.Testing.

**Spec:** `docs/superpowers/specs/2026-11-17-matinee-design.md`.

**Decision taken with the user (2026-11-19):** the error log is **always on**. It stays on the PC, removes tokens, and keeps at most about 1 MB.

**Not in this plan:**
- the GPL source set for libmpv's bundled libraries, and a real contact in the notices (release work, not code);
- the manual overlay-activation check from plan 5;
- plan 6's six deferred minors (their record is lost: add them when found);
- release PR mtfarkas/matinee#5.

## Global Constraints

- `TreatWarningsAsErrors` stays on, and the build has 0 warnings.
- Projects under `src/` other than the App stay `IsAotCompatible`.
- No token, password or Quick Connect secret is ever written to disk in clear. Every log line goes through `MpvLog.Redact`.
- Nothing is sent off the machine. The README's privacy statement stays true.
- Every existing test keeps passing. Where a task changes an existing test, it names it.
- Work on the branch `fix/open-items`, one commit per task, each message ending with the repo's Co-Authored-By trailer. Code reaches `main` only through a PR.
- Full check after each task: `dotnet build Matinee.slnx -c Release` and `dotnet test Matinee.slnx -c Release --no-build`.

## Review Focus

1. **The error log must never throw into its caller and never take a lock across an await.** It's called from the UI thread's last-resort handler and from mpv's event thread. A full disk, a read-only folder, or the log file being deleted mid-write must all be swallowed. Task 10 tests the unwritable folder.
2. **Redaction covers multi-line exceptions.** An exception's message, its inner exceptions and its stack are redacted line by line, not only the first line. Task 10 tests a token in an inner exception's message.
3. **Rollover keeps exactly one previous file** (`matinee.1.log`). It never deletes the only copy of a log the user hasn't seen yet: rename, then start fresh. Task 10 tests this.
4. **`DiskImageCache` accounting after Tasks 1–2:** `TrackedBytes` must equal the size of the files on disk after overwrites, failed evictions and concurrent downloads. Tasks 1 and 2 assert it against `Directory.GetFiles` sizes.
5. **`SettingsStore.FlushAsync` (Task 5) must not deadlock when a page awaits it while it is itself saving.** It waits on the same gate, so it must never be called while that gate is held. Task 5's test covers a save started just before the flush.

---

### Task 1: `DiskImageCache` counts an overwritten file once

Plan 5 left two minors here, both fixed by this task:
- an overwritten file is counted twice;
- the cancelled-download test doesn't cover the case where the move into place already finished.

**Files:**
- Modify: `src/Matinee.App/Images/DiskImageCache.cs` (`RunAsync`, `MovedIntoPlace`)
- Test: `tests/Matinee.App.Tests/DiskImageCacheTests.cs`

**Interfaces:**
- Produces: `internal Func<string, Task>? BeforeMove { get; set; }`. It's awaited in `RunAsync` after the download is written to its `.tmp` file and before `MovedIntoPlace`, with the final path. Tests only, like `AfterHit`.

- [ ] **Step 1: Write the failing test** `CancelledDownloadThatStillMovesIntoPlaceIsCountedOnce`:
  1. Use `ImageServer { Size = 1000 }` and capacity 500 MB.
  2. Set `BeforeMove` so that the first call awaits a `TaskCompletionSource` gate and later calls run straight through.
  3. Start `GetFileAsync(Url("a"), "a", cts.Token)`, wait until the hook has been entered, then `cts.Cancel()` and assert that call throws `OperationCanceledException`.
  4. Call `GetFileAsync(Url("a"), "a", None)`. This starts a new download, because the first one is cancelled, and it completes.
  5. Release the gate, then wait until both downloads have finished (poll `server.Requests == 2` and the file existing).
  6. Assert `cache.TrackedBytes == 1000`, and that it equals the sum of `*.img` file lengths in the directory.
- [ ] **Step 2: Run it and check it fails** with `TrackedBytes == 2000`. Run: `dotnet test tests/Matinee.App.Tests -c Release --filter "FullyQualifiedName~CountedOnce"`.
- [ ] **Step 3: Implement.**
  - In `MovedIntoPlace`, under the gate and before `File.Move`, read the length of any file already at `path` (0 if there is none).
  - When `_totalBytes >= 0`, add `bytes - replaced`. The first-count branch (a directory scan) stays as it is: it already sees the moved file exactly once.
  - Call `BeforeMove` in `RunAsync` after the `.tmp` file is closed. The first download's token is cancelled by then, but there's no token check between that point and the move: a download that has finished writing still lands, as it does today.
- [ ] **Step 4: Run `DiskImageCacheTests`.** Expected: PASS.
- [ ] **Step 5: Commit.** `fix(images): an image downloaded twice is counted once in the disk cache's size`

### Task 2: A failed eviction doesn't fail the download that triggered it

**Files:**
- Modify: `src/Matinee.App/Images/DiskImageCache.cs` (`RunAsync`, `Evict`)
- Test: `tests/Matinee.App.Tests/DiskImageCacheTests.cs`

**Interfaces:**
- Produces: `internal Action? BeforeEvict { get; set; }`. It's invoked at the start of `Evict`, outside the gate. Tests only.

- [ ] **Step 1: Write the failing test** `EvictionErrorStillReturnsTheDownloadedFile`:
  1. Use capacity 1500 with `Size = 1000`.
  2. Download `"a"`, then set `BeforeEvict = () => throw new IOException("scan failed")`.
  3. Download `"b"`: the cache is now over capacity, so eviction runs.
  4. Assert the result is the path of `b.img` (not null), and the file exists.
  5. Clear the hook, download `"c"`, and assert eviction ran (the oldest file is gone), so `_evicting` was reset.
- [ ] **Step 2: Run it and check it fails** (the second download returns null).
- [ ] **Step 3: Implement.**
  - In `RunAsync`, call eviction through `TryEvict()`. It runs `Evict()` and catches `IOException` and `UnauthorizedAccessException`, because the file is already in place and eviction is best effort.
  - Eviction is tried again on the next download that goes over capacity.
  - `Evict` keeps resetting `_evicting` in its `catch` before rethrowing.
- [ ] **Step 4: Run `DiskImageCacheTests`.** Expected: PASS.
- [ ] **Step 5: Commit.** `fix(images): a disk-cache eviction error no longer hides the image that was just downloaded`

### Task 3: A cached image whose file is locked or pending deletion is downloaded again

On Windows, a file that a scanner or indexer holds open with delete sharing, then deletes, is "delete pending": opening it fails with `UnauthorizedAccessException`. `ImageLoader.Decode` treats that as a corrupt file: it tries to delete it and returns null, so the placeholder stays until the next scroll.

**Files:**
- Modify: `src/Matinee.App/Images/ImageLoader.cs` (`AcquireAsync`, `Decode`)
- Test: `tests/Matinee.App.Tests/ImageLoaderTests.cs`

**Interfaces:** none new.

- [ ] **Step 1: Write the failing test** `DeletePendingFileIsDownloadedAgain`. It's Windows-only; the App tests run only on Windows in CI.
  1. On the first `disk.AfterHit`, open the path with `FileShare.ReadWrite | FileShare.Delete`, keep the handle, and `File.Delete` the path. The file is now delete pending.
  2. The test's `PngServer` closes that handle when it receives the second request, so the re-download can move into place.
  3. Assert `AcquireAsync` returns a non-null bitmap, and the server saw 2 requests.
- [ ] **Step 2: Run it and check it fails** (null bitmap, 1 request).
- [ ] **Step 3: Implement.**
  - In the first decode attempt (`missingThrows: true`), also rethrow `UnauthorizedAccessException`.
  - `AcquireAsync` handles it like a missing file: fetch once more, then decode with `missingThrows: false`.
  - On the second attempt `UnauthorizedAccessException` stays in the "drop it and return null" branch, so there's never more than one retry.
- [ ] **Step 4: Run `ImageLoaderTests`.** Expected: PASS.
- [ ] **Step 5: Commit.** `fix(images): a cached file locked or pending deletion is fetched again instead of showing the placeholder`

### Task 4: `MpvPlayer`'s join timeout is per player; the disposal test holds only the event thread

**Files:**
- Modify: `src/Matinee.Mpv/MpvPlayer.cs` (`JoinTimeout`, `Create`, `DisposeAsync`)
- Test: `tests/Matinee.Mpv.Tests/MpvPlayerTests.cs` (`DisposeWaitsForTheEventThreadBeforeDestroying`)

**Interfaces:**
- Produces:
  - `internal static MpvPlayer Create(IVideoSurface surface, PlayerOptions options, Action<Action> post, TimeSpan joinTimeout)`;
  - the public `Create(surface, options, post)` calls it with `TimeSpan.FromSeconds(5)`;
  - `JoinTimeout` becomes a `private readonly TimeSpan _joinTimeout` field. The static property is removed.

- [ ] **Step 1: Change the test first.**
  - It passes `joinTimeout: TimeSpan.FromMilliseconds(200)` to the internal `Create` instead of setting the static property. The `try`/`finally` restoring it goes away.
  - Its `post` delegate holds only when `Thread.CurrentThread.Name == "mpv events"`. A post from `PostThrottle`'s trailing timer runs inline, so it never blocks a thread-pool timer thread, and `entered` can only be set by the event thread.
  - Add `JoinTimeoutIsPerPlayer`: create one player with 200 ms and one with the public `Create`, dispose both, and assert both are destroyed. This compiles only once the overload exists.
- [ ] **Step 2: Run them and check they fail** (the overload doesn't exist).
- [ ] **Step 3: Implement the overload and the field.**
- [ ] **Step 4: Run `dotnet test tests/Matinee.Mpv.Tests -c Release`.** Expected: PASS.
- [ ] **Step 5: Commit.** `refactor(mpv): the join timeout is per player; the disposal test no longer blocks a timer thread`

### Task 5: Going straight back into Settings shows the keywords just committed

When Settings closes, `OnClosed` → `CommitKeywords` starts an `UpdateAsync` without awaiting it. A new Settings page opened at once reads `settings.json` before that write has landed, and shows the old keywords.

**Files:**
- Modify: `src/Matinee.Core/Settings/SettingsStore.cs`, `src/Matinee.App/Features/Settings/SettingsViewModel.cs` (`OnNavigatedToAsync`)
- Test: `tests/Matinee.Core.Tests/SettingsStoreTests.cs`, `tests/Matinee.App.Tests/SettingsViewModelTests.cs`

**Interfaces:**
- Produces: `public Task FlushAsync(CancellationToken ct)` on `SettingsStore`. It completes once every save or update started before the call has finished: it acquires the gate and releases it at once.
- `SettingsViewModel.OnNavigatedToAsync` becomes `async`: `await context.Settings.FlushAsync(ct)`, then the existing load.

- [ ] **Step 1: Write the failing tests.**
  - Core, `FlushWaitsForAnUpdateInFlight`:
    - start an `UpdateAsync` whose change function blocks on a gate;
    - call `FlushAsync`, and assert it isn't complete after 100 ms;
    - release the gate, and assert `FlushAsync` completes and `Load()` shows the change.
  - App, `ReenteringSettingsWaitsForTheSaveInFlight`:
    - start `context.Settings.UpdateAsync(s => { gate.Wait(); return s with { IntroKeywords = ["prologue"] }; }, None)` on `Task.Run`, so a save is in flight and holds the store's gate (wait until the change function is entered);
    - start `vm.OnNavigatedToAsync(None)` on a new Settings page, and assert it isn't complete after 100 ms;
    - release the gate, await both, and assert `vm.IntroKeywordsText == "prologue"`.
    - This is the same situation as closing Settings (its `OnClosed` starts exactly such a save) and reopening it at once, made deterministic.
- [ ] **Step 2: Run them and check they fail.** The Core test fails to compile. The App test's page completes at once and shows the default keywords.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run the full check.** Expected: PASS.
- [ ] **Step 5: Commit.** `fix(settings): reopening Settings waits for the save the last page started`

### Task 6: Seek-bar marks ignore duration changes under a second

**Files:**
- Modify: `src/Matinee.App/Features/Player/PlayerViewModel.cs` (`UpdateMarks`)
- Test: `tests/Matinee.App.Tests/PlayerViewModelTests.cs`

**Interfaces:** none new. The marks cache key compares durations with a tolerance: `private static readonly TimeSpan MarkDurationTolerance = TimeSpan.FromSeconds(1)`.

- [ ] **Step 1: Write the failing test** `MarksIgnoreSubSecondDurationChanges`:
  - emit `Duration = 24:00` and capture `vm.Marks`;
  - emit `Duration = 24:00.4`, and assert the same instance;
  - emit `Duration = 25:00`, and assert a new instance.
- [ ] **Step 2: Run it and check it fails** (a new instance at 24:00.4).
- [ ] **Step 3: Implement.** A duration counts as changed when it goes from null to known or back, or when it moves by at least the tolerance.
- [ ] **Step 4: Run `PlayerViewModelTests`.** Expected: PASS.
- [ ] **Step 5: Commit.** `fix(player): seek-bar marks aren't rebuilt for sub-second duration changes`

### Task 7: A Home closed mid-load isn't marked interactive

**Files:**
- Modify: `src/Matinee.App/Features/Home/HomeView.axaml.cs` (`MarkWhenLoadedAsync`)
- Test: `tests/Matinee.App.Tests/StartupTraceTests.cs`

**Interfaces:** none new. It uses the existing `internal bool PageViewModel.IsClosed`.

- [ ] **Step 1: Write the failing test** `HomeClosedWhileLoadingIsNotMarkedInteractive`.
  - Extend the `HomeMarked` helper with an optional `Action<HomeViewModel>? whileLoading`. It runs after the window is shown and before `CurrentLoad` is awaited.
  - The server's `BeforeCall` awaits a gate that `whileLoading` releases after calling `home.Close()`.
  - Assert the event wasn't raised.
- [ ] **Step 2: Run it and check it fails** (raised).
- [ ] **Step 3: Implement.** After `await load`, return when `home.ErrorMessage is not null || home.IsClosed`.
- [ ] **Step 4: Run `StartupTraceTests`.** Expected: PASS.
- [ ] **Step 5: Commit.** `fix(diagnostics): a Home closed before it loaded isn't marked interactive`

### Task 8: The unobserved-fault probe proves it can see a fault

**Files:**
- Modify: `tests/Matinee.App.Tests/UnobservedFaults.cs`
- Test: `tests/Matinee.App.Tests/UnobservedFaultsTests.cs` (new)

**Interfaces:**
- Changes:
  - `AfterAsync` also leaves one deliberately unobserved faulted task (message `"{marker} control"`), created in its own non-inlined frame. It collects until that control has been seen, up to 10 rounds.
  - If the control never shows up, it throws `Xunit.Sdk.XunitException("GC didn't finalize: this run can't tell whether faults went unobserved")`.
  - The returned list excludes the control.

- Produces: `public bool ControlSeen { get; }` on `UnobservedFaults`: true once `AfterAsync` has seen its control.

- [ ] **Step 1: Write the failing tests.**
  - `ProbeConfirmsItsControlWasFinalized`: after `AfterAsync` over empty work, `probe.ControlSeen` is true and the result is empty, so the control isn't reported.
  - `ProbeSeesAnUnobservedFault`: the work leaves a faulted task (with the probe's marker) unobserved, and the result holds exactly that exception.
- [ ] **Step 2: Run them and check they fail** (`ControlSeen` doesn't exist).
- [ ] **Step 3: Implement the control.**
- [ ] **Step 4: Run the whole App suite**, including the two `…LeavesNoUnobservedFault` tests. Expected: PASS.
- [ ] **Step 5: Commit.** `test: the unobserved-fault probe fails loudly when the GC didn't finalize`

### Task 9: The signed-in state is one value, so the shell has no impossible fallback

`AppServices` keeps `Account`, `Session` and `Server` as three nullable properties, always set and cleared together. `CreateShell` therefore needs a fallback, `server.ToString()`, which would show a type name.

**Files:**
- Modify: `src/Matinee.App/AppServices.cs`
- Test: `tests/Matinee.App.Tests/StartupTests.cs`

**Interfaces:**
- Produces: `public sealed record SignedIn(SavedAccount Account, JellyfinSession Session, JellyfinServer Server)` in `Matinee.App`.
- `AppServices` gets `private SignedIn? _signedIn`, and the three existing properties become read-only views: `Account => _signedIn?.Account` and so on. Their callers (`PerfProbe`, the tests, `ImageLoader`'s `() => Server`) stay unchanged.
- `CreateShell` and `CreatePlayer` take `_signedIn ?? throw new InvalidOperationException(...)` and use `Account.ServerName`: no fallback is left.
- `UseSession` sets `_signedIn`, and `SignOutAsync` clears it.

- [ ] **Step 1: Write the failing test** `ShellShowsTheSavedServerName`:
  - start with a saved account whose `ServerName` is `"Living room"` and a token;
  - assert `((ShellViewModel)services.Root.Current!).Context.ServerName == "Living room"`.

  This passes today, so it's a guard for the refactor. The RED step is the compile failure of a second assertion: `services.SignedInState` must not be null. That needs `internal SignedIn? SignedInState => _signedIn;` on `AppServices`.
- [ ] **Step 2: Run it and check it fails** (it doesn't compile).
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run the full check.** Expected: PASS.
- [ ] **Step 5: Commit.** `refactor(app): the signed-in account, session and server are one value; no fallback server name`

### Task 10: A local error log

**Files:**
- Create: `src/Matinee.App/Diagnostics/ErrorLog.cs`
- Modify:
  - `src/Matinee.App/AppServices.cs`: create the log; `HandleUnhandled`; mpv's `Log:` option; the player's `Failed`;
  - `README.md`: one line under "Install", next to where settings live.
- Test: `tests/Matinee.App.Tests/ErrorLogTests.cs`, `tests/Matinee.App.Tests/StartupTests.cs`

**Interfaces:**
- Produces `public sealed class ErrorLog(string directory, TimeProvider time, long capacityBytes = 1024 * 1024)`, with:
  - `public string FilePath`: `{directory}/matinee.log`;
  - `public void Write(string category, string message)`;
  - `public void Write(string category, Exception error)`: the type and message of the exception and each inner exception, then the stack trace;
  - one entry per call: a first line `yyyy-MM-ddTHH:mm:ss.fffZ [category] text` (UTC, from `time`), and further lines of the same entry indented by two spaces;
  - every line goes through `MpvLog.Redact` before it's written;
  - writes are serialized by a `Lock`. Each entry is appended with `File.AppendAllText` (no handle kept open, so the user can open or delete the file at any time);
  - when the file would grow past `capacityBytes`, it's moved to `matinee.1.log` (overwriting the older one) and a new file is started;
  - every `IOException` and `UnauthorizedAccessException` is swallowed.
- `AppServices` gets `public ErrorLog Log { get; }`, over `Path.Combine(env.DataDirectory, "logs")`.
  - `HandleUnhandled(error)` writes `("unhandled", error)` before showing the notice.
  - `CreateMpvPlayer` passes `Log: line => Log.Write("mpv", line)`. mpv already only sends lines at warning level and above.
  - `CreatePlayer` subscribes `vm.Failed += message => Log.Write("playback", message)`.

- [ ] **Step 1: Write the failing tests.**
  - `ErrorLogTests`, with a temp directory and a `FakeTimeProvider` at `2026-11-19T12:00:00Z`:
    - `EntryHasUtcTimeCategoryAndText`: `Write("mpv", "hello")` gives the file `2026-11-19T12:00:00.000Z [mpv] hello` plus a newline.
    - `TokensAreRedactedOnEveryLine`: `Write("unhandled", new InvalidOperationException("outer", new HttpRequestException("Token=\"abc123\" failed")))`. The file doesn't contain `abc123`, but does contain `Token="***"` and `HttpRequestException`.
    - `ExceptionIncludesTypeMessageInnerAndStack`: a thrown-and-caught exception. The file contains its type name, its message, the inner exception's type, and a line containing ` at `.
    - `RollsOverKeepingOnePreviousFile`: with capacity 200, write ten 50-byte messages. `matinee.1.log` exists, `matinee.log` is at most 200 bytes, and there's no `matinee.2.log`.
    - `UnwritableDirectoryNeverThrows`: the directory path is an existing file, and `Write` returns normally.
  - `StartupTests.UnhandledErrorIsLogged`: `services.HandleUnhandled(new InvalidOperationException("boom"))`, then `File.ReadAllText(services.Log.FilePath)` contains `InvalidOperationException: boom`. Extend the existing `HandleUnhandled` test rather than duplicating its setup.
  - `StartupTests.PlaybackFailureIsLogged`:
    - signed in;
    - launch a request through `services.Launcher` and take `services.Root.Player`;
    - `await player.StartAsync(new FakePlayer { LoadBehaviour = _ => Task.FromException(new PlayerException("Couldn't open the stream: refused")) })` (`PlayerException` is in `Matinee.Core.Playback`);
    - the log contains `[playback] Couldn't open the stream: refused`.
- [ ] **Step 2: Run them and check they fail** (`ErrorLog` doesn't exist).
- [ ] **Step 3: Implement `ErrorLog`, then the wiring and the README line.** The README line: "Errors are written to `%LOCALAPPDATA%\Matinee\logs\matinee.log` (kept under about 1 MB, never sent anywhere, with tokens removed); attach it to a bug report."
- [ ] **Step 4: Run the full check.** Expected: PASS. The log lives in the data directory, never in the package folder, so `Publish`'s package checks are unaffected.
- [ ] **Step 5: Commit.** `feat(diagnostics): a local, size-capped, redacted error log for unexpected errors, playback failures and mpv warnings`
