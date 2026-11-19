# Matinee Code Quality Pass Implementation Plan (plan 7)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Remove the duplication that has built up across the app's view models and the playback core, and fix two error paths that behave in a questionable way. Nothing else changes for the user.

**Architecture:** No new projects, no new dependencies. Each task pulls one repeated idiom into a single helper next to the code that owns it (Core for things the Core uses too, the App otherwise), then switches every copy over. Tasks 1 and 2 are the only ones that change behaviour, and both are fixes.

**Tech Stack:** .NET 10, C#, Avalonia 12.1.6, CommunityToolkit.Mvvm 8.4.2, xUnit (v2 for Core/Jellyfin/Mpv, v3 for App), Microsoft.Extensions.TimeProvider.Testing.

**Spec:** `docs/superpowers/specs/2026-11-17-matinee-design.md` (unchanged; this plan adds no requirement).

## Assessment

Baseline on `main` at `6bf7d8a` (2026-11-19): `dotnet build Matinee.slnx -c Release` has 0 warnings. All 534 tests pass (Core 155, Jellyfin 70, Build 18, Mpv 31, App 260).

The code is in good shape. The layering is clean: Core has no UI or HTTP, Jellyfin and Mpv sit behind `IMediaServer` and `IPlayer`, and the App composes everything by hand. Threading rules are written down and followed. Secrets are kept out of URLs and logs. The image pipeline (disk cache, display-tracked LRU) is careful and well tested, and so are the build tool and CI. This pass found **no architectural problems**. What it did find is this:

1. **Two questionable error paths** (Tasks 1–2):
   - **Unobserved faults on Home and Series.** `HomeViewModel.LoadAsync` awaits the libraries before Next Up and Resume, and `SeriesViewModel.LoadAsync` awaits the seasons before the details. When the first await throws (for example, the server is down), the other tasks are never observed. `App.axaml.cs` sends `TaskScheduler.UnobservedTaskException` to `HandleUnhandled`. So some time later, at a GC, the user gets a stray "Something went wrong." notice on top of the page's correct "Can't reach …".
   - **A failed token delete strands the user.** `SessionGuard.RunAsync` calls `secrets.DeleteToken()` before `root.ShowLogin(...)`. If the delete throws (`IOException`, `UnauthorizedAccessException`: a locked or read-only `token.bin`), the user is never sent to login. They stay on a shell whose every request answers 401.
2. **The same small idioms, copied many times** (Tasks 3–7):
   - capturing the UI `SynchronizationContext` and posting to it: 6 copies;
   - "is this a network failure / an unexpected reply": 3 copies of the predicate, plus the message mapping;
   - "S2 E5" episode labels: 5 copies, each slightly different;
   - filling the audio and subtitle pickers: 2 copies (Details, Player);
   - "remember this pick for the series and save quietly": 2 copies (Details, `PlaybackSession`);
   - `TrackMemoryStore` hand-rolling the atomic write that `AtomicJsonFile` already provides;
   - the `item is { Kind: Episode, SeriesId: { Length: > 0 } id }` test: 3 copies;
   - "the player's duration, else the server's runtime": 3 copies.
3. **Fragile state in `PlayerViewModel`** (Task 7):
   - whether a duration was already known is read back from the label (`DurationLabel != "--:--"`);
   - the episode menu is regrouped and replaced on every session change, which includes every countdown tick.
4. **An unlocked state write in `MpvPlayer`** (Task 8): `LoadAsync` resets `_state` on the caller's thread while the event thread does read-modify-write on it. An update in flight for the previous file can overwrite the reset, or the reset can drop that update. The effect is brief, but it's a real race.

### Considered and left alone

- **`SettingsStore.Load()` reads `settings.json` on every call** (player start, every plan, segment resolution). The file is tiny, no call is in a hot path, and "read each time, so a change applies to the next play" is the intent the code documents. Caching it would add invalidation for no measurable gain.
- **The libmpv hash is in three places** (`build/deps.json`, `Matinee.Mpv.csproj`, `PublishLayoutTests`). `DepsManifestTests` already fails when the first two disagree. Making MSBuild derive the hash from the JSON would add more build logic than it saves.
- **`PlaybackSession` (403 lines) and `PlayerViewModel` (477 lines)** are large but cohesive. Splitting them would spread one state machine across several files.
- **`spikes/VideoOverlaySpike`** isn't in the solution. It's the evidence the overlay design doc cites, so it stays.
- **Micro-optimizations** (`DiskImageCache.PathFor` allocating per character, an interpreted regex in `TrackSelector`): not measurable at this app's scale.

