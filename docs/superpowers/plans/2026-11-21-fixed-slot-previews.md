# Fixed-Slot Seek-Bar Previews Implementation Plan (plan 11)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Seek-bar previews become fixed 10 s slots, one thumbnail each, shown at once and never swapped. They're made
by the hidden mpv from the start of playback, saved on disk as small JPEGs, and bounded by an adjustable limit
(200 MB by default).

**Architecture:**
- **Core, pure logic:**
  - `PreviewSlots`: slot arithmetic and the halving fill order.
  - `PreviewGate`: when the fill and the hover may grab.
  - `SlotTable`: per-slot state, and which slot to grab next.
- **App:**
  - `PreviewJpeg`: encode a frame with SkiaSharp; decode on the UI side with Avalonia.
  - `PreviewDiskCache`: one folder per video, atomic writes, least-recently-played trimming.
  - `TrickplayService` becomes slot-based. `PlayerViewModel` shows the hovered slot's image or the time alone.
- **Goes away:** the stand-in and exact-grab machinery (`FrameStore`, `ReadBudget`, `CoarseSchedule`, `TrickplayGate`,
  `Nearest`).

**Tech Stack:** .NET 10, C#, Avalonia 12.1.6 (with SkiaSharp under it), CommunityToolkit.Mvvm 8.4.2, libmpv
(pinned), xUnit (v2 for Core/Jellyfin/Mpv, v3 + `Avalonia.Headless.XUnit` for App).

**Spec:** `docs/superpowers/specs/2026-11-21-fixed-slot-previews-design.md`. Read its "Settled after the builder
check" section: those calls are binding here.

## Global Constraints

- `TreatWarningsAsErrors` stays on, and the build has 0 warnings. Projects under `src/` other than the App stay
  `IsAotCompatible`.
- Each change gets a test that fails first. Existing tests that pinned the stand-in or exact-grab behavior are
  replaced, and each task names the ones it removes.
- No token, header or stream URL is ever written to disk. A cache folder name is a hash of the item ID, the media
  source ID, the duration and the bitrate.
- Nothing is sent off the machine except reads of the stream the player already reads (and the server's trickplay
  tiles, as today).
- Slot length is 10 s for frames Matinee makes. Server tiles use the manifest's `Interval`.
- A slot's thumbnail is grabbed at the middle of the slot. It's 320 px wide (`PreviewWidth`, unchanged) and stored as
  a JPEG at quality 75.
- Fill gate: the player isn't stalled, and one of these holds: 10 s or more buffered ahead, the cache is full, the
  buffer reaches the end of the file, or playback is paused. An unknown buffer counts as not healthy unless paused.
