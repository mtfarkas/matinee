# Matinee Playback Implementation Plan (plan 3 of 4)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Pressing Play direct-plays the item through libmpv in the main window, with Matinee's own overlay controls on top. The controls are pause/resume, seek by the configured step, a progress bar with chapter and segment marks, volume and mute, fullscreen, auto-hide, audio and subtitle switching that updates series track memory, skip intro/credits, a season and episode menu, and autoplay next with a countdown. Playback start, progress, pause and stop are reported to Jellyfin, and a buffering indicator shows the buffered amount and the download speed.

**Architecture:**
- **`Matinee.Mpv`** (new): a libmpv P/Invoke binding (`MpvHandle`), `IVideoSurface` with the Windows child-window surface, and `MpvPlayer`, which implements Core's `IPlayer`. One event thread per player. Server track indexes map to mpv track ids here.
- **`Matinee.Core`:** gains the `IPlayer` contract, `PlaybackReporter` (start, then progress every 10 s, then stop, serialized) and `PlaybackSession`. The session orchestrates one player lifetime: load, tracks, segments, skip, mid-playback track memory, the episode list, autoplay with a countdown, and episode jumps. It's tested against a fake player.
- **`Matinee.App`:**
  - `Platform/Windows` holds the video host and the overlay window link, which carries the spike's workarounds.
  - `Features/Player` holds `PlayerViewModel` and the overlay views.
  - `RootViewModel` gains a player layer above the shell, so the page stack and scroll positions survive playback.
  - `PlayerLauncher` replaces `PendingPlaybackLauncher`.

**Tech Stack:** .NET 10, C#, Avalonia 12.1.6, CommunityToolkit.Mvvm 8.4.2, libmpv (`libmpv-2.dll`, shinchiro mpv-winbuild-cmake `20261111`), xUnit (2 for Core/Jellyfin/Mpv tests, v3 for App tests), Microsoft.Extensions.TimeProvider.Testing.

**Spec:** `docs/superpowers/specs/2026-11-17-matinee-design.md`

**Inputs:**
- The video overlay spike verdict (`docs/superpowers/spikes/2026-11-17-video-overlay.md`): child window + overlay window, plus workarounds 1–4.
- Plans 1 and 2. Plan 1 deferred minor #1 (zero duration) and plan 2's Esc-in-ComboBox minor belong here.
- `docs/superpowers/notes/2026-11-17-plan2-feedback.md`.

**Decided by the user for this plan (2026-11-18):**
- In windowed playback the 40-DIP title bar stays visible above the video (back button, title, caption buttons). Fullscreen hides it, and the video fills the screen.
- The controls show on hover: the pointer moving over the video shows them, and the pointer leaving the video hides them.
- A single click on the video never pauses or resumes. Only the play/pause button and the keys (Space, K, media key) do. A double-click toggles fullscreen.

## Calls made in this plan (reviewable, not the user's)