### Questionable behaviour to raise, not part of this plan

- **Unexpected errors leave no trace.** `AppServices.HandleUnhandled` throws the exception away and shows "Something went wrong.", and mpv's warnings go only to `Debug.WriteLine`. A user who hits a bug has nothing to send. A small, opt-in, token-redacted error log (like `StartupTrace`'s `trace.log`) would fix this. That's a feature, so it needs its own decision.
- **The shell's server-name fallback is wrong.** `AppServices.CreateShell` falls back to `server.ToString()`, which prints the type name (`Matinee.Jellyfin.JellyfinServer`). Today it can't be reached, because `Account` is always set together with `Server`. It should be `Session.ServerUri.Host`, or the parameter should be non-nullable.
- **`VideoHost.ChildDestroying` is raised but never subscribed to.** The "mpv must be gone first" guarantee is actually upheld by `RootViewModel` keeping `Player` until close. The event can be deleted, or `PlayerView` can assert on it. Task 8 deletes it.

## Global Constraints

- `TreatWarningsAsErrors` stays on, and the build has 0 warnings.
- Projects under `src/` other than the App stay `IsAotCompatible`: no reflection, source-generated JSON only.
- No change to what the user sees or what goes to the server, apart from Tasks 1–2.
- Every existing test keeps passing unchanged. A test may change only where a task names it.
- Work on a branch (`refactor/code-quality-pass`), one commit per task, ending each message with the repo's Co-Authored-By trailer.
- Full check after each task: `dotnet build Matinee.slnx -c Release` and `dotnet test Matinee.slnx -c Release --no-build`.

## Review Focus

1. **The UI-context helper (Task 3).** It has two semantics: `Post` always defers, and `Run` runs inline when already on the context. `PlaybackSession` must keep its always-defer behaviour: countdown ticks re-enter the session. The view models must keep run-inline. A swap here would break things quietly. Task 3's tests pin both.
2. **`TrackMemoryStore` over `AtomicJsonFile` (Task 6).** A file locked by antivirus must still load as empty, not throw. Task 6 adds a test for this.
3. **The episode-menu cache (Task 7).** It must rebuild when the current episode changes, so the "now playing" highlight moves after autoplay. Task 7's test pins this.
4. **`TrackPicker` (Task 5).** It must keep "Off" as the subtitle selection when no subtitle index is set. It must also never call back into the session while loading (the `_syncing` / `_preselecting` guards). The existing Details and Player tests cover this, so run them unchanged.
5. **The Home fix (Task 1).** Next Up, Resume and the libraries must still start together. `HomeLoadsAllSectionsConcurrently` must stay green unchanged.

---

### Task 1: Home and Series observe every task they start

**Files:**
- Modify: `src/Matinee.App/Features/Home/HomeViewModel.cs` (`LoadAsync`)
- Modify: `src/Matinee.App/Features/Series/SeriesViewModel.cs` (`LoadAsync`)
- Test: `tests/Matinee.App.Tests/HomeViewModelTests.cs`, `tests/Matinee.App.Tests/SeriesViewModelTests.cs`

**Interfaces:** none new.

- [ ] **Step 1: Write the failing tests.** Add an unobserved-fault probe to both test classes: subscribe to `TaskScheduler.UnobservedTaskException` and record into a list. In `Dispose`, unsubscribe.
  - `HomeFailureLeavesNoUnobservedFault`:
    - `_f.Server.BeforeCall = (m, _) => throw new HttpRequestException("down")` for every member;
    - run `home.OnNavigatedToAsync(CancellationToken.None)` inside a helper method marked `[MethodImpl(NoInlining)]`, so no task stays rooted;
    - then `GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();`;
    - assert the recorded list is empty, and `home.ErrorMessage == "Can't reach <fixture server name>."`.
  - `SeriesFailureLeavesNoUnobservedFault`: the same, for `SeriesViewModel` (`GetSeasonsAsync` and `GetItemDetailsAsync` both throw).