- Hover gate: the player isn't stalled.
- Disk limit choices: 50, 100, 200 (default), 500, 1000 and 2000 MB. An advisory shows below 100 MB.
- The work is on branch `fix/qol-followups` (its PR isn't open yet), one commit per task, each message ending with
  `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Full check after each task: `dotnet build Matinee.slnx -c Release` and `dotnet test Matinee.slnx -c Release --no-build`.
  If the Release folder is locked (the app is running), use `-c Debug` for both.

## Review Focus

1. **The image never changes while the pointer stays in one slot.** That holds even when the slot's grab finishes
   while the pointer moves inside the slot, and when a neighbour's grab lands. Task 7 tests moving within a slot
   across a grab completion.
2. **A torn or corrupt thumbnail file is never shown.** A crash mid-write, or a 0-byte or truncated `.jpg` left by an
   older run, is skipped when loading and grabbed again. Task 4 tests a truncated file and a 0-byte file.
3. **The current video is never trimmed, even when it alone exceeds the limit** (a long film with a 50 MB limit).
   Task 4 tests `Trim` with the kept video over the limit.
4. **Very short, zero or unknown durations.** A 3 s clip gets one slot. A duration of 0 gets no previews (only the
   time shows), and nothing divides by zero. Task 1 tests 0, 3 s, exactly 10 s and 10.001 s.
5. **Hovering during a stall, then recovery.** The slot under the pointer is grabbed once playback recovers, if the
   pointer is still there, and not at all if it left. Task 6 tests both.

---

### Task 1: Slot arithmetic and the gates (Core)

**Files:**
- Create: `src/Matinee.Core/Trickplay/PreviewSlots.cs`
- Modify: `src/Matinee.Core/Trickplay/TrickplayLogic.cs`. Add `PreviewGate`. Leave `TrickplayGate`, `CoarseSchedule`,
  `ReadBudget` and `FrameStore` for now (Task 9 removes them).
- Test: `tests/Matinee.Core.Tests/Trickplay/PreviewSlotsTests.cs` (new)

**Interfaces:**
- Produces:
  - `public sealed record PreviewSlots(TimeSpan Duration, TimeSpan Interval)` with:
    - `int Count`: `ceil(Duration / Interval)`, or 0 when either is ≤ 0;
    - `int IndexOf(TimeSpan position)`: clamped to `[0, Count-1]`, or -1 when `Count` is 0;
    - `TimeSpan Middle(int index)`: the middle of `[index × Interval, min((index+1) × Interval, Duration))`;
    - `IReadOnlyList<int> FillOrder()`: every index exactly once, by halving (middle, then quarters, …), as
      `CoarseSchedule` orders today.
  - `public static class PreviewGate` with:
    - `bool CanFill(PlayerState state, bool cacheFull, TimeSpan duration)`;
    - `bool CanHover(PlayerState state) => !state.IsBuffering`.

    `CanFill` returns false while `IsBuffering`. Otherwise it returns true when paused, or when `cacheFull`, or when
    `BufferedAhead >= 10 s`, or when `BufferedUntil >= duration - 1 s`. Otherwise false, including when
    `BufferedAhead` is null.

- [ ] **Step 1: Write the failing tests**

```csharp
[Theory]
[InlineData(0, 0)]
[InlineData(3, 1)]
[InlineData(10, 1)]
[InlineData(10.001, 2)]
[InlineData(1440, 144)]
public void CountCoversTheVideo(double seconds, int expected) =>
    Assert.Equal(expected, new PreviewSlots(TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(10)).Count);

[Fact]
public void IndexOfClampsAndMiddleSitsInTheSlot()
{
    var slots = new PreviewSlots(TimeSpan.FromSeconds(25), TimeSpan.FromSeconds(10));
    Assert.Equal(0, slots.IndexOf(TimeSpan.Zero));
    Assert.Equal(1, slots.IndexOf(TimeSpan.FromSeconds(19.9)));
    Assert.Equal(2, slots.IndexOf(TimeSpan.FromSeconds(99)));
    Assert.Equal(0, slots.IndexOf(TimeSpan.FromSeconds(-1)));
    Assert.Equal(TimeSpan.FromSeconds(5), slots.Middle(0));
    Assert.Equal(TimeSpan.FromSeconds(22.5), slots.Middle(2)); // the last, shorter slot
}

[Fact]
public void ZeroDurationHasNoSlots() => Assert.Equal(-1, new PreviewSlots(TimeSpan.Zero, TimeSpan.FromSeconds(10)).IndexOf(TimeSpan.Zero));

[Fact]
public void FillOrderVisitsEverySlotOnceStartingInTheMiddle()
{
    var order = new PreviewSlots(TimeSpan.FromSeconds(1440), TimeSpan.FromSeconds(10)).FillOrder();
    Assert.Equal(Enumerable.Range(0, 144), order.Order());
    Assert.Equal(72, order[0]);
}
```

  `PreviewGate` gets a `[Theory]` over these cases:

  | Buffering | Paused | Ahead | Until | Cache full | Expected |
  |---|---|---|---|---|---|
  | yes | — | — | — | — | false |
  | no | yes | null | — | — | true |
  | no | no | 10 s | — | — | true |
  | no | no | 9 s | — | no | false |
  | no | no | 9 s | — | yes | true |
  | no | no | 3 s | duration − 0.5 s | — | true |
  | no | no | null | — | no | false |

  Plus `CanHover`: false while buffering, true otherwise.

- [ ] **Step 2: Run them to verify they fail** (they don't compile yet).
- [ ] **Step 3: Implement.** Reuse `CoarseSchedule`'s halving queue over indices `[0, Count)`.
- [ ] **Step 4: Run the tests (PASS), then the full check.**
- [ ] **Step 5: Commit** `feat(core): fixed preview slots and their gates`

---

### Task 2: Which slot to grab next (Core)

**Files:**
- Create: `src/Matinee.Core/Trickplay/SlotTable.cs`
- Test: `tests/Matinee.Core.Tests/Trickplay/SlotTableTests.cs` (new)

**Interfaces:**
- Consumes: `PreviewSlots` (Task 1).
- Produces: `public sealed class SlotTable(PreviewSlots slots)`, thread-safe (one `Lock`), with:
  - `void MarkReady(int index)`, `bool IsReady(int index)`, and `int MissingCount`;
  - `void SetHover(int? index)`: queues `index`, then `index-1` and `index+1` (in range, not ready, not in flight, not
    failed). It replaces the previous hover's queue. A grab in flight isn't affected.
  - `int? Next(bool canFill, bool canHover)`: the next slot to grab, which it marks in flight. Priority:
    1. the hover queue (only if `canHover`);
    2. the fill order (only if `canFill`): slots neither ready, nor in flight, nor failed;
    3. the retry pass (only if `canFill`): slots that failed once, in fill order.

    Otherwise null.
  - `void Completed(int index, bool succeeded)`. Success marks the slot ready. Failure marks it failed once, or
    failed for good if it had already failed once.
  - `bool IsFailedForGood(int index)`.

- [ ] **Step 1: Write the failing tests**
  - `FillGoesInHalvingOrder`: `Next(true, true)` three times returns `FillOrder()[0..3]`.
  - `HoverAndNeighboursComeFirst`: after `SetHover(10)`, `Next` returns 10, 9, 11, and then the fill order (skipping
    9–11).
  - `NewHoverReplacesTheOldQueue`: `SetHover(10)`, then `Next` (returns 10, in flight). `SetHover(50)`, then `Next`
    returns 50, 49 and 51, never 9 or 11 first. `Completed(10, true)` still marks 10 ready.
  - `NoHoverGrabWhileStalled`: with `SetHover(10)`, `Next(canFill: false, canHover: false)` is null, and
    `Next(false, true)` returns 10.
  - `FillWaitsForTheGate`: with no hover, `Next(false, true)` is null.
  - `FailedSlotIsRetriedOnceAfterTheFill`: with 3 slots, fail slot A and complete the other two. Next returns A
    once. Fail it again: `IsFailedForGood(A)`, and `Next` is null.
  - `HoverOnAFailedSlotDoesNotRequeueIt`: `SetHover(A)` after A failed for good, then `Next` doesn't return A.
  - `ReadySlotsAreNeverGrabbed`: with every slot `MarkReady` (loaded from disk), `MissingCount == 0` and `Next` is
    null.
- [ ] **Step 2: Run them to verify they fail.**
- [ ] **Step 3: Implement** with an array of states (`Missing`, `InFlight`, `Ready`, `FailedOnce`, `FailedForGood`),
  a hover queue, and a cursor into `FillOrder()`.
- [ ] **Step 4: Run (PASS), then the full check.**
- [ ] **Step 5: Commit** `feat(core): a slot table that schedules preview grabs`

---

### Task 3: JPEG encoding and decoding of preview frames (App)

**Files:**
- Create: `src/Matinee.App/Playback/PreviewJpeg.cs`
- Modify: `src/Matinee.App/Matinee.App.csproj`. Add an explicit `SkiaSharp` `PackageReference` with the version
  Avalonia 12.1.6 already brings in (read it from `src/Matinee.App/obj/project.assets.json`), so nothing new is
  downloaded.
- Test: `tests/Matinee.App.Tests/PreviewJpegTests.cs` (new)

**Interfaces:**
- Consumes: `VideoFrame` (BGRX rows; the 4th byte may be 0).
- Produces:
  - `public static byte[] PreviewJpeg.Encode(VideoFrame frame, int quality = 75)`: treated as opaque
    (`SKAlphaType.Opaque` with `SKColorType.Bgra8888`, honouring `Stride`).
  - `public static IImage? PreviewJpeg.ToImage(byte[] jpeg)`: an Avalonia `Bitmap` from a `MemoryStream`. It returns
    null for bytes that don't decode (never throws).
  - `public static bool PreviewJpeg.LooksComplete(byte[] bytes)`: starts with `FF D8` and ends with `FF D9`.

- [ ] **Step 1: Write the failing tests**
  - `EncodedFrameDecodesOpaqueAndSmall`: a 320×180 gradient frame with alpha 0 and a stride padded to 1344.
    `Encode`, then decode with `SKBitmap.Decode`: the size is 320×180, a centre pixel has alpha 255 and its colour is
    within ±12 of the source, and `bytes.Length < 40_000`.
  - `LooksCompleteRejectsTruncated`: true for `Encode`'s output, false for its first half, for `[]` and for
    `[0xFF, 0xD8]`.
  - `ToImageReturnsNullForGarbage` (`[AvaloniaFact]`): `ToImage([1, 2, 3])` is null.
- [ ] **Step 2: Run them to verify they fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run (PASS), then the full check.**
- [ ] **Step 5: Commit** `feat(player): preview frames as small JPEGs`

---

### Task 4: The preview disk cache (App)

**Files:**
- Create: `src/Matinee.App/Playback/PreviewDiskCache.cs`
- Test: `tests/Matinee.App.Tests/PreviewDiskCacheTests.cs` (new)

**Interfaces:**
- Consumes: `PreviewJpeg.LooksComplete` (Task 3).
- Produces:
  - `public sealed record PreviewCacheKey(string ItemId, string MediaSourceId, TimeSpan Duration, long? Bitrate)`, with
    `string FolderName`: the first 32 hex characters of SHA-256 over
    `"{ItemId}|{MediaSourceId}|{Duration.Ticks}|{Bitrate}"`.
  - `public interface IPreviewStore` with `IReadOnlyDictionary<int, byte[]> Load()` and
    `void Save(int slot, byte[] jpeg)`. Both are called on the previews' background loop. Save never throws (IO
    errors are swallowed and the slot just isn't kept).
  - `public sealed class PreviewDiskCache(string directory)` with:
    - `IPreviewStore Open(PreviewCacheKey key, long limitBytes)`: creates the folder, marks it most recently played
      (sets its last-write time to now), then trims to `limitBytes`, keeping this key;
    - `void Trim(long limitBytes, PreviewCacheKey? keep = null)`: deletes whole folders, least recently played first,
      until the total is at most the limit or only `keep` is left. `keep` is never deleted, even alone over the limit;
    - `long TotalBytes()`.
  - Layout: `<directory>/<FolderName>/<slot>.jpg`. A write goes to `<slot>.jpg.tmp`, then is moved over.
    - `Load` reads every `*.jpg` whose name is an integer and that `LooksComplete`.
    - It deletes stray `*.tmp` files, and files that fail `LooksComplete`.
  - Directory in the app: `Path.Combine(env.DataDirectory, "trickplay")`.

- [ ] **Step 1: Write the failing tests** (all against a `TempDir`)
  - `SavedSlotsLoadBack`: `Open(key, 200 MB)`, then `Save(3, jpeg)` and `Save(7, jpeg)`. A new cache's
    `Open(key, …).Load()` has keys {3, 7} with the same bytes.
  - `OtherKeysDoNotSeeEachOther`: two keys that differ only in bitrate: the second's `Load()` is empty.
  - `FolderNameHoldsNoIdsOrUrls`: `FolderName` is 32 lowercase hex characters and doesn't contain the item ID.
  - `TornAndEmptyFilesAreSkippedAndRemoved`: write `5.jpg` as a truncated JPEG, `6.jpg` as 0 bytes, and
    `8.jpg.tmp`. `Load()` returns none of them, and the three files are gone afterwards.
  - `TrimDropsLeastRecentlyPlayedFirst`: three keys A, B, C of 1 MB each, opened in that order with
    `Directory.SetLastWriteTimeUtc` spaced a minute apart. `Trim(2.5 MB)` removes A only, and `Trim(1.5 MB)` then
    removes B.
  - `TrimNeverDeletesTheKeptVideo`: with only key A at 3 MB, `Trim(1 MB, keep: A)` leaves A.
  - `OpenMarksTheVideoAsJustPlayed`: with A older than B, `Open(A, …)`, then `Trim` down to one folder's worth
    removes B.
  - `SaveSwallowsIoErrors`: with the folder deleted after `Open` and replaced by a file of the same name, `Save` doesn't
    throw.
- [ ] **Step 2: Run them to verify they fail.**
- [ ] **Step 3: Implement.** Sizes come from `FileInfo.Length` summed per folder. Trimming takes no lock across
  processes. A second Matinee instance isn't supported, as for the image cache.
- [ ] **Step 4: Run (PASS), then the full check.**
- [ ] **Step 5: Commit** `feat(player): a bounded disk cache for preview thumbnails`

---

### Task 5: Frame sources open eagerly (App)

**Files:**
- Modify: `src/Matinee.App/Playback/TrickplayService.cs` (the `IFrameSource` interface) and
  `src/Matinee.App/Playback/FrameSources.cs`
- Test: `tests/Matinee.App.Tests/ServerTileFrameSourceTests.cs`

**Interfaces:**
- Produces:
  - `IFrameSource` gains `Task OpenAsync(CancellationToken ct)`.
  - `GrabberFrameSource.OpenAsync` creates and opens the hidden mpv, the same work `GetAsync` does lazily today.
    `GetAsync` still opens on demand if `OpenAsync` wasn't called. A failed open faults both.
  - `ServerTileFrameSource.OpenAsync` returns a completed task.
  - `LastReadBytes` goes from the interface; nothing reads it after Task 6.
- [ ] **Step 1: Write the failing test** `ServerTilesOpenAtOnce`: `OpenAsync` completes and makes no server call.
- [ ] **Step 2: Run it to verify it fails.**
- [ ] **Step 3: Implement.** Update the test fakes implementing `IFrameSource` (`FakeSource`, `NoFrames`,
  `InstantFrames`) to compile. Task 6 rewrites them.
- [ ] **Step 4: Run (PASS), then the full check.**
- [ ] **Step 5: Commit** `refactor(player): preview sources can open before the first grab`

---

### Task 6: `TrickplayService` becomes slot-based (App)

**Files:**
- Modify (rewrite): `src/Matinee.App/Playback/TrickplayService.cs`
- Test: `tests/Matinee.App.Tests/TrickplayServiceTests.cs`. This is a rewrite: every test about coarse budgets, slow
  frames, nearest frames, exact hovers and debouncing is removed with the behavior. The disposal and "nothing posted
  after dispose" tests are kept and adapted.

**Interfaces:**
- Consumes: `PreviewSlots`, `PreviewGate` (Task 1), `SlotTable` (Task 2), `PreviewJpeg.Encode` (Task 3),
  `IPreviewStore` (Task 4), and `IFrameSource.OpenAsync` (Task 5).
- Produces:
  - Constructor: `public TrickplayService(IFrameSource source, PreviewSlots slots, IPlayer player, Action<Action> post,
    IPreviewStore? store = null, Func<PlayerState, bool>? cacheFull = null, Action<Exception>? log = null,
    Func<VideoFrame, byte[]>? encode = null, bool fill = true)`.
    - The `encode` default is `f => PreviewJpeg.Encode(f)`, and tests pass a fake.
    - The `TimeProvider` goes, since there's no debounce.
    - With `fill: false` (server tiles), the background fill and the retry pass never run: `canFill` is passed as
      false. Only the hover slot and its neighbours are grabbed.
  - `PreviewSlots Slots { get; }`, `byte[]? ImageFor(int slot)` (thread-safe), and `void Hover(TimeSpan? position)`,
    which calls `SlotTable.SetHover`.
  - `event Action<int>? SlotReady`: posted, with the slot index.
  - `event Action? Failed`: posted, once, only when `OpenAsync` fails.
  - `void Start()` runs the loop on the thread pool:
    1. loads `store?.Load()` into the images and marks those slots ready;
    2. if `MissingCount > 0`, awaits `source.OpenAsync` (on failure: log, post `Failed`, stop);
    3. loops on `SlotTable.Next(PreviewGate.CanFill(state, cacheFull(state), slots.Duration),
       PreviewGate.CanHover(state))`. A grab runs at `slots.Middle(i)`, then `encode`, then `store?.Save`, then
       `MarkReady`, then posts `SlotReady(i)`. A grab exception (other than cancellation by dispose) is logged as
       `Completed(i, false)`;
    4. when `Next` is null, it waits on a semaphore woken by `Hover` and by `IPlayer.StateChanged`.
  - `DisposeAsync` is as today: it cancels, disposes the source, waits up to 5 s for the loop, and posts nothing
    afterwards.

- [ ] **Step 1: Write the failing tests.** Use a fake source that answers per position, either at once or when the
  test says so, and a fake encoder that returns `[(byte)slot]`.
  - `SavedSlotsShowWithoutOpeningTheSource`: a store holding every slot: `ImageFor` returns them right after `Start`.
    The source's `OpenAsync` is never called and no grab happens.
  - `OpensAsSoonAsStartedWhenSlotsAreMissing`: `OpenAsync` is called before any hover.
  - `FailedOpenTurnsPreviewsOff`: `OpenAsync` throws: `Failed` fires once, and no grab happens.
  - `FillsInHalvingOrderWhileHealthy`: with a healthy player and an instant source, the first three requested
    positions are `Middle(FillOrder()[0..3])`, and each fires `SlotReady` and calls `store.Save`.
  - `FillWaitsWhileTheBufferIsLow`: with `BufferedAhead = 5 s`, nothing is grabbed. After emitting
    `BufferedAhead = 12 s`, the fill starts.
  - `HoverGrabsTheSlotThenItsNeighboursEvenOnALowBuffer`: with `BufferedAhead = 5 s` (fill blocked), `Hover` at 100 s
    requests the middles of slots 10, 9 and 11, in that order.
  - `HoverDuringAStallWaitsForRecovery` (Review Focus 5): `IsBuffering = true`, hover slot 10: no request. Emit
    recovery: slot 10 is requested.
  - `HoverThatLeftDuringAStallIsNotGrabbedLater`: stall, hover slot 10, `Hover(null)`, recover with the fill
    blocked: no request for 10.
  - `NoFillWhenFillIsOff`: `fill: false` with a healthy player: nothing is grabbed until `Hover`, then only that slot
    and its neighbours.
  - `FailedSlotRetriedOnceThenLeftEmpty`: a source failing for slot X: X is requested twice in total. `ImageFor(X)`
    stays null, and `Failed` doesn't fire.
  - `NothingIsPostedAfterDispose`: kept from the existing tests and adapted.
- [ ] **Step 2: Run them to verify they fail.**
- [ ] **Step 3: Implement** as in Interfaces.
- [ ] **Step 4: Run (PASS), then the full check.** `PlayerViewModel` and `AppServices` won't compile until Task 7 and
  Task 9 adapt them, so do those minimal call-site changes in this task: pass `PreviewSlots` instead of `duration`,
  and drop `coarsePass`, `time` and `estimatedFrameBytes`. Keep the build green.
- [ ] **Step 5: Commit** `feat(player): previews are fixed slots, filled from the start and grabbed under the pointer`

---

### Task 7: The player shows the hovered slot, never a stand-in (App)

**Files:**
- Modify: `src/Matinee.App/Features/Player/PlayerViewModel.cs` (seek-bar preview section)
- Test: `tests/Matinee.App.Tests/PlayerViewModelTests.cs`. This replaces `HoverReusesTheShownImageAndFreesReplacedOnes`
  and the fakes `NoFrames` and `InstantFrames` with slot-based versions. The other preview tests (start with
  playback, off by setting, next episode, wait until it plays, closing doesn't wait) are kept and adapted to the new
  constructor.

**Interfaces:**
- Consumes: `TrickplayService.Slots`, `ImageFor`, `Hover` and `SlotReady` (Task 6).
- Produces:
  - `FrameToImage` is replaced by `public Func<byte[], IImage?> JpegToImage { get; init; } = PreviewJpeg.ToImage`.
  - `OnSeekHover(fraction)` sets the time as now. It computes `slot = previews.Slots.IndexOf(position)`; when the
    slot differs from the shown one, it shows `ImageFor(slot)` (or null), then calls `previews.Hover(position)`.
  - On `SlotReady(i)`: if `i` is the hovered slot and nothing is shown for it yet, show it.
  - An image converts once per slot shown, and the one it replaces is disposed (as `ShowFrame` does today).
  - `_exactShown`, `OnPreviewFrame` and the `Nearest` calls go.

- [ ] **Step 1: Write the failing tests** (fake source and encoder as in Task 6; `JpegToImage` makes `FakeImage`s
  tagged with the slot's byte)
  - `HoverShowsTheSlotsSavedImageAtOnce`: a store holding slot 72 of a 24-min video: `OnSeekHover(0.5)` makes
    `Preview` the image for slot 72 with no wait.
  - `HoverOnAMissingSlotShowsTimeThenTheImage`: nothing saved and a held source: after hovering, `Preview` is null
    and `PreviewTime` is set. When the test completes the grab, `Preview` is the slot's image.
  - `ImageNeverChangesWithinASlot` (Review Focus 1): hover at 0.5 (slot 72, held). Complete slot 72, then hover at
    0.5003 (still slot 72), then complete neighbour 73: `Preview` is the same object throughout, and exactly one
    image was made for slot 72.
  - `MovingToAnotherSlotSwapsAndFreesTheOldImage`: hovering slot 72 then slot 80 (both saved): the slot 72 image is
    disposed.
  - `ReadyEventForAnotherSlotChangesNothing`: hover slot 72 (missing), then `SlotReady(73)`: `Preview` stays null.
- [ ] **Step 2: Run them to verify they fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run (PASS), then the full check.**
- [ ] **Step 5: Commit** `fix(player): the preview shows the hovered slot's thumbnail and never swaps it`

---

### Task 8: The storage limit setting (Core + App)

**Files:**
- Modify: `src/Matinee.Core/Settings/AppSettings.cs` (add `PreviewStorageMiB`, default 200, clamped like
  `CacheMiB`, in `Equals`/`GetHashCode`, and the JSON shape and its context if they list fields),
  `src/Matinee.App/Features/Settings/SettingsViewModel.cs` and `SettingsView.axaml`,
  `src/Matinee.App/Features/Shell/ShellContext.cs` (`PreviewDiskCache? Previews = null` as a last optional
  parameter), and `src/Matinee.App/AppServices.cs` (create the cache once and pass it).
- Test: `tests/Matinee.Core.Tests/SettingsStoreTests.cs`, `tests/Matinee.App.Tests/SettingsViewModelTests.cs` and
  `tests/Matinee.App.Tests/SettingsPageTests.cs`

**Interfaces:**
- Consumes: `PreviewDiskCache.Trim` (Task 4).
- Produces:
  - `AppSettings.PreviewStorageMiB` (int, default 200), and `AppSettings.MinPreviewStorageMiB = 50`,
    `MaxPreviewStorageMiB = 2000`.
  - `SettingsViewModel`:
    - `PreviewStorageChoices` (50, 100, 200, 500, 1000 and 2000, plus the saved value if it isn't one of them, as
      `CacheChoices` does) and `PreviewStorageMiB`;
    - `string? PreviewStorageAdvisory`: under 100, "Few videos fit: older ones' previews are made again (reading the
      file again) when you replay them." Otherwise null.
    - Changing `PreviewStorageMiB` saves and then calls `Context.Previews?.Trim(value × 1 MiB)`.
  - `SettingsView`: a "Seek-bar preview storage" `ComboBox` right under "Seek bar previews" (items formatted as
    "200 MB"), with the advisory as a muted `TextBlock` shown when not null.