- **Placement:** the player lives inside the main window as a layer above the shell, not in its own window. Leaving it returns to the same page, which then refreshes (resume positions and Next Up have changed).
- **Track mapping:** Jellyfin's stream index maps to mpv by *order within type* for embedded tracks, and by URL for external subtitles. Plan 1 noted `ff-index`, but Jellyfin can list external subtitles before the embedded streams, which shifts `Index` away from the ffmpeg index.
- **Zero runtime (plan 1 minor #1):** segments are resolved with mpv's `duration` once it's known, falling back to `PlaybackSource.Duration`. `Duration` stays non-nullable, so no ripple through Jellyfin mapping and tests.
- **Start sequence:** mpv loads paused, the planned tracks are applied on `file-loaded`, then mpv unpauses. That avoids a moment of the wrong audio track.
- **Seeking:** exact seeks (`absolute+exact`, `relative+exact`). The progress bar seeks on release.
- **Autoplay:** the countdown is 10 s and starts at end of file, on the end screen. Autoplay off with a next episode → the end screen offers "Play next" without a countdown. Nothing next (a movie, the last episode) → the player closes itself. The next episode and episode-menu picks play with `ResumeChoice.Resume`.
- **Auto-hide:** while the pointer rests over the video, the controls hide after 3 s without movement, but never while paused, while a menu is open, or while the pointer is over the control bar. The cursor hides with them. The skip button stays visible for its segment's whole length regardless.
- **New settings, without a UI (plan 4 builds the settings page):** seek step, autoplay, hardware decoding, subtitle scale, cache size, and the last volume.
- **Reporting failures** never interrupt playback. A stream that fails (a revoked token included) closes the player with a notice, and the refreshed page then meets the session guard as usual.

## Global Constraints

- **Build settings (from plans 1 and 2):**
  - `net10.0`, `Nullable` enabled, `TreatWarningsAsErrors`.
  - Projects under `src/` except the App are `IsAotCompatible`, `Matinee.Mpv` included: `LibraryImport` only, no reflection.
- **libmpv pin:**
  - shinchiro mpv-winbuild-cmake release `20261111`, asset `mpv-dev-x86_64-20261111-git-bcde6b93cc.7z` (sha256 `273c079b11ea5575822f972756f4c9a71149a5c10130353abeb8586738938452`);
  - its `libmpv-2.dll` has sha256 `88504ee5560942a955405e99dfb5971368e4cf851321f36565bf2a667271db1b`.
  - The build never downloads it. It finds it in `$(MATINEE_MPV_DIR)`, otherwise in the nearest `lib\mpv\` at or above the project directory. That covers worktrees under `D:\src\matinee\.claude\worktrees\…`, since `D:\src\matinee\lib\mpv\libmpv-2.dll` is already there.
- **Direct play only:**
  - mpv opens `PlaybackSource.StreamUri` unchanged (`/Videos/{id}/stream?static=true&mediaSourceId=…`);
  - no transcode parameters, ever;
  - external subtitles go in through the `sub-files` option, set as a string list node.
- **The token never appears in a URL, a log line, an exception message or a notice.**
  - It reaches mpv only through `change-list http-header-fields append "Authorization: …"`, after `mpv_initialize` and before `loadfile` (spike workaround 3).
  - `log-file` is never set. Log messages come from `mpv_request_log_messages(ctx, "warn")` and are redacted (spike workaround 4).
  - `config=no`, so a user `mpv.conf` can't turn a log file or the OSC back on.
- **mpv options (exact):**

  | Option | Value |
  |---|---|
  | `config` | `no` |
  | `terminal` | `no` |
  | `load-scripts` | `no` |
  | `ytdl` | `no` |
  | `idle` | `yes` |
  | `wid` | the child HWND |
  | `vo` | `gpu-next` |
  | `gpu-api` | `d3d11` |
  | `hwdec` | `auto-safe` (setting on) or `no` |
  | `target-colorspace-hint` | the value Task 1 records |
  | `osc` | `no` |
  | `input-default-bindings` | `no` |
  | `input-vo-keyboard` | `no` |
  | `input-cursor` | `no` |
  | `cursor-autohide` | `no` |
  | `keep-open` | `yes` |
  | `cache` | `yes` |
  | `demuxer-max-bytes` | `{CacheMiB}MiB` (default 300) |
  | `demuxer-max-back-bytes` | `64MiB` |
  | `sub-scale` | `{SubtitleScale}` (default 1.0) |
  | `volume-max` | `100` |

- **Video architecture (spike verdict):**
  - mpv renders into a native child HWND (`NativeControlHost`).
  - The controls are an owned, borderless, transparent Avalonia window kept over the video area in physical pixels.
  - mpv's own OSC is off, and mpv never sees mouse or keyboard input.
- **Reporting:**
  - `Sessions/Playing` after the file loads;
  - `Sessions/Playing/Progress` every 10 s, and immediately on pause, unpause or a track change;
  - `Sessions/Playing/Stopped` once per item, on stop, end, episode switch, window close or failure.
  - All in order; a stop waits at most 3 s.
- **Track memory:** per series, by language + mode + the subtitle's title tag. Every mid-playback change goes through `TrackPreferences.FromPick` and `TrackMemoryStore.Set` + `SaveAsync`. Movies never write memory.
- **Not in v1:** playback speed, auto-skip, transcoding, the mpv OSC.
- **Theme:** plan 2's tokens (`Bg`, `Surface`, `Text`, `TextMuted`, `Accent`, `ProgressTrack`, …). The overlay is flat: a `#000000` gradient at 60 % → 0 % behind the control bar, no shadows.
- **Threading:**
  - mpv events are raised on the player's event thread and posted to the UI thread through the `post` delegate given to `MpvPlayer`.
  - No blocking libmpv call on the UI thread: `mpv_terminate_destroy` runs on a worker.
  - mpv is destroyed before its child HWND.

## Review Focus

1. **The stream stalls or the connection drops mid-play** (the Pi is busy, Tailscale drops).
   - Expected: the buffering indicator shows while stalled, and playback continues when data returns.
   - A hard stream error closes the player with "Couldn't keep playing {title}." and reports stop once, best effort. Never a crash or a frozen window.
   - Pinned in Task 7 (`PlayerFailureReportsStopAndRaisesFailed`) and Task 9 (`BufferingLabelShowsOnlyWhileStalled`).
2. **The token leaks** into a URL, an mpv log line or an error message.
   - Expected: it never does.
   - Pinned in Task 2 (`RedactRemovesTokens`) and Task 4 (`StreamRequestCarriesHeaderIntactAndNoTokenInUrl`, `IgnoresUserConfigAndWritesNoLog`, `UnreachableStreamFailsWithoutToken`).
3. **Server and mpv track numbering disagree:** external subtitles listed first, tracks without a language tag, a selection that isn't in the file.
   - Expected: the picked track plays. An unknown index turns subtitles off rather than guessing.
   - Pinned in Task 4 (`TrackMap` tests).
4. **Leaving mid-play** (closing the window, session expiry, an episode switch, Esc).
   - Expected: stop is reported exactly once per item, mpv is destroyed before its window, and nothing hangs longer than ~3 s on a dead server.
   - Pinned in Task 5 (`StopGivesUpAfterThreeSeconds`), Task 7 (`EpisodeJumpReportsStopOnceThenStartsTheOther`) and Task 10 (`ClosingWindowDuringPlaybackStopsPlaybackFirst`, `SessionExpiryDuringPlaybackClosesPlayerFirst`).
5. **Racing input at the end:** "Play now" pressed as the countdown expires, or pressed twice.
   - Expected: the next episode loads once.
   - Pinned in Task 7 (`PlayNextNowAndCountdownTogetherLoadNextOnce`).

---

### Task 1: Re-check DPI and HDR on the spike (manual gate, needs the user)

No TDD. The spike under `spikes/VideoOverlaySpike` already has the resize fix; both checks are untested since that fix.

**Files:**
- Modify: `spikes/VideoOverlaySpike/MainWindow.cs` (remove the `log-file` option: it logs the token at debug level)
- Modify: `docs/superpowers/spikes/2026-11-17-video-overlay.md` (append a "Plan 3 re-check (date)" section)

**Interfaces:**
- Produces: the `target-colorspace-hint` value (`yes` or `auto`) that Task 4 uses, recorded in the re-check section.

- [ ] **Step 1: Delete the `log-file` line** in `StartMpv`, then build with `dotnet build spikes/VideoOverlaySpike`. Expected: 0 errors.
- [ ] **Step 2: Stop and ask the user to run the checklist,** with the spike started via `dotnet run --project spikes/VideoOverlaySpike -- <local file>`:
  - **DPI:** with the two monitors at different scaling, on each monitor: drag across the boundary, maximize, restore, F11 in and out. The overlay's sync line must match the window, and the controls must be crisp at each scale.
  - **HDR:** with Windows HDR on, play a real HDR10 file. Compare it with the same file in another HDR-capable player (or the TV).
    - If it looks dim or washed out, rerun with `target-colorspace-hint=yes` added to `StartMpv`.
    - Record which value looks right; `auto` if both look the same.
- [ ] **Step 3: Record the results** in the verdict doc as PASS/FAIL per item, plus the chosen hint value.
  - If DPI fails, stop: it's the "report rather than force" case from the design's risk handling. Tell the user before going on.
- [ ] **Step 4: Commit** `spike: re-check DPI and HDR after the resize fix; drop the debug log`

---

### Task 2: `Matinee.Mpv`: locating libmpv, and the native binding

**Files:**
- Create: `src/Matinee.Mpv/Matinee.Mpv.csproj` (`AllowUnsafeBlocks`, `InternalsVisibleTo Matinee.Mpv.Tests`)
- Create: `src/Matinee.Mpv/Native/MpvNative.cs`, `Native/MpvHandle.cs`, `Native/MpvEvent.cs`, `MpvException.cs`, `MpvLog.cs`
- Create: `tests/Matinee.Mpv.Tests/Matinee.Mpv.Tests.csproj` (xunit 2, like Core.Tests), `tests/Matinee.Mpv.Tests/MpvHandleTests.cs`, `MpvLogTests.cs`
- Modify: `Matinee.slnx` (both projects)

**Interfaces (Produces, namespace `Matinee.Mpv`):**
```csharp
sealed class MpvException(string message, int error) : Exception(message) { int Error { get; } }
enum MpvFormat { None = 0, String = 1, Flag = 3, Int64 = 4, Double = 5, Node = 6 }
enum MpvEventId { None = 0, Shutdown = 1, LogMessage = 2, CommandReply = 5, StartFile = 6, EndFile = 7,
                  FileLoaded = 8, PlaybackRestart = 21, PropertyChange = 22 }
enum MpvEndFileReason { Eof = 0, Stop = 2, Quit = 3, Error = 4, Redirect = 5 }
// A managed copy of mpv_event; Value is double, bool, long or string per the observed format.
readonly record struct MpvEvent(MpvEventId Id, int Error, ulong ReplyUserdata, string? PropertyName, object? Value,
                                MpvEndFileReason? EndReason, string? LogLevel, string? LogText);
sealed class MpvHandle : IDisposable {
  static MpvHandle Create();                              // DllNotFoundException passes through untouched
  void SetOption(string name, string value);             // throws MpvException with mpv_error_string text
  void Initialize();
  void Command(params string[] args);
  void SetProperty(string name, string value);
  void SetStringList(string name, IReadOnlyList<string> values);   // MPV_FORMAT_NODE array of strings
  string? GetString(string name); double? GetDouble(string name); long? GetInt64(string name); bool? GetFlag(string name);
  IReadOnlyList<string>? GetStringList(string name);    // MPV_FORMAT_NODE read; null when not a list
  void Observe(ulong id, string name, MpvFormat format);
  void RequestLogMessages(string minLevel);
  MpvEvent WaitEvent(double timeoutSeconds);             // one thread only
  void Wakeup();
  void Dispose();                                         // mpv_terminate_destroy; idempotent; blocks until mpv has quit
}
static class MpvLog { static string Redact(string line); }   // Token="…" / Token=… / api_key=… / ApiKey=… → ***
```

**Locating libmpv** (in `Matinee.Mpv.csproj`, so every project referencing it gets the DLL copied):
- `MpvDir` = `$(MATINEE_MPV_DIR)` when set. Otherwise `$([MSBuild]::GetDirectoryNameOfFileAbove($(MSBuildProjectDirectory), 'lib\mpv\libmpv-2.dll'))\lib\mpv`.
- A target before `Build` checks the file:
  - missing → `<Error>` with: "libmpv-2.dll not found. Put the pinned build (shinchiro mpv-winbuild-cmake 20261111, mpv-dev-x86_64) in lib\mpv\ or set MATINEE_MPV_DIR. See README.";
  - otherwise it runs `<GetFileHash>` and compares the hash, case-insensitively, with `MpvDllSha256` = the pin above. A mismatch → `<Error>` naming both hashes.
- `<None Include="$(MpvDir)\libmpv-2.dll" Link="libmpv-2.dll" CopyToOutputDirectory="PreserveNewest" Visible="false" />`. This flows to the App and both test projects through project references.

- [ ] **Step 1: Write failing tests:**
  - `MpvLogTests.RedactRemovesTokens` (theory):
    - `Authorization: MediaBrowser Client="Matinee", Token="abc123"` → contains `Token="***"` and no `abc123`;
    - `…?api_key=abc123&x=1` → `api_key=***&x=1`;
    - `ApiKey=abc123` → `ApiKey=***`;
    - a line without tokens is unchanged.
  - `MpvHandleTests.InitializesHeadless`: `vo=null`, `ao=null`, `idle=yes`, then `Initialize`. `GetString("mpv-version")` starts with `"mpv "`.
  - `MpvHandleTests.ChangeListAppendKeepsHeaderAsOneEntry`: after `Command("change-list", "http-header-fields", "append", "Authorization: MediaBrowser Client=\"Matinee\", Token=\"t\"")`, `GetStringList("http-header-fields")` has exactly that one entry.
  - `MpvHandleTests.SetStringListSetsEachEntry`: `SetStringList("sub-files", ["http://a/1.srt", "http://a/b;c.srt"])` → `GetStringList("sub-files")` equals both entries, the `;` intact.
  - `MpvHandleTests.BadOptionThrowsMpvException`: `SetOption("no-such-option", "1")` throws `MpvException`.
  - `MpvHandleTests.DisposeTwiceIsSafe`.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.Mpv.Tests`. Expected: FAIL (does not compile).
- [ ] **Step 3: Implement** the project, the MSBuild lookup and the binding.
  - Event and node structs follow `mpv/client.h` from `D:\src\matinee\lib\mpv\include\mpv\client.h`.
  - Strings are marshalled as UTF-8. Every `mpv_free` and `mpv_free_node_contents` is paired with its allocation.
- [ ] **Step 4: Run** `dotnet test tests/Matinee.Mpv.Tests`. Expected: PASS. Also check that `src/Matinee.App/bin/Debug/net10.0/libmpv-2.dll` exists after `dotnet build Matinee.slnx`.
- [ ] **Step 5: Check the error path:** `dotnet build src/Matinee.Mpv -p:MpvDir=C:\nowhere`. Expected: the "libmpv-2.dll not found" error.
- [ ] **Step 6: Commit** `feat(mpv): libmpv binding with a pinned, located DLL`

---

### Task 3: Core player contract and playback settings

**Files:**
- Create: `src/Matinee.Core/Playback/IPlayer.cs`
- Modify: `src/Matinee.Core/Settings/AppSettings.cs`
- Create: `tests/Matinee.Core.Tests/Fakes/FakePlayer.cs`
- Modify: `tests/Matinee.Core.Tests/Matinee.Core.Tests.csproj` (add `Microsoft.Extensions.TimeProvider.Testing` 10.11.0, for Tasks 5–7)
- Modify: `tests/Matinee.App.Tests/Matinee.App.Tests.csproj` (link `FakePlayer.cs` like `FakeMediaServer.cs`)
- Test: `tests/Matinee.Core.Tests/SettingsStoreTests.cs`

**Interfaces (Produces, namespace `Matinee.Core.Playback` unless noted):**
```csharp
/// What to play. Headers carry the token; StreamUri never does.
sealed record PlayerMedia(Uri StreamUri, IReadOnlyDictionary<string, string> Headers,
    IReadOnlyList<AudioTrack> Audio, IReadOnlyList<SubtitleTrack> Subtitles, TrackSelection Tracks, TimeSpan Start)
{ static PlayerMedia From(PlayRequest request); }
/// A snapshot; Duration null until known. IsBuffering = mpv paused-for-cache. BufferedAhead = demuxer-cache-duration,
/// BufferedUntil = demuxer-cache-time, DownloadSpeed = cache-speed (bytes/s).
sealed record PlayerState(TimeSpan Position, TimeSpan? Duration, bool IsPaused, bool IsBuffering,
    TimeSpan? BufferedAhead, TimeSpan? BufferedUntil, double? DownloadSpeed, int Volume, bool IsMuted)
{ static PlayerState Initial { get; } }   // zero, null, paused, not buffering, nulls, 100, false
sealed class PlayerException(string message) : Exception(message);
interface IPlayer : IAsyncDisposable {
  PlayerState State { get; }
  event Action<PlayerState>? StateChanged;      // raised through the player's post delegate
  event Action? Ended;                           // end of file reached (keep-open)
  event Action<string>? Failed;                  // the stream failed after loading; the message never holds the token
  Task LoadAsync(PlayerMedia media, CancellationToken ct);   // completes once the file is loaded, tracks applied and unpaused; PlayerException on failure
  void SetPaused(bool paused);
  void Seek(TimeSpan position);                  // absolute, exact
  void SeekBy(TimeSpan delta);                   // relative, exact
  void SetVolume(int percent);                   // clamped 0–100
  void SetMuted(bool muted);
  void SelectAudio(int? serverIndex);
  void SelectSubtitle(int? serverIndex);         // null = off
}
// Matinee.Core.Settings.AppSettings gains (init properties with these defaults):
int SeekStepSeconds = 10; bool AutoplayNext = true; bool HardwareDecoding = true;
double SubtitleScale = 1.0; int CacheMiB = 300; int Volume = 100;
```
**`FakePlayer : IPlayer`** is a test helper:
- it records `Loads`, `Seeks` and the selected audio and subtitle;
- `State` is settable, and `Emit(PlayerState)` raises `StateChanged`; `RaiseEnded()` and `RaiseFailed(string)` raise the other events;
- `LoadBehaviour` is a settable `Func<PlayerMedia, Task>` that defaults to completing at once;
- `DisposeCount`.

- [ ] **Step 1: Write failing tests:**
  - `SettingsStoreTests.OldSettingsFileGetsPlaybackDefaults`: a file containing only `DefaultTracks` loads `SeekStepSeconds == 10`, `AutoplayNext == true`, `CacheMiB == 300`, `Volume == 100`.
  - `SettingsStoreTests.PlaybackSettingsRoundTrip`.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.Core.Tests --filter SettingsStoreTests`. Expected: FAIL.
- [ ] **Step 3: Implement** the contract, the settings members and `FakePlayer`.
- [ ] **Step 4: Run** `dotnet test Matinee.slnx`. Expected: PASS.
- [ ] **Step 5: Commit** `feat(core): player contract and playback settings`

---

### Task 4: `MpvPlayer`, the video surface and track mapping

**Files:**
- Create: `src/Matinee.Mpv/IVideoSurface.cs`, `ChildWindowSurface.cs`, `NullVideoSurface.cs`, `PlayerOptions.cs`, `TrackMap.cs`, `MpvPlayer.cs`
- Create: `tests/Matinee.Mpv.Tests/TrackMapTests.cs`, `MpvPlayerTests.cs`, `Support/LocalMediaServer.cs`, `Support/TestMedia.cs`
- Modify: `src/Matinee.Mpv/Matinee.Mpv.csproj` (reference Core)

**Interfaces:**
- Consumes: `MpvHandle`, `MpvLog` (Task 2); `IPlayer`, `PlayerMedia`, `PlayerState`, `PlayerException` (Task 3).
- Produces (namespace `Matinee.Mpv`):
```csharp
interface IVideoSurface { void Configure(MpvHandle mpv); }   // before Initialize
sealed class ChildWindowSurface(nint hwnd, string colorspaceHint) : IVideoSurface;   // wid, vo=gpu-next, gpu-api=d3d11, target-colorspace-hint
sealed class NullVideoSurface : IVideoSurface;                                       // vo=null (tests)
sealed record PlayerOptions(bool HardwareDecoding, double SubtitleScale, int CacheMiB, bool NullAudio = false,
                            Action<string>? Log = null);   // Log gets redacted warn+ lines
sealed record MpvTrack(long Id, string Type, bool External, string? ExternalFilename, long? FfIndex);  // Type: audio|sub|video
static class TrackMap {
  /// mpv track id for a server index: embedded tracks by order within their type (server tracks with
  /// IsExternal=false ordered by Index ↔ mpv tracks of that type with External=false ordered by Id); external
  /// subtitles by ExternalUri == ExternalFilename. Null when there's no match.
  static long? ToMpvAudio(int serverIndex, IReadOnlyList<AudioTrack> audio, IReadOnlyList<MpvTrack> tracks);
  static long? ToMpvSubtitle(int serverIndex, IReadOnlyList<SubtitleTrack> subs, IReadOnlyList<MpvTrack> tracks);
}
sealed class MpvPlayer : IPlayer {
  static MpvPlayer Create(IVideoSurface surface, PlayerOptions options, Action<Action> post);
  internal MpvHandle Handle { get; }   // tests only
}
```
**`MpvPlayer` behaviour:**
- **Create:**
  - `MpvHandle.Create`, then `surface.Configure`, then the Global Constraints option table, with `hwdec`, `sub-scale` and `demuxer-max-bytes` from `options`, and `ao=null` when `NullAudio`;
  - then `Initialize`, then `RequestLogMessages("warn")`.
  - It starts one background event thread (`IsBackground = true`) that loops on `WaitEvent(-1)` until `Shutdown`.
  - It observes `time-pos`, `duration`, `demuxer-cache-duration`, `demuxer-cache-time` and `cache-speed` (Double); `pause`, `paused-for-cache`, `mute` and `eof-reached` (Flag); and `volume` (Double).
- **`LoadAsync`:**
  - Replace the header entries: `change-list http-header-fields clr ""`, then one `change-list http-header-fields append "{name}: {value}"` per header.
  - `SetStringList("sub-files", external subtitle URIs)` (an empty list when there are none).
  - `SetProperty("start", seconds in invariant culture)`, `SetProperty("pause", "yes")`, then `loadfile <uri> replace`.
  - On `FileLoaded`: read `track-list/count` and `track-list/N/{id,type,external,external-filename,ff-index}`; set `aid` and `sid` through `TrackMap` (`no` for a null or unknown subtitle, `auto` for unknown audio); then `pause=no`; then complete.
  - `EndFile` with reason `Error` before `FileLoaded` → fault with `PlayerException("Couldn't open the stream: {mpv_error_string}")`.
  - Cancellation → `stop`, then `OperationCanceledException`.
- **After the load:**
  - `EndFile`(`Error`) → `Failed`;
  - `eof-reached` true → `Ended`, once per load.
- **State posting:**
  - Changes go into the snapshot. A pending flag keeps at most one `post` in flight.
  - Changes that only move the position are posted at most every 250 ms.
  - `SelectAudio` and `SelectSubtitle` remember the last track list.
- **`DisposeAsync`:** stop the loop with `Wakeup`, then `MpvHandle.Dispose()` on `Task.Run`, then join the event thread. Idempotent.

**`LocalMediaServer`** (a test helper):
- a `TcpListener` on `127.0.0.1:0` that serves registered byte arrays by path;
- supports `Range: bytes=a-` (206), and 404 for anything else;
- records each request's path and headers.

**`TestMedia.Wav(seconds)`** builds a 16-bit mono 8 kHz silent WAV; `TestMedia.Srt()` builds a two-cue SRT.

- [ ] **Step 1: Write failing `TrackMapTests`:**
  - `EmbeddedTracksMapByOrderWithinType`: server audio indexes 1 and 2, mpv audio ids 1 and 2 → 2 maps to 2.
  - `ExternalSubtitlesListedFirstStillMapToTheirFiles` (Review Focus 3): server external sub Index 0 (`ExternalUri` `http://x/s.srt`), embedded audio 1 and 2, embedded sub 3; mpv sub ids 1 (embedded) and 2 (external, `http://x/s.srt`) → 0 maps to 2 and 3 maps to 1.
  - `UnknownServerIndexMapsToNull`.
  - `UntaggedTracksStillMapByOrder`: languages are `und`; the mapping is unaffected.
- [ ] **Step 2: Write failing `MpvPlayerTests`.** Each test uses `NullVideoSurface`, `NullAudio = true`, inline `post`, and a 10 s test timeout.
  - `LoadStartsAtRequestedPositionAndKnowsDuration`: a 6 s WAV with start 2 s → after `LoadAsync`, `State.Position >= 2 s` and `Duration ≈ 6 s` (±0.2 s).
  - `StreamRequestCarriesHeaderIntactAndNoTokenInUrl` (Review Focus 2): the server saw `Authorization` equal to `MediaBrowser Client="Matinee", Device="d", DeviceId="i", Version="0.3.0", Token="tok"` exactly, and no request path contains `tok`, `api_key` or `ApiKey`.
  - `ExternalSubtitleLoadsWithHeaderAndCanBeSelected`: the `.srt` request carried the header; after `SelectSubtitle(externalIndex)`, `Handle.GetInt64("sid")` equals that track's id. `SelectSubtitle(null)` → `GetString("sid") == "no"`.
  - `PauseAndSeekUpdateState`: `SetPaused(true)` → a `StateChanged` with `IsPaused`; `Seek(4 s)` → `Position` within 0.2 s of 4 s.
  - `EndOfFileRaisesEndedOnce`.
  - `UnreachableStreamFailsWithoutToken`: a closed port → `PlayerException`, whose message doesn't contain the token.
  - `IgnoresUserConfigAndWritesNoLog`: `GetString("options/config") == "no"` and `GetString("options/log-file")` is empty.
  - `DisposeIsIdempotentAndQuick`: two `DisposeAsync` calls complete in under 2 s total.
- [ ] **Step 3: Run** `dotnet test tests/Matinee.Mpv.Tests`. Expected: FAIL.
- [ ] **Step 4: Implement** the surfaces, `TrackMap` and `MpvPlayer` per the bullets. `ChildWindowSurface` gets the hint value Task 1 recorded.
- [ ] **Step 5: Run** `dotnet test tests/Matinee.Mpv.Tests`. Expected: PASS.
- [ ] **Step 6: Commit** `feat(mpv): mpv player with header auth, external subs and track mapping`

---

### Task 5: `PlaybackReporter`

**Files:**
- Create: `src/Matinee.Core/Playback/PlaybackReporter.cs`
- Test: `tests/Matinee.Core.Tests/PlaybackReporterTests.cs`

**Interfaces:**
- Consumes: `IMediaServer.ReportPlayback{Start,Progress,Stopped}Async`, `PlaybackReport` (plan 1).
- Produces:
```csharp
sealed class PlaybackReporter(IMediaServer server, TimeProvider time, Action<Exception>? onError = null) {
  static readonly TimeSpan Interval = TimeSpan.FromSeconds(10), StopTimeout = TimeSpan.FromSeconds(3);
  void Start(Func<PlaybackReport> snapshot);   // queues Playing now; then Progress every Interval
  void ReportNow();                            // queues Progress now and restarts the interval (pause, unpause, track change)
  Task StopAsync(PlaybackReport? final = null);   // stops the timer, queues Stopped (final ?? snapshot()), waits ≤ StopTimeout; second call is a no-op
}
```
**Rules:**
- Reports go out one at a time, in queue order, through a single chained task.
- A failed report is passed to `onError`, never thrown, and doesn't stop the reports after it.
- After `StopAsync`, `ReportNow` and the timer do nothing.

- [ ] **Step 1: Write failing tests** (`FakeMediaServer`, `FakeTimeProvider`):
  - `StartReportsPlayingImmediately`
  - `ProgressEveryTenSeconds`: advance 30 s → 3 progress reports.
  - `ReportNowSendsProgressAndRestartsInterval`: at 7 s `ReportNow`; advance 3 s → no new report; 7 s more → one.
  - `ReportsStayInOrderWhenServerIsSlow`: `BeforeCall` delays `Playing` by 2 s; a `ReportNow` sent meanwhile arrives after it.
  - `FailedReportDoesNotStopLaterOnes`
  - `StopSendsStoppedOnceWithFinalPosition`
  - `NoReportsAfterStop`
  - `StopGivesUpAfterThreeSeconds` (Review Focus 4): the server never answers; `StopAsync` completes once 3 s are advanced.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.Core.Tests --filter PlaybackReporterTests`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(core): ordered playback reporting with a 10 s progress timer`

---

### Task 6: `PlaybackSession`: load, report, segments, skip and mid-playback tracks

**Files:**
- Create: `src/Matinee.Core/Playback/PlaybackSession.cs`
- Test: `tests/Matinee.Core.Tests/PlaybackSessionTests.cs`

**Interfaces:**
- Consumes: `IPlayer`, `PlayerMedia`, `FakePlayer` (Task 3); `PlaybackReporter` (Task 5); `PlaybackPlanner`, `PlayRequest` (plan 2); `SegmentDetector`, `ChapterKeywords`, `TrackPreferences.FromPick`, `TrackMemoryStore` (plans 1 and 2); `AppSettings` (Task 3).
- Produces (Task 7 adds the episode members):
```csharp
sealed class PlaybackSession(IPlayer player, IMediaServer server, PlaybackPlanner planner, TrackMemoryStore memory,
                             Func<AppSettings> settings, TimeProvider time) {
  PlayRequest Current { get; }
  TrackSelection Tracks { get; }                       // the current picks, server indexes
  IReadOnlyList<SkipSegment> Segments { get; }         // empty until the duration is known
  SkipSegment? ActiveSegment { get; }                  // Start <= position < End
  event Action? Changed;                               // Current, Tracks, Segments, ActiveSegment or UpNext changed
  Task StartAsync(PlayRequest request, CancellationToken ct);
  void Skip();                                         // Seek(ActiveSegment.End); no-op without one
  void SelectAudio(AudioTrack track);
  void SelectSubtitle(SubtitleTrack? track);           // null = off
  Task StopAsync();                                    // report Stopped (once), save memory; doesn't dispose the player
}
```
**Rules:**
- **`StartAsync`:**
  - It starts `GetSegmentsAsync` (a failure counts as no segments) alongside `player.LoadAsync(PlayerMedia.From(request))`.
  - Once loaded, it starts the reporter with a snapshot built from `player.State` and `Tracks`.
- **Segments** are resolved once, at the first `PlayerState` whose `Duration > 0`, with `SegmentDetector.Resolve(server, Current.Source.Chapters, state.Duration ?? Current.Source.Duration, ChapterKeywords.Default)`. If the load finishes with no duration, `Source.Duration` is used.
- **Pause:** a change of `IsPaused` in `StateChanged` → `reporter.ReportNow()`.
- **Track switches:**
  - They call `player.SelectAudio` or `player.SelectSubtitle`, update `Tracks` and call `ReportNow`.
  - For an episode with a `SeriesId`, they also call `memory.Set(seriesId, FromPick(currentAudioTrack, currentSubtitleTrack, memory.Get(seriesId)))` and then `SaveAsync`, where an `IOException` is ignored. Both "current" tracks are looked up in `Current.Source` by `Tracks`.
  - For a movie, memory isn't touched.

- [ ] **Step 1: Write failing tests** (`FakePlayer`, `FakeMediaServer`, a temp-dir `TrackMemoryStore`, `FakeTimeProvider`):
  - `StartLoadsStreamHeadersTracksAndStartPosition`
  - `StartReportsPlayingAfterLoad`: no `Playing` report before `LoadBehaviour` completes.
  - `ServerSegmentsAreUsed`
  - `ZeroRuntimeStillGetsSegmentsFromPlayerDuration` (plan 1 minor #1): `Source.Duration` is 0, the chapters are "Intro" at 0 and "Episode" at 90 s, and the player emits `Duration` 1400 s → one Intro segment 0–90 s.
  - `SegmentFetchFailureFallsBackToChapters`
  - `ActiveSegmentFollowsPosition`: 30 s → Intro; 95 s → null; `Changed` is raised only on transitions.
  - `SkipSeeksToSegmentEnd`
  - `SubtitleSwitchUpdatesSeriesMemoryWithTitle`: two full `eng` subtitles, "Stylized" and "Basic"; pick Basic → memory `(…, Full, "eng", "Basic")`.
  - `SubtitleOffKeepsLanguageInMemory`: mode `Off`, with the subtitle language and title kept.
  - `AudioSwitchKeepsSubtitlePreference`
  - `MovieTrackSwitchDoesNotTouchMemory`
  - `TrackSwitchReportsProgressWithNewIndexes`: subtitle off → `SubtitleIndex` null, which the Jellyfin layer sends as -1.
  - `PauseChangeReportsImmediately`
  - `StopReportsStoppedOnceAtCurrentPosition`
- [ ] **Step 2: Run** `dotnet test tests/Matinee.Core.Tests --filter PlaybackSessionTests`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(core): playback session with segments, skip and mid-playback track memory`

---

### Task 7: `PlaybackSession`: episodes, up next and failures

**Files:**
- Modify: `src/Matinee.Core/Playback/PlaybackSession.cs`
- Test: `tests/Matinee.Core.Tests/PlaybackSessionEpisodeTests.cs`

**Interfaces:**
- Consumes: Task 6; `NextEpisodeResolver.Next` (plan 1); `GetEpisodesAsync`.
- Produces (added to `PlaybackSession`):
```csharp
static readonly TimeSpan Countdown = TimeSpan.FromSeconds(10);
sealed record UpNext(MediaItem Episode, TimeSpan? CountdownLeft);   // CountdownLeft null = autoplay off
IReadOnlyList<MediaItem> Episodes { get; }      // the series' episodes (one fetch per session); empty for movies or on failure
UpNext? UpNext { get; }                         // set at end of file when there's a next episode
event Action? Finished;                         // end of file with nothing next: the player should close
event Action<string>? Failed;                   // "Couldn't keep playing {Item.Name}." or the load error
Task PlayEpisodeAsync(MediaItem episode, CancellationToken ct);   // stop current, PlanAsync(episode, Resume), load
Task PlayNextNowAsync();                        // UpNext.Episode now; no-op without UpNext or while switching
void CancelUpNext();                            // stops the countdown; UpNext stays with CountdownLeft null
```
**Rules:**
- **Episodes:** for an episode with a `SeriesId`, `StartAsync` also starts `GetEpisodesAsync` once per session. A failure gives an empty list: no menu, no autoplay, and playback carries on.
- **End of file** (`player.Ended`):
  - First `reporter.StopAsync(final with Position = Duration)`, so Jellyfin marks the item played.
  - Then the next episode is `NextEpisodeResolver.Next(Episodes, Item.Id)`. If there's none → `Finished`.
  - If there is one → `UpNext(next, AutoplayNext ? Countdown : null)`. The countdown ticks once per second through `time`; at zero it calls `PlayNextNowAsync`.
- **Switching** (`PlayEpisodeAsync` or `PlayNextNowAsync`) is guarded by one flag, so concurrent calls load once:
  - stop the reporter, clear `UpNext` and `Segments`;
  - plan the episode with `PlanAsync(…, Resume)`. Memory changed mid-play applies here, since the planner reads it.
  - load it and start a new reporter.
- **Failures:**
  - `player.Failed`, or a `PlayerException` from a load → `reporter.StopAsync()`, then `Failed`.
  - Server errors while planning the next episode → `Failed("Couldn't start the next episode.")`.

- [ ] **Step 1: Write failing tests:**
  - `EpisodesFetchedOncePerSession`, `MovieHasNoEpisodes`
  - `EndReportsStoppedAtDuration`
  - `EndOfEpisodeOffersNextWithTenSecondCountdown`: advance 3 s → `CountdownLeft` is 7 s.
  - `CountdownExpiryPlaysNextWithUpdatedMemory`: a subtitle switch mid-episode → E2's `PlayerMedia.Tracks` uses it.
  - `AutoplayOffOffersNextWithoutCountdown`
  - `LastEpisodeEndRaisesFinished`, `MovieEndRaisesFinished`
  - `CancelUpNextStopsCountdown`
  - `PlayNextNowAndCountdownTogetherLoadNextOnce` (Review Focus 5)
  - `EpisodeJumpReportsStopOnceThenStartsTheOther` (Review Focus 4): the report order is Playing(E1), Stopped(E1), Playing(E3).
  - `PlayerFailureReportsStopAndRaisesFailed` (Review Focus 1)
  - `EpisodeListFailureMeansNoAutoplayButPlaybackContinues`
- [ ] **Step 2: Run** `dotnet test tests/Matinee.Core.Tests --filter PlaybackSessionEpisodeTests`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test Matinee.slnx`. Expected: PASS.
- [ ] **Step 5: Commit** `feat(core): episode switching, autoplay countdown and playback failures`

---

### Task 8: Video host and overlay window link (Win32)

**Files:**
- Create: `src/Matinee.App/Platform/Windows/Win32.cs`, `VideoHost.cs`, `OverlayLink.cs`, `OverlayPlacement.cs`
- Modify: `src/Matinee.App/Matinee.App.csproj` (`AllowUnsafeBlocks`, reference `Matinee.Mpv`)
- Test: `tests/Matinee.App.Tests/OverlayPlacementTests.cs`

**Interfaces:**
- Produces (namespace `Matinee.App.Platform.Windows`, all `[SupportedOSPlatform("windows")]` except `OverlayPlacement`):
```csharp
sealed class VideoHost : NativeControlHost {        // a plain STATIC child: WS_CHILD|WS_VISIBLE|WS_CLIPSIBLINGS|WS_CLIPCHILDREN
  nint ChildHwnd { get; }
  event Action<nint>? ChildCreated; event Action? ChildDestroying;
}
static class OverlayPlacement {
  /// The overlay rect in physical screen pixels: the main client rect minus a top inset (the title bar),
  /// never negative.
  static PixelRect Compute(PixelPoint clientOrigin, PixelSize clientSize, double topInsetDip, double scaling);
}
sealed class OverlayLink : IDisposable {
  OverlayLink(Window main, Window overlay);   // shows the overlay owned by main, keeps it placed, one activation unit
  double TopInsetDip { get; set; }            // 40 windowed, 0 fullscreen; setting it resyncs
  bool IsAppActive { get; }                   // main OR overlay active; use this, never MainWindow.IsActive
  void Sync();
}
```
**`OverlayLink` carries the spike workarounds, exactly:**
1. **Placement:**
   - `AddWndProcHookCallback` on main. On `WM_WINDOWPOSCHANGED`, `GetClientRect` + `ClientToScreen` of the main HWND → `OverlayPlacement.Compute` → `SetWindowPos(overlay, 0, …, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER)`.
   - Also resync on main's `PositionChanged`, `Resized`, `ScalingChanged` and the `WindowState` change, plus one `Dispatcher.Post(Sync, Background)` after a `WindowState` change.
   - Never read the video child's rect.
2. **Activation:**
   - The overlay has `ShowActivated = false`, `ShowInTaskbar = false`, `WindowDecorations = None`, `TransparencyLevelHint = Transparent`, and a `#01000000` background so it gets hit-tested. It's shown with `Show(main)`.
   - `WS_EX_NOACTIVATE` is added in the overlay's `Opened`.
   - Overlay `WM_MOUSEACTIVATE` sets a flag. While it's set, main answers `WM_NCACTIVATE(wParam = 0)` with 1, handled, and clears it.
   - Overlay `WM_ACTIVATE(WA_INACTIVE)` toward a window other than main → `SendMessage(main, WM_NCACTIVATE, 0, 0)`.
3. **Teardown:** `Dispose` removes the hooks and closes the overlay.

- [ ] **Step 1: Write failing `OverlayPlacementTests`:**
  - `CoversClientBelowTitleBar`: origin (100, 200), size 1920×1200, inset 40, scaling 1.5 → (100, 260, 1920×1140).
  - `FullscreenCoversWholeClient`: inset 0.
  - `TinyClientNeverGivesNegativeSize`: height 30 px, inset 40 → height 0.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.App.Tests --filter OverlayPlacementTests`. Expected: FAIL.
- [ ] **Step 3: Implement** `OverlayPlacement`, then `Win32` (`LibraryImport`), `VideoHost` and `OverlayLink`, porting the spike's `MainWindow.cs` hooks.
- [ ] **Step 4: Run.** Expected: PASS. The manual checks happen in Task 10, once the player is wired up.
- [ ] **Step 5: Commit** `feat(app): video host and overlay window link with the spike's workarounds`

---

### Task 9: `PlayerViewModel` and the key map

**Files:**
- Create: `src/Matinee.App/Features/Player/PlayerViewModel.cs`, `PlayerKeys.cs`, `SeekMark.cs`
- Modify: `src/Matinee.App/Formatting/Labels.cs`
- Test: `tests/Matinee.App.Tests/PlayerViewModelTests.cs`, `PlayerKeysTests.cs`; extend `LabelsTests.cs`

**Interfaces:**
- Consumes: `PlaybackSession` (Tasks 6 and 7), `IPlayer`, `PlayerState` (Task 3), `TrackOption` (plan 2, `Features/Details`), `Labels`, `SettingsStore`.
- Produces:
```csharp
enum PlayerCommand { TogglePause, SeekBack, SeekForward, VolumeUp, VolumeDown, ToggleMute, ToggleFullscreen, Escape }
static class PlayerKeys { static PlayerCommand? Map(Key key, KeyModifiers modifiers); }
enum SeekMarkKind { Chapter, Intro, Outro }
sealed record SeekMark(SeekMarkKind Kind, double Start, double End);   // fractions 0–1; End == Start for chapters
sealed partial class PlayerViewModel : ObservableObject {
  PlayerViewModel(PlayRequest request, Func<IPlayer, PlaybackSession> createSession, SettingsStore settings, TimeProvider time);
  Task StartAsync(IPlayer player);             // the view calls this once the video surface exists
  // Bound state:
  string Title; string? Subtitle;              // movie: name / null; episode: "Show · S1 E2", then the name
  string PositionLabel; string DurationLabel; double Progress; double BufferedUntil; IReadOnlyList<SeekMark> Marks;
  bool IsPaused; bool IsLoading; string? BufferingLabel; int Volume; bool IsMuted;
  string? SkipLabel;                           // "Skip intro" / "Skip credits" / null
  string SeekStepLabel;                        // "10"
  ObservableCollection<TrackOption> AudioOptions, SubtitleOptions; TrackOption? SelectedAudio, SelectedSubtitle;
  IReadOnlyList<SeasonGroup> EpisodeMenu;      // SeasonGroup(string Title, IReadOnlyList<EpisodeEntry>); EpisodeEntry(MediaItem, string Label, bool IsCurrent)
  string? UpNextTitle; string? UpNextLabel;    // "S1 E3 · Title"; "Up next in 7" or "Up next"
  bool ControlsVisible; bool IsFullscreen; bool IsMenuOpen; bool IsPointerOverControls;
  // Commands: TogglePause, SeekBack, SeekForward, SeekTo(double fraction), ToggleMute, SetVolume(int),
  //           ToggleFullscreen, Skip, PlayEpisode(MediaItem), PlayNextNow, CancelUpNext, Close
  bool HandleKey(Key key, KeyModifiers modifiers);   // true when handled
  void OnPointerMoved();                      // shows the controls (hover)
  void OnPointerExited();                     // the pointer left the video area
  Task CloseAsync();                           // session.StopAsync, save Volume to settings, dispose the player; once
  event Action? Closed;                        // after CloseAsync, also on session Finished
  event Action<string>? Failed;                // after CloseAsync, on session Failed
}
// Labels gains:
static string? Buffering(bool stalled, TimeSpan? ahead, double? bytesPerSecond);
// "Buffering · 12 s buffered · 3.4 MB/s"; null when not stalled; a missing part is dropped.
// Below 1 MB/s it shows kB/s ("850 kB/s"). Decimal units (1 MB = 1,000,000 bytes).
```
**Key map (`PlayerKeys.Map`, no modifiers unless noted):**

| Key | Command |
|---|---|
| Space, K, MediaPlayPause | TogglePause |
| Left / Right | SeekBack / SeekForward (by `SeekStepSeconds`) |
| Up / Down | VolumeUp / VolumeDown (±5, clamped 0–100) |
| M | ToggleMute |
| F, F11 | ToggleFullscreen |
| Esc | Escape |

**Behaviour:**
- **Escape** goes to the first of these that applies:
  1. an open menu → close it (`IsMenuOpen = false`);
  2. fullscreen → leave fullscreen;
  3. otherwise → `CloseAsync`.
- **Track pickers** use `TrackOption` exactly as the details page does ("Off" first). A selection calls `session.SelectAudio` or `session.SelectSubtitle`.
- **Labels:** `PositionLabel` and `DurationLabel` use `Labels.Position`; the duration falls back to `Source.Duration`, and then to "--:--".
- **Marks:** chapters (excluding a chapter at 0) as `Chapter` marks, and segments as `Intro` or `Outro` ranges, all divided by the duration. Empty while the duration is unknown.
- **Hover and auto-hide:** `OnPointerMoved` shows the controls and restarts a 3 s `time` timer. On expiry they hide unless paused, `IsMenuOpen` or `IsPointerOverControls`. `OnPointerExited` hides them at once under the same exceptions. Pausing shows them.
- **Clicks:** nothing in the view model reacts to a single click on the video; there's no click command to bind.
- **Loading:** `IsLoading` is true from construction until the first load completes, and again while switching episodes.

- [ ] **Step 1: Write failing tests:**
  - `PlayerKeysTests.KeysMapToCommands` (a theory over the table above), and `UnmappedKeyIsNull` (`Key.A`, and `Ctrl+F`).
  - `LabelsTests.BufferingLabel`: (stalled, 12 s, 3_400_000) → "Buffering · 12 s buffered · 3.4 MB/s"; (stalled, null, 850_000) → "Buffering · 850 kB/s"; not stalled → null.
  - `PlayerViewModelTests` (`FakePlayer`, `FakeMediaServer`, `FakeTimeProvider`, temp dirs):
    - `TitleForEpisodeAndMovie`
    - `ClockAndProgressFollowPlayerState`
    - `MarksPlaceChaptersAndSegmentsAsFractions`
    - `BufferingLabelShowsOnlyWhileStalled` (Review Focus 1)
    - `ControlsHideAfterThreeSecondsWithoutPointerMovement`
    - `PointerMovingShowsControlsAndLeavingHidesThem`
    - `PointerLeavingWhilePausedOrMenuOpenKeepsControls`
    - `ControlsStayWhilePausedOrMenuOpenOrPointerOverControls`
    - `SkipLabelFollowsActiveSegment`
    - `SeekButtonsUseConfiguredStep`: `SeekStepSeconds = 30` → `SeekBy(±30 s)` and the label "30".
    - `VolumeKeysStepByFiveAndClamp`
    - `EscClosesMenuThenLeavesFullscreenThenCloses`
    - `PickingSubtitleGoesThroughSession`: memory updated for an episode.
    - `EpisodeMenuGroupsBySeasonAndMarksCurrent`
    - `UpNextLabelCountsDown`: "Up next in 10" → advance 3 s → "Up next in 7".
    - `CloseSavesVolumeAndDisposesPlayerOnce`
    - `SessionFinishedRaisesClosed`
- [ ] **Step 2: Run** `dotnet test tests/Matinee.App.Tests --filter "PlayerViewModelTests|PlayerKeysTests|LabelsTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(app): player view model and key map`

---

### Task 10: Player views, the root player layer, the real launcher and key routing

**Files:**
- Create: `src/Matinee.App/Features/Player/PlayerView.axaml(.cs)` (in the main window: the `VideoHost`), `PlayerOverlayWindow.axaml(.cs)` (the owned window), `PlayerOverlayView.axaml(.cs)` (the controls), `SeekBar.cs` (templated control) + its theme in `Theme/Controls.axaml`, `src/Matinee.App/Playback/PlayerLauncher.cs`
- Delete: `PendingPlaybackLauncher` (in `src/Matinee.App/Playback/IPlaybackLauncher.cs`), and update the tests that referenced its `Message`
- Modify: `src/Matinee.App/Navigation/RootViewModel.cs`, `MainWindow.axaml(.cs)`, `AppServices.cs`, `Navigation/ViewLocator.cs`, `Theme/Icons.axaml` (pause, seek-back, seek-forward, volume, mute, subtitles, episodes, fullscreen, exit-fullscreen), `Features/Shell/ShellViewModel.cs` (refresh the current page)
- Test: `tests/Matinee.App.Tests/PlayerIntegrationTests.cs` (headless), `KeyRoutingTests.cs` (headless); extend `ViewSmokeTests.cs`

**Interfaces:**
- Consumes: Tasks 8 and 9; `MpvPlayer`, `ChildWindowSurface`, `PlayerOptions` (Task 4).
- Produces:
```csharp
// RootViewModel gains:
PlayerViewModel? Player { get; }            // non-null while playing; the shell stays in Current, hidden
void ShowPlayer(PlayerViewModel player);
event Action? PlayerClosed;                 // the shell refreshes its current page (PageViewModel.RetryCommand)
string TitleText { get; }                   // "Matinee", or the player's Title while playing
bool IsFullscreenPlayback { get; }          // Player?.IsFullscreen
// CanGoBack is true while playing; TryGoBack closes the player. Show(...) (login or shell) closes the player first.
sealed class PlayerLauncher(RootViewModel root, Func<PlayRequest, PlayerViewModel> create) : IPlaybackLauncher;   // shows the player and returns
// AppServices: the PlayerViewModel factory builds the PlaybackSession over the current server, planner, TrackMemory and
// Settings, and the player factory: hwnd => MpvPlayer.Create(new ChildWindowSurface(hwnd, <Task 1 hint>),
// new PlayerOptions(s.HardwareDecoding, s.SubtitleScale, s.CacheMiB, Log: line => Debug.WriteLine(line)),
// a => Dispatcher.UIThread.Post(a)).
```
**Layout and behaviour:**
- **`MainWindow`:**
  - `RowDefinitions="Auto,*"`. The `TitleBar` has `Height="40"` and is hidden while `IsFullscreenPlayback`. Its caption text binds `TitleText`.
  - Row 1 holds the shell `ContentControl` (hidden while `Player` is non-null) and, above it, the `PlayerView` (shown while `Player` is non-null).
  - Notices stay in row 1. The player closes itself before any notice about it is shown.
- **`PlayerView`:**
  - `VideoHost.ChildCreated` → `vm.StartAsync(createPlayer(hwnd))`.
  - A `DllNotFoundException` or `MpvException` from the factory → close the player and show the notice "Can't play: libmpv-2.dll is missing or broken."
  - On attach it creates `PlayerOverlayWindow` plus an `OverlayLink`. `TopInsetDip` is 40, or 0 while fullscreen.
  - On close the order is: `vm.CloseAsync()` (mpv destroyed), then the overlay is disposed, then the `VideoHost` leaves the tree (its HWND is destroyed).
- **Fullscreen:**
  - Entering saves the window's `WindowState` and sets `FullScreen`; leaving, or closing the player, restores it.
  - Check by hand that Avalonia's drawn caption buttons don't draw or hit-test in fullscreen. If they do, set `ExtendClientAreaTitleBarHeightHint = 0` while fullscreen.
- **`PlayerOverlayView`** (bound to the same `PlayerViewModel`):
  - **Top bar:** title and subtitle on the left; the episode-menu button (episodes only) and the audio/subtitle button on the right. Both open `Flyout`s, which drive `IsMenuOpen`.
  - **Bottom bar:**
    - the `SeekBar`: track `ProgressTrack`, buffered in `TextMuted` at 40 %, played in `Accent`, chapter ticks of 2 DIP, segment ranges in `Accent` at 35 %, a hover time tooltip, seek on release;
    - below it: play/pause, seek back and seek forward (with the step number on the icon), the position and duration labels, mute, a 100-DIP volume slider, and fullscreen.
  - **Centre:** a spinner plus `BufferingLabel` while it's non-null; a spinner while `IsLoading`.
  - **Skip button:** bottom-right, above the bar, while `SkipLabel` is non-null, even when the controls are hidden.
  - **End screen:** when `UpNextTitle` is non-null: "Up next", the title, `UpNextLabel`, a "Play now" button in `Accent`, and "Cancel".
  - Every button is `Focusable="False"`, so Space never "clicks" a focused button and toggles pause a second time.
  - The pointer moving anywhere over the overlay calls `OnPointerMoved`; `PointerExited` on the overlay window calls `OnPointerExited`; pointer-over on the bars sets `IsPointerOverControls`. The cursor is `None` while the controls are hidden.
  - A single click on the empty video area does nothing (it only moves the pointer, which shows the controls). A double-click there toggles fullscreen.
- **Key routing:** `MainWindow` and `PlayerOverlayWindow` both send `KeyDown` to one handler.
  - While `Root.Player` is non-null → `Player.HandleKey`.
  - Otherwise, the plan 2 behaviour, with Esc moved to the **bubble** route so an open `ComboBox` dropdown or flyout consumes it first (plan 2 minor). Alt+Left and mouse XButton1 stay on the tunnel route.
- **Window close during playback:** `Closing` is cancelled; `await Player.CloseAsync()` (which bounds the stop report at 3 s); then `Close()` again.

- [ ] **Step 1: Write failing headless tests:**
  - `PlayerIntegrationTests`:
    - `LaunchShowsPlayerAndHidesShellKeepingItsPages`
    - `ClosingPlayerReturnsToSamePageAndRefreshesIt`
    - `TitleBarBackButtonClosesPlayer`
    - `SessionExpiryDuringPlaybackClosesPlayerFirst` (Review Focus 4): `ShowLogin` while playing → `FakePlayer.DisposeCount == 1` and a Stopped report.
    - `ClosingWindowDuringPlaybackStopsPlaybackFirst` (Review Focus 4)
    - `MissingLibMpvShowsNoticeInsteadOfCrashing`: the factory throws `DllNotFoundException`.
    - `SingleClickOnVideoDoesNotTogglePause`: a pointer press and release on the overlay's empty area → `FakePlayer` not paused; a double-click → `IsFullscreen`.

    The headless platform has no native control host, so `ChildCreated` never fires. These tests call `vm.StartAsync(fakePlayer)` themselves.
  - `KeyRoutingTests`:
    - `EscClosesComboBoxDropdownWithoutGoingBack`
    - `EscGoesBackWithNoDropdownOpen`
    - `KeysReachPlayerWhilePlaying`: Space → `FakePlayer` paused.
  - `ViewSmokeTests.PlayerOverlayViewBuilds`.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.App.Tests`. Expected: FAIL.
- [ ] **Step 3: Implement** the views, the root layer, `PlayerLauncher`, the `AppServices` wiring and the routing. Delete `PendingPlaybackLauncher`.
- [ ] **Step 4: Run** `dotnet test Matinee.slnx`. Expected: all PASS, 0 warnings.
- [ ] **Step 5: Manual check** with `dotnet run --project src/Matinee.App` against the real server. Record a result for each item:
  - the spike checklist again, on the real app:
    - drag and live resize;
    - maximize and restore;
    - fullscreen via F, double-click and Esc;
    - the two DPI monitors;
    - clicking the overlay keeps the title bar and frame active, and Alt+Tab to another app paints them inactive;
    - Alt+Tab shows one entry;
    - minimizing hides the overlay;
  - Snap layouts on the maximize button still work during playback;
  - the caption buttons are neither drawn nor clickable in fullscreen.
- [ ] **Step 6: Commit** `feat(app): player window layer, overlay controls, real launcher and key routing`

---

### Task 11: Acceptance pass, docs and notes

**Files:**
- Modify: `README.md` (status, a libmpv setup that names the DLL hash and `MATINEE_MPV_DIR`, the player keys), `src/Matinee.App/Matinee.App.csproj` (`Version` 0.3.0)
- Modify: `docs/superpowers/notes/2026-11-17-plan2-feedback.md` (mark the Esc/ComboBox minor and item 2's player part done)

- [ ] **Step 1: Run** `dotnet test Matinee.slnx` and `dotnet build Matinee.slnx -c Release`. Expected: all PASS, 0 warnings.
- [ ] **Step 2: Run the acceptance checks by hand on the real server** (Release build). Record each as pass/fail in the commit message body:
  1. **Movie:** play → pause/resume → seek ±step with the keys and the buttons → drag the seek bar inside and outside the buffered range (inside should feel instant) → volume and mute → close. The web UI shows the resume position.
  2. **Episode with an intro segment** (or an "Intro"/"OP" chapter): "Skip intro" appears for the segment and skips to its end.
  3. **Mid-playback switches:** change audio and subtitles (pick one of several English subtitles); playback doesn't restart. Open the next episode's details page: the same tracks are preselected.
  4. **End of an episode:** the countdown runs and the next episode starts with the remembered tracks. With autoplay off in `settings.json`, "Play next" shows without a countdown. The last episode closes the player.
  5. **Episode menu:** jump to another season's episode. The web UI shows the first one stopped where you left it.
  6. **Remote over Tailscale, or with the connection throttled:** the buffering label shows the buffered seconds and the speed while stalled.
  7. **No-runtime item** (if the library has one): segments from chapters still work.
  8. **HDR10 file:** it looks like the Task 1 result.
  9. **CPU while playing 1080p H.264:** close to the spike's figure (~2 % of one core) in Task Manager.
  10. **`%LOCALAPPDATA%\Matinee`** and the output folder contain no mpv log.
- [ ] **Step 3: Update the README and the notes** per Files.
- [ ] **Step 4: Commit** `docs: playback in README; plan 2 notes updated`