- [ ] **Step 2: Run them and check they fail.** Run `dotnet test tests/Matinee.App.Tests -c Release --filter "FullyQualifiedName~LeavesNoUnobservedFault"`. Expected: FAIL, with a recorded unobserved `HttpRequestException`. If the GC doesn't finalize reliably on this machine, loop collect + wait up to 3 times before asserting.
- [ ] **Step 3: Implement.**
  - Home: start all three calls (`nextUp`, `resume`, `libraries`) as today, then `await Task.WhenAll(nextUp, resume, libraries)` before the `latest` fan-out, so a fault in any of them is observed. Keep the second `Task.WhenAll(latest)`. Every call must still start before the first await, so `HomeLoadsAllSectionsConcurrently` holds.
  - Series: `await Task.WhenAll(details, seasons)`, then read both.
- [ ] **Step 4: Run all App tests.** Expected: PASS, including `HomeLoadsAllSectionsConcurrently` unchanged.
- [ ] **Step 5: Commit.** `fix(ui): Home and Series observe every request they start, so a failed load raises no stray notice`

### Task 2: An expired session reaches login even when the token can't be deleted

**Files:**
- Modify: `src/Matinee.App/Navigation/SessionGuard.cs`
- Test: `tests/Matinee.App.Tests/SessionGuardTests.cs`

**Interfaces:** none new.

- [ ] **Step 1: Write the failing test.** `ExpiryStillShowsLoginWhenTheTokenCantBeDeleted`:
  - a secret store whose `DeleteToken` throws `new IOException("locked")`;
  - `await guard.RunAsync(() => throw new AuthExpiredException())`;
  - assert it doesn't throw, the root shows the login screen with `SessionGuard.ExpiredMessage`, and a second expired call doesn't show login again.
- [ ] **Step 2: Run it and check it fails** with the `IOException` escaping.
- [ ] **Step 3: Implement.** Wrap `secrets.DeleteToken()` in `try … catch (Exception e) when (e is IOException or UnauthorizedAccessException)`. Comment that the next start reads the old token, gets a 401, and lands here again. `ShowLogin` always runs.
- [ ] **Step 4: Run `SessionGuardTests`.** Expected: PASS.
- [ ] **Step 5: Commit.** `fix(ui): an expired session goes to login even when token.bin can't be deleted`

### Task 3: One helper for posting to the UI context