- [ ] **Step 1: Write the failing tests**
  - `PreviewStorageDefaultsTo200AndRoundTrips` (Core). An old `settings.json` without the field reads as 200.
  - `PreviewStorageBelow100ShowsAnAdvisory`: 50 shows the text, and 100 and 200 show null.
  - `LoweringPreviewStorageTrimsAtOnce`: a fixture context with a real `PreviewDiskCache` holding three videos of
    20 MB each (60 MB in total), seeded with `Open` and `Save` using 20 MB byte arrays that start `FF D8` and end
    `FF D9`. Setting `PreviewStorageMiB = 50` leaves `TotalBytes() <= 50 MiB`, with the least recently played video
    gone.
  - `SettingsPageShowsTheStorageChoice` (headless): the combo exists, selects 200, and shows no advisory.
- [ ] **Step 2: Run them to verify they fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run (PASS), then the full check.**
- [ ] **Step 5: Commit** `feat(settings): seek-bar preview storage, 200 MB by default, with an advisory below 100 MB`

---

### Task 9: Wiring, server tiles, and removing the old machinery (App + Core)

**Files:**
- Modify: `src/Matinee.App/AppServices.cs` (`CreatePreviews`)
- Delete or trim:
  - from `src/Matinee.Core/Trickplay/TrickplayLogic.cs`: `CoarseSchedule`, `TrickplayGate`, `ReadBudget` and
    `FrameStore` (keep `VideoFrame`);
  - from `src/Matinee.App/Playback/FrameImages.cs`: `ToBitmap`, if nothing uses it (keep `CopyOpaque` only if used,
    otherwise delete the file with its tests).