**Files:**
- Create: `src/Matinee.Core/Threading/UiContext.cs`
- Modify:
  - `src/Matinee.Core/Playback/PlaybackSession.cs` (constructor `_post`, `Post`);
  - `src/Matinee.App/Features/Player/PlayerViewModel.cs` (constructor `_post`);
  - `src/Matinee.App/Navigation/RootViewModel.cs`, `src/Matinee.App/Features/Login/LoginViewModel.cs`, `src/Matinee.App/Features/Library/LibraryViewModel.cs`, `src/Matinee.App/Features/Search/SearchViewModel.cs` (each one's `_ui` + `OnUi`).
- Test: `tests/Matinee.Core.Tests/UiContextTests.cs`

**Interfaces:**
- Produces: `public sealed class UiContext` in `Matinee.Core.Threading`, with:
  - `public static UiContext Capture()`: wraps `SynchronizationContext.Current`, which may be null;
  - `public void Post(Action action)`: posts to the context, or runs inline when there is none;
  - `public void Run(Action action)`: inline when there's no context or the caller is already on it, otherwise posts;
  - `public Action<Action> AsPost()`: `Post` as a delegate, for the existing `Action<Action>? post` parameters.

- [ ] **Step 1: Write the failing tests** with a recording `SynchronizationContext` subclass (`Post` queues the callback):
  - `PostWithoutContextRunsInline`;
  - `PostOnContextAlwaysQueues`: install the context with `SynchronizationContext.SetSynchronizationContext` before `Capture`. While on it, `Post` queues one callback and doesn't run it;
  - `RunOnContextRunsInline`;
  - `RunFromAnotherThreadQueues`: call `Run` from `Task.Run`, and the callback is queued.
- [ ] **Step 2: Run them and check they fail** (`UiContext` doesn't exist).
- [ ] **Step 3: Implement `UiContext`, then switch the callers over.**
  - `PlaybackSession` and `PlayerViewModel` keep their `Action<Action>? post` parameters, defaulting to `UiContext.Capture().AsPost()`.
  - The four view models replace `_ui` + `OnUi` with a `private readonly UiContext _ui = UiContext.Capture();` field and `_ui.Run(...)`.
- [ ] **Step 4: Run the full check.** Expected: PASS.
- [ ] **Step 5: Commit.** `refactor: one UiContext helper replaces six copies of the synchronization-context capture`

### Task 4: One classifier for server errors

**Files:**
- Create: `src/Matinee.App/Features/Shell/ServerErrors.cs`
- Modify:
  - `src/Matinee.App/Features/Shell/ShellContext.cs`: remove `ServerPageViewModel.Unreachable`;
  - `src/Matinee.App/Features/Shell/ShellViewModel.cs` (`PlayAsync`);
  - `src/Matinee.App/Features/Login/LoginViewModel.cs`: remove `Unreachable` and `UnexpectedReply`;
  - `src/Matinee.App/Features/Search/SearchViewModel.cs`.
- Test: `tests/Matinee.App.Tests/ServerErrorsTests.cs`

**Interfaces:**
- Produces: `public static class ServerErrors`, with:
  - `bool IsUnreachable(Exception e)`: `HttpRequestException`, `TaskCanceledException` or `TimeoutException`, exactly as today;
  - `bool IsUnexpectedReply(Exception e)`: `System.Text.Json.JsonException` or `InvalidDataException`.

- [ ] **Step 1: Write the failing tests.** Run `IsUnreachable_` and `IsUnexpectedReply_` as `[Theory]`s over the exception types above (true), plus `InvalidOperationException` and `AuthExpiredException` (false for both).
- [ ] **Step 2: Run them and check they fail.**
- [ ] **Step 3: Implement it and replace the three predicate copies.** The message texts stay where they are: they differ per screen on purpose.
- [ ] **Step 4: Run the full check.** Expected: PASS.
- [ ] **Step 5: Commit.** `refactor(ui): one ServerErrors classifier for unreachable and unexpected-reply failures`

### Task 5: Episode labels and the track pickers, once each

**Files:**
- Modify: `src/Matinee.App/Formatting/Labels.cs`
- Create: `src/Matinee.App/Features/Details/TrackPicker.cs`
- Modify:
  - `src/Matinee.App/Features/Details/DetailsViewModel.cs` (`Subtitle`, the option filling in `LoadAsync`);
  - `src/Matinee.App/Features/Player/PlayerViewModel.cs` (`ShowItem`, `EpisodeTitle`, `BuildEpisodeMenu`, `OnSessionChanged`);
  - `src/Matinee.App/Features/Search/SearchViewModel.cs` (`WhereEpisodeIs`);
  - `src/Matinee.App/Features/Series/SeasonViewModel.cs`;
  - the XAML bindings of `DetailsView.axaml` and `PlayerOverlayView.axaml`, if they bind `AudioOptions` / `SelectedAudio` directly.
- Test: `tests/Matinee.App.Tests/LabelsTests.cs`, `tests/Matinee.App.Tests/TrackPickerTests.cs`

**Interfaces:**
- Produces in `Labels`:
  - `string? EpisodeCode(MediaItem item)`: `"S2 E5"`, or null without both numbers;
  - `string SeriesAndCode(MediaItem item)`: `"Show · S2 E5"`, dropping missing parts and possibly `""`;
  - `string CodeAndName(MediaItem item)`: `"S2 E5 · Name"`, or the name;
  - `string NumberAndName(MediaItem item)`: `"E5 · Name"`, or the name.
  - `NextUp` uses `EpisodeCode` internally.
- Produces: `public sealed partial class TrackPicker : ObservableObject`, with:
  - `ObservableCollection<TrackOption> AudioOptions` and `SubtitleOptions`;
  - observable `TrackOption? SelectedAudio` and `SelectedSubtitle`;
  - `void Load(PlaybackSource source, TrackSelection picked)`: fills both lists ("Off" first among the subtitles) and selects without raising `Picked`;
  - `void Show(TrackSelection tracks)`: reselects without raising `Picked`. Audio keeps the current selection when there's no match, and subtitles fall back to `TrackOption.Off`;
  - `event Action? Picked`: raised only by a user change to a non-null selection.
  - `DetailsViewModel` and `PlayerViewModel` each expose one `public TrackPicker Tracks { get; }`, and the XAML binds `Tracks.AudioOptions` and so on.

- [ ] **Step 1: Write the failing tests.**
  - Labels: one `[Theory]` per function, each with a full episode, missing numbers, missing series name, and a movie. The expected strings are the ones the five call sites produce today: copy them from `DetailsViewModelTests`, `SearchViewModelTests` and `PlayerViewModelTests`.
  - TrackPicker:
    - `LoadSelectsWithoutRaisingPicked`;
    - `SubtitleWithoutIndexSelectsOff`;
    - `UserChangeRaisesPicked`;
    - `NullSelectionIsNotAPick` (a ComboBox teardown);
    - `ShowKeepsAudioWhenNoMatch`.
- [ ] **Step 2: Run them and check they fail.**
- [ ] **Step 3: Implement it, then switch the callers over.**
  - Details: `Remember` subscribes to `Tracks.Picked`.
  - Player: `Picked` calls `_session.SelectAudio` / `SelectSubtitle`.
  - The `_preselecting` / `_syncing` guards for the pickers go away. Keep `_syncing` for `Volume`.
- [ ] **Step 4: Run the full check.** Expected: PASS. `DetailsViewModelTests`, `PlayerViewModelTests` and `DetailsViewTests` may only change their property paths (`vm.SelectedAudio` becomes `vm.Tracks.SelectedAudio`), never their assertions.
- [ ] **Step 5: Commit.** `refactor(ui): episode labels live in Labels; Details and the player share one TrackPicker`

### Task 6: Track memory: one way to remember a pick, one way to write the file

**Files:**
- Create: `src/Matinee.Core/Models/MediaItemExtensions.cs`
- Modify:
  - `src/Matinee.Core/Tracks/TrackMemoryStore.cs`;
  - `src/Matinee.Core/Playback/PlaybackSession.cs` (`Remember`, `SaveQuietlyAsync`, the `StartAsync` episode check);
  - `src/Matinee.Core/Playback/PlaybackPlanner.cs` (`Plan`);
  - `src/Matinee.App/Features/Details/DetailsViewModel.cs` (`Remember`, `SaveQuietly`).
- Test: `tests/Matinee.Core.Tests/TrackMemoryStoreTests.cs`, `tests/Matinee.Core.Tests/MediaItemExtensionsTests.cs`

**Interfaces:**
- Produces: `public static string? SeriesKey(this MediaItem item)` in `Matinee.Core`. It returns `SeriesId` for an `Episode` with a non-empty `SeriesId`, and null otherwise.
- Produces on `TrackMemoryStore`:
  - `void RememberPick(string seriesId, AudioTrack? audio, SubtitleTrack? subtitle)`: `Set(seriesId, TrackPreferences.FromPick(audio, subtitle, Get(seriesId)))` under the store's lock;
  - `Task<bool> TrySaveAsync()`: `SaveAsync(CancellationToken.None)`, returning false on `IOException` or `UnauthorizedAccessException`.
- `SaveAsync` writes through `AtomicJsonFile.WriteAsync`, and loading goes through `AtomicJsonFile.Read`.

- [ ] **Step 1: Write the failing tests.**
  - `SeriesKey`: `[Theory]` over an episode with a series (its id), an episode with an empty series id (null), and a movie (null).
  - Store:
    - `RememberPickKeepsPreviousSubtitleLanguageWhenTurnedOff`;
    - `TrySaveAsyncReturnsFalseWhenDirectoryIsAFile`: point `dataDirectory` at an existing file;
    - `LockedFileLoadsEmpty`: open `track-memory.json` with `FileShare.None` and assert `Get` returns null;
    - `SaveLeavesNoTmpFile`.
- [ ] **Step 2: Run them and check they fail** (the members don't exist yet).
- [ ] **Step 3: Implement it, then switch the three callers to `SeriesKey()`, `RememberPick` and `TrySaveAsync`.** `PlaybackSession.PendingSave` and `DetailsViewModel.PendingSave` stay, typed `Task?`.
- [ ] **Step 4: Run the full check.** Expected: PASS.
- [ ] **Step 5: Commit.** `refactor(core): TrackMemoryStore remembers picks and writes through AtomicJsonFile; MediaItem.SeriesKey`

### Task 7: The player's known duration, its marks and its episode menu

**Files:**
- Modify:
  - `src/Matinee.Core/Playback/IPlayer.cs`: add the extension next to `PlayerState`;
  - `src/Matinee.Core/Playback/PlaybackSession.cs` (`TryResolveSegments`, `SeekedBackFromEnd`);
  - `src/Matinee.App/Features/Player/PlayerViewModel.cs` (`Duration`, `OnStateChanged`, `OnSessionChanged`).
- Test: `tests/Matinee.Core.Tests/PlaybackSessionTests.cs`, `tests/Matinee.App.Tests/PlayerViewModelTests.cs`

**Interfaces:**
- Produces: `public static TimeSpan? KnownDuration(this PlayerState state, PlaybackSource source)` in `Matinee.Core.Playback`. It returns `state.Duration`, else `source.Duration` when it's above zero, else null.
- `OnEndedAsync` keeps `?? Current.Source.Duration` for the Stopped position (zero is fine there).

- [ ] **Step 1: Write the failing tests.**
  - `KnownDurationPrefersPlayerThenPositiveRuntime`: a `[Theory]` over (player 10 min, source 5 min) → 10 min, (null, 5 min) → 5 min, and (null, 0) → null.
  - `EpisodeMenuIsNotRebuiltOnCountdownTicks`: drive the session to an "up next" offer with a fake time provider. Capture `vm.EpisodeMenu`, advance 3 s, and assert `ReferenceEquals` with the captured list.
  - `EpisodeMenuMovesHighlightAfterSwitch`: after an episode switch, the entry with `IsCurrent` is the new episode.
- [ ] **Step 2: Run them and check they fail** (the first doesn't compile, the second fails on reference equality).
- [ ] **Step 3: Implement.**
  - Replace the three duration fallbacks with `KnownDuration`.
  - In `PlayerViewModel`, replace `hadDuration` (the label comparison) with a `TimeSpan? _marksDuration` field. `UpdateMarks` runs when the known duration differs from it, or when the session's `Segments` reference changed.
  - Rebuild `EpisodeMenu` only when `(_session.Episodes reference, current item id)` differs from the last build.
- [ ] **Step 4: Run the full check.** Expected: PASS.
- [ ] **Step 5: Commit.** `refactor(player): one KnownDuration; marks and the episode menu rebuild only when their inputs change`

### Task 8: `MpvPlayer` state writes under one lock; drop dead code

**Files:**
- Modify: `src/Matinee.Mpv/MpvPlayer.cs`, `src/Matinee.App/Platform/Windows/VideoHost.cs`

**Interfaces:** none new.

- [ ] **Step 1: Implement.**
  - Take `_gate` around the read-modify-write of `_state` in `OnProperty`. Raise the throttle signal after releasing the lock.
  - Do the same around the reset in `LoadAsync`.
  - Fold the identical bodies of `SelectAudio` and `SelectSubtitle` into `private (PlayerMedia? Media, IReadOnlyList<MpvTrack> Tracks) Snapshot()`.
  - Move the `_destroyed` field up with the other fields.
  - Delete `VideoHost.ChildDestroying` (raised, never subscribed to).

  A test can't trigger the race deterministically. The existing `MpvPlayerTests` (real libmpv, null video) cover the behaviour.
- [ ] **Step 2: Run `dotnet test tests/Matinee.Mpv.Tests -c Release`, then the full check.** Expected: PASS.
- [ ] **Step 3: Commit.** `refactor(mpv): state updates take the player's lock; one track snapshot; drop the unused ChildDestroying event`