- Test: `tests/Matinee.Core.Tests/Trickplay/TrickplayLogicTests.cs` (remove the tests of the deleted types),
  `tests/Matinee.App.Tests/FrameImagesTests.cs` (remove it with the file, if deleted), and
  `tests/Matinee.App.Tests/ViewSmokeTests.cs` or a new `PreviewWiringTests.cs`.

**Interfaces:**
- Consumes: everything above.
- Produces in `CreatePreviews`:
  - **With server tiles:**
    - `slots = new PreviewSlots(source.Duration, manifest.Interval)`; the tile source is unchanged.
    - `fill: false`, no store, and no `cacheFull`.
    - Only the hovered slot and its neighbours are fetched: no prefetching of other sheets. Crops from one sheet are
      cheap, because the source keeps the sheet's JPEG.
  - **Without tiles:**
    - `slots = new PreviewSlots(source.Duration, TimeSpan.FromSeconds(10))`;
    - `store = previewCache.Open(new PreviewCacheKey(source.ItemId, source.MediaSourceId, source.Duration,
      source.Bitrate), Settings.Load().PreviewStorageMiB × 1 MiB)`;
    - `cacheFull` as today.
  - Skip all of this when `Settings.Load().SeekBarPreviews` is off. That's already true, since the factory isn't
    called then.
- [ ] **Step 1: Write the failing test** `PreviewWiringUsesTheTileIntervalOrTenSeconds`. Expose the
  slot-building as `internal static PreviewSlots AppServices.SlotsFor(PlaybackSource source)` and test both cases:
  a manifest with a 4 s interval gives 4 s slots; no manifest gives 10 s.
- [ ] **Step 2: Run it to verify it fails.**
- [ ] **Step 3: Implement**, then delete the old types and their tests. `grep` for `Nearest(`, `FrameStore`,
  `CoarseSchedule`, `TrickplayGate`, `ReadBudget` and `ToBitmap` across `src/` and `tests/`: none should be left.
- [ ] **Step 4: Run the full check.** 0 warnings, all green.
- [ ] **Step 5: Commit** `refactor(player): wire fixed-slot previews and remove the stand-in machinery`

---

### Task 10: README, notes, and the manual check

**Files:**
- Modify: `README.md` (the seek-bar previews bullet and the Settings list) and
  `docs/superpowers/specs/2026-11-21-fixed-slot-previews-design.md` (Status: built on `fix/qol-followups`).
- [ ] **Step 1:** README:
  - The previews bullet now says thumbnails are one per 10 s stretch, shown as soon as they exist and never swapped,
    made from the start of playback (pausing when the video's buffer is low), and kept on disk.
  - The Settings list gains "seek-bar preview storage (200 MB by default)".
- [ ] **Step 2:** Build in Release (`dotnet build Matinee.slnx -c Release`) for the owner's manual check:
  - **Bar early:** start an episode never played, wait about 15 s, then hover across the bar. Thumbnails should
    appear along its whole length.
  - **Missing stretch:** hover a stretch with no thumbnail yet. The time shows, then the thumbnail appears and
    stays.
  - **Rewatch:** close and reopen the same episode. Every thumbnail should be there at once.
  - **Storage limit:** in Settings, pick 50 MB and check the advisory appears.
- [ ] **Step 3: Commit** `docs: fixed-slot previews in the README`
