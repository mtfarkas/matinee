# Matinee Foundation Implementation Plan (plan 1 of 4)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Prove out the video overlay architecture with a throwaway spike, then build the headless core: the domain models, track selection and memory, skip-segment detection, next-episode logic, and a Jellyfin client that covers auth, browsing, direct play and progress reporting. Everything except the spike is unit-tested without a UI.

**Architecture:** `Matinee.Core` holds the models, the `IMediaServer` interface, and pure logic with no platform code. `Matinee.Jellyfin` implements `IMediaServer` over a hand-written `HttpClient` + `System.Text.Json` client (source-generated contexts, AOT-friendly). The spike is a standalone Avalonia app under `spikes/` that is never referenced by `src/`.

**Tech Stack:** .NET 10 (LTS), C#, xUnit, System.Text.Json source generation; the spike uses Avalonia (latest stable) and libmpv (`libmpv-2.dll` from a pinned shinchiro mpv-winbuild-cmake release).

**Spec:** `docs/superpowers/specs/2026-11-17-matinee-design.md`

**Plan series:**
1. Foundation (this plan).
2. Login + browsing UI: rail, home, grids, details, image cache, DPAPI token store.
3. Playback: mpv wrapper and video surface (per the spike's verdict), overlay controls, track memory wiring, skip buttons, autoplay, episode dropdown, progress timer, buffering indicator.
4. Settings, performance pass against the targets, packaging.

## Global Constraints

- Target `net10.0`; `<Nullable>enable</Nullable>`, `<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`; library projects set `<IsAotCompatible>true</IsAotCompatible>`.
- Jellyfin 10.10+ only. Never request a transcode: the stream URL is always `/Videos/{id}/stream?static=true&mediaSourceId={msid}`.
- The access token travels in the `Authorization` header (`MediaBrowser Client="Matinee", Device="…", DeviceId="…", Version="…", Token="…"`), never in URLs. That includes the stream URL, which carries headers separately for mpv.
- Jellyfin ticks are 100 ns. Convert with `TimeSpan.FromTicks`, which uses the same unit.
- Local data lives under `%LOCALAPPDATA%\Matinee` (Core takes the directory as a constructor argument, so tests use a temp dir).
- No Material styling, no transcoding fallbacks, and no playback speed anywhere.

## Review Focus

1. **Odd language tags.** Inputs like `en` vs `eng`, `ger` vs `deu`, null or `und`, or mixed case must select the same track and never throw. Pinned in Task 2 (`LanguageCodes`) and Task 3.
2. **Messy server URLs.** Inputs like `jellyfin.example.com:8096`, a trailing slash, or a path base like `/jellyfin` must all normalize to a working base URI. Pinned in Task 7.
3. **A corrupt or missing track-memory file** must start empty and must not crash. Pinned in Task 6.
4. **Bad chapter data.** Unnamed chapters, zero-length chapters, chapters past the end of the runtime, and server segments with end before start must be clamped or dropped. Pinned in Task 4.
5. **An expired or revoked token (HTTP 401)** must surface as `AuthExpiredException`, so the UI can send the user back to login rather than show a generic error. Pinned in Task 7.

---

### Task 1: Video overlay spike (throwaway, time-boxed: stop after one working session)

This task has no TDD. It's a spike whose deliverable is a verdict, and its code is never merged into `src/`.

**Files:**
- Create: `spikes/VideoOverlaySpike/` (Avalonia app project, not in `Matinee.slnx`)
- Create: `docs/superpowers/spikes/2026-11-17-video-overlay.md` (verdict)

**Interfaces:**
- Produces: the verdict doc, which plan 3 reads. Its first line is either `VERDICT: child-window + overlay window` or `VERDICT: render API fallback`.

- [ ] **Step 1: Minimal libmpv P/Invoke in the spike.** Bind `mpv_create`, `mpv_set_option_string`, `mpv_initialize`, `mpv_command`, `mpv_terminate_destroy`. Options: `wid=<child HWND>`, `vo=gpu-next`, `gpu-api=d3d11`, `hwdec=auto-safe`, `osc=no`, `input-default-bindings=no`.
- [ ] **Step 2: Host the video.** Use Avalonia's `NativeControlHost` to create a child HWND filling the main window, and play a local HDR file plus a Jellyfin direct-stream URL (header passed via `http-header-fields`).
- [ ] **Step 3: Add the overlay.** Create a borderless, transparent, owned Avalonia window (`SystemDecorations=None`, `TransparencyLevelHint=Transparent`, `ShowInTaskbar=false`, owner = main window). Keep its bounds equal to the video area on the main window's `PositionChanged`, `Resized`, `WindowState` change and `ScalingChanged`. Put a play/pause button and a seek slider on it.
- [ ] **Step 4: Run the checklist on Windows and record pass/fail for each item in the verdict doc:**
  - drag-moving and live resizing with no visible overlay lag or flicker
  - maximize, minimize and restore
  - fullscreen in and out (F11)
  - moving between two monitors with different DPI
  - keyboard input reaches the app whichever window has focus
  - Alt+Tab shows one entry
  - the overlay hides with the main window
  - HDR content still looks right
  - CPU stays near plain mpv while playing
- [ ] **Step 5: Write the verdict.** If any of the move/resize, fullscreen or DPI items fail and can't be fixed in the session, try the fallback: mpv's render API (`mpv_render_context_create` with `MPV_RENDER_API_TYPE_OPENGL`) into an Avalonia `OpenGlControlBase`, and record the same checklist. Line 1 of the doc is the `VERDICT:` line; below it go the checklist results and the workarounds that were needed.
- [ ] **Step 6: Commit**

```bash
git add spikes/VideoOverlaySpike docs/superpowers/spikes/2026-11-17-video-overlay.md
git commit -m "spike: video overlay architecture verdict"
```

---

### Task 2: Solution scaffold, Core models, `IMediaServer`, language codes

**Files:**
- Create: `Matinee.slnx`, `Directory.Build.props`, `.gitignore` (dotnet template, plus `.superpowers/`)
- Create: `src/Matinee.Core/Matinee.Core.csproj`
- Create: `src/Matinee.Core/Models/Library.cs`, `Models/MediaItem.cs`, `Models/Tracks.cs`, `Models/Playback.cs`, `Models/Segments.cs`
- Create: `src/Matinee.Core/IMediaServer.cs`, `src/Matinee.Core/LanguageCodes.cs`
- Create: `tests/Matinee.Core.Tests/Matinee.Core.Tests.csproj`, `tests/Matinee.Core.Tests/LanguageCodesTests.cs`

**Interfaces (Produces; all are `public sealed record` unless noted, in namespace `Matinee.Core`):**
```csharp
enum LibraryKind { Movies, Shows, Other }
record MediaLibrary(string Id, string Name, LibraryKind Kind);

enum MediaItemKind { Movie, Series, Season, Episode, Other }
record MediaItem(string Id, string Name, MediaItemKind Kind,
    string? SeriesId, string? SeriesName, int? SeasonNumber, int? EpisodeNumber,
    TimeSpan? Runtime, TimeSpan? ResumePosition, bool Played);
record PagedResult<T>(IReadOnlyList<T> Items, int TotalCount);

record AudioTrack(int Index, string Language, string? Title, bool IsDefault);
record SubtitleTrack(int Index, string Language, string? Title, bool IsDefault,
    bool IsForced, bool IsExternal, Uri? ExternalUri);
enum SubtitleMode { Off, ForcedOnly, Full }
record TrackPreference(string? AudioLanguage, SubtitleMode SubtitleMode, string? SubtitleLanguage);
record TrackSelection(int? AudioIndex, int? SubtitleIndex);

record Chapter(string? Name, TimeSpan Start);
enum SegmentKind { Intro, Outro }
record SkipSegment(SegmentKind Kind, TimeSpan Start, TimeSpan End);

record PlaybackSource(string ItemId, string MediaSourceId, Uri StreamUri,
    IReadOnlyDictionary<string, string> RequestHeaders, long? Bitrate, TimeSpan Duration,
    IReadOnlyList<AudioTrack> AudioTracks, IReadOnlyList<SubtitleTrack> SubtitleTracks,
    IReadOnlyList<Chapter> Chapters);
record PlaybackReport(string ItemId, string MediaSourceId, TimeSpan Position,
    bool IsPaused, int? AudioIndex, int? SubtitleIndex);
enum ImageKind { Primary, Backdrop, Thumb }

interface IMediaServer {
  Task<IReadOnlyList<MediaLibrary>> GetLibrariesAsync(CancellationToken ct);
  Task<IReadOnlyList<MediaItem>> GetNextUpAsync(int limit, CancellationToken ct);
  Task<IReadOnlyList<MediaItem>> GetResumeAsync(int limit, CancellationToken ct);
  Task<IReadOnlyList<MediaItem>> GetLatestAsync(string libraryId, int limit, CancellationToken ct);
  Task<PagedResult<MediaItem>> GetLibraryItemsAsync(string libraryId, int startIndex, int limit, CancellationToken ct);
  Task<IReadOnlyList<MediaItem>> GetEpisodesAsync(string seriesId, CancellationToken ct);
  Task<PlaybackSource> GetPlaybackSourceAsync(string itemId, CancellationToken ct);
  Task<IReadOnlyList<SkipSegment>> GetSegmentsAsync(string itemId, CancellationToken ct);
  Task ReportPlaybackStartAsync(PlaybackReport report, CancellationToken ct);
  Task ReportPlaybackProgressAsync(PlaybackReport report, CancellationToken ct);
  Task ReportPlaybackStoppedAsync(PlaybackReport report, CancellationToken ct);
  Uri GetImageUri(string itemId, ImageKind kind, int maxWidth);
}

static class LanguageCodes { static string Normalize(string? code); } // -> lowercase ISO 639-2/B, "und" for unknown
```
`AudioTrack.Language` and `SubtitleTrack.Language` are always already normalized. Index is Jellyfin's `MediaStream.Index`. Plan 3 maps it to mpv tracks via `ff-index`.

- [ ] **Step 1: Create the solution, `Directory.Build.props` (Global Constraints settings), Core and Core.Tests projects; `dotnet build` succeeds.**
- [ ] **Step 2: Write failing `LanguageCodesTests`.** Use a `[Theory]` with these input → expected pairs: `"en"→"eng"`, `"ENG"→"eng"`, `"de"→"ger"`, `"deu"→"ger"`, `"fr"→"fre"`, `"fra"→"fre"`, `"hu"→"hun"`, `"ja"→"jpn"`, `"jpn"→"jpn"`, `null→"und"`, `""→"und"`, `"  "→"und"`, `"xx"→"xx"` (unknown 2-letter codes pass through lowercased), `"en-US"→"eng"`.
- [ ] **Step 3: Run** `dotnet test tests/Matinee.Core.Tests --filter LanguageCodesTests`. Expected: FAIL (does not compile).
- [ ] **Step 4: Add the models and interface above, and implement `LanguageCodes.Normalize`.** Approach:
  - strip the region after `-` or `_`;
  - map ISO 639-1 to 639-2/B with a static dictionary covering about the 40 most common languages;
  - fold the 639-2/T variants (`deu`, `fra`, `ces`, `zho`, `nld`, `fas`, `ron`, `slk`, `sqi`, `mkd`, `msa`, `mya`, `hye`, `kat`, `eus`, `isl`, `cym`) to their /B forms.
- [ ] **Step 5: Run the tests.** Expected: PASS.
- [ ] **Step 6: Commit** `feat(core): scaffold solution, models, IMediaServer, language codes`

---

### Task 3: `TrackSelector`

**Files:**
- Create: `src/Matinee.Core/Tracks/TrackSelector.cs`
- Test: `tests/Matinee.Core.Tests/TrackSelectorTests.cs`

**Interfaces:**
- Consumes: `AudioTrack`, `SubtitleTrack`, `TrackPreference`, `TrackSelection`, `LanguageCodes` (Task 2).
- Produces: `static TrackSelection TrackSelector.Select(IReadOnlyList<AudioTrack> audio, IReadOnlyList<SubtitleTrack> subs, TrackPreference? remembered, TrackPreference defaults)`

**Rules** (from the spec: remembered per series, then the global defaults, then the file's default track):
- **Audio:** take the first track whose language equals `remembered.AudioLanguage`. If there's none, use `defaults.AudioLanguage`. If there's still none, use the `IsDefault` track, then the first track. With no audio tracks, the result is `null`.
- **Subtitle mode** comes from `remembered` if it isn't null, otherwise from `defaults`. The subtitle language follows the same fallback order as audio, but only languages are tried: if no subtitle track matches either language, the result is `null`. The file's default subtitle is never auto-selected.
  - `Off` → `null`.
  - `ForcedOnly` → the first `IsForced` track in the language, otherwise `null`.
  - `Full` → the first non-forced track in the language, otherwise a forced track in the language, otherwise `null`.
- Preference languages go through `LanguageCodes.Normalize` before comparing.

- [ ] **Step 1: Write failing tests.** Each builds tracks inline:
  - `RememberedAudioLanguageWins`: audio tracks [hun default, eng], remembered eng, defaults hun → index of eng.
  - `FallsBackToDefaultsWhenRememberedLanguageMissing`: audio [ger, hun], remembered eng, defaults hun → hun.
  - `FallsBackToFileDefaultTrack`: audio [ger, fre default], remembered eng, defaults eng → fre.
  - `NoAudioTracksGivesNullAudio`.
  - `SubtitleOffGivesNull`.
  - `ForcedOnlyPicksForcedTrackInLanguage`: subs [eng full, eng forced] → forced one.
  - `ForcedOnlyWithoutForcedTrackGivesNull`.
  - `FullPrefersNonForced`: subs [eng forced, eng full] → full one.
  - `FullFallsBackToForcedInLanguage`.
  - `FileDefaultSubtitleIsNeverAutoPicked`: subs [ger default], mode Full, language eng → null.
  - `PreferenceLanguageIsNormalized`: remembered audio `"en"` matches a track with `"eng"` (Review Focus 1).
  - `UndeterminedTracksDoNotMatchARealLanguage`: an audio track with `"und"` isn't picked for eng, but is picked as the file default.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.Core.Tests --filter TrackSelectorTests`. Expected: FAIL.
- [ ] **Step 3: Implement `TrackSelector.Select` per the rules.**
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(core): track selection with series memory and fallbacks`

---

### Task 4: `SegmentDetector`

**Files:**
- Create: `src/Matinee.Core/Segments/SegmentDetector.cs`
- Test: `tests/Matinee.Core.Tests/SegmentDetectorTests.cs`

**Interfaces:**
- Consumes: `Chapter`, `SkipSegment` (Task 2).
- Produces:
  - `static IReadOnlyList<SkipSegment> SegmentDetector.Resolve(IReadOnlyList<SkipSegment> serverSegments, IReadOnlyList<Chapter> chapters, TimeSpan duration, ChapterKeywords keywords)`
  - `sealed record ChapterKeywords(IReadOnlyList<string> Intro, IReadOnlyList<string> Outro) { static ChapterKeywords Default }`
  - `Default` is Intro = `intro, opening, op`; Outro = `outro, ending, ed, credits, end credits`.

**Rules:**
- If any valid server segment exists, return only the server segments (sorted by start). Otherwise derive segments from chapters.
- A chapter matches when its trimmed, lowercased name equals a keyword or starts with the keyword followed by a space, `:` or `-`. For example `"OP"`, `"Opening Credits"` and `"Intro - Cold open"` match; `"Operation"` doesn't.
- A chapter ends at the next chapter's start, or at `duration` for the last chapter.
- Clamp every segment to `[0, duration]`. Drop segments where `End <= Start` or that are under 1 s long.

- [ ] **Step 1: Write failing tests:**
  - `ServerSegmentsWinOverChapters`
  - `IntroChapterBecomesSegmentEndingAtNextChapter`
  - `LastCreditsChapterEndsAtDuration`
  - `KeywordMustBeWholeWord` (`"Operation"` is not an intro)
  - `KeywordsAreCaseInsensitive` (`"OP"`)
  - `UnnamedChaptersAreIgnored` (Review Focus 4)
  - `ZeroLengthChapterIsDropped`
  - `ChapterBeyondDurationIsClampedOrDropped`
  - `ServerSegmentWithEndBeforeStartIsDropped`, which then falls back to chapters (Review Focus 4)
- [ ] **Step 2: Run** with `--filter SegmentDetectorTests`. Expected: FAIL.
- [ ] **Step 3: Implement `SegmentDetector.Resolve`.**
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(core): skip-segment detection from server segments and chapters`

---

### Task 5: `NextEpisodeResolver`

**Files:**
- Create: `src/Matinee.Core/Episodes/NextEpisodeResolver.cs`
- Test: `tests/Matinee.Core.Tests/NextEpisodeResolverTests.cs`

**Interfaces:**
- Consumes: `MediaItem` (Task 2), and the episode list that `IMediaServer.GetEpisodesAsync` returns in any order.
- Produces: `static MediaItem? NextEpisodeResolver.Next(IReadOnlyList<MediaItem> seriesEpisodes, string currentEpisodeId)`

**Rules:**
- Order the episodes by `SeasonNumber`, then `EpisodeNumber`, with nulls last.
- Exclude season 0 (specials) unless the current episode is itself in season 0.
- Return the episode after the current one, crossing season boundaries. Return `null` at the end of the list, or when the current id isn't in the list.

- [ ] **Step 1: Write failing tests:**
  - `NextInSameSeason`
  - `CrossesIntoNextSeason`
  - `LastEpisodeReturnsNull`
  - `UnorderedInputIsSorted`
  - `SpecialsSkippedFromRegularSeason`
  - `UnknownCurrentIdReturnsNull`
- [ ] **Step 2: Run** with `--filter NextEpisodeResolverTests`. Expected: FAIL.
- [ ] **Step 3: Implement `NextEpisodeResolver.Next`.**
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(core): next-episode resolution`

---

### Task 6: `TrackMemoryStore`

**Files:**
- Create: `src/Matinee.Core/Tracks/TrackMemoryStore.cs`, `src/Matinee.Core/Tracks/TrackMemoryJsonContext.cs`
- Test: `tests/Matinee.Core.Tests/TrackMemoryStoreTests.cs`

**Interfaces:**
- Consumes: `TrackPreference` (Task 2).
- Produces: `sealed class TrackMemoryStore(string dataDirectory)` with:
  - `TrackPreference? Get(string seriesId)`
  - `void Set(string seriesId, TrackPreference preference)`
  - `Task SaveAsync(CancellationToken ct)`

  The file is `{dataDirectory}/track-memory.json`, shaped as a JSON object keyed by series id. It loads lazily on first `Get` or `Set`. Saving writes `track-memory.json.tmp`, then replaces the real file atomically with `File.Move(tmp, path, overwrite: true)`.

- [ ] **Step 1: Write failing tests** (each uses a fresh temp dir):
  - `RoundTripsAcrossInstances`
  - `UnknownSeriesReturnsNull`
  - `MissingFileStartsEmpty`
  - `CorruptFileStartsEmptyAndIsOverwrittenOnSave` (Review Focus 3; write `"{not json"` first)
  - `SetOverwritesPreviousPreference`
  - `CreatesDataDirectoryIfMissing`
- [ ] **Step 2: Run** with `--filter TrackMemoryStoreTests`. Expected: FAIL.
- [ ] **Step 3: Implement `TrackMemoryStore`.** Use source-generated `System.Text.Json` (`TrackMemoryJsonContext`), with enums written as strings.
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(core): persistent per-series track memory`

---

### Task 7: Jellyfin connection, auth and Quick Connect

**Files:**
- Create: `src/Matinee.Jellyfin/Matinee.Jellyfin.csproj` (references Core)
- Create: `src/Matinee.Jellyfin/ServerAddress.cs`, `JellyfinSession.cs`, `JellyfinClientInfo.cs`, `JellyfinHttp.cs`, `JellyfinAuthenticator.cs`, `AuthExpiredException.cs`, `Dto/AuthDtos.cs`, `JellyfinJsonContext.cs`
- Create: `tests/Matinee.Jellyfin.Tests/Matinee.Jellyfin.Tests.csproj`, `tests/Matinee.Jellyfin.Tests/StubHttpHandler.cs`, `ServerAddressTests.cs`, `JellyfinAuthenticatorTests.cs`

**Interfaces (Produces):**
```csharp
static class ServerAddress { static Uri Normalize(string input); } // throws FormatException on garbage
sealed record JellyfinClientInfo(string DeviceName, string DeviceId, string Version);
sealed record JellyfinSession(Uri ServerUri, string UserId, string AccessToken);
sealed record QuickConnectCode(string Secret, string Code);
sealed class AuthExpiredException : Exception;
sealed class JellyfinAuthenticator(HttpClient http, JellyfinClientInfo client) {
  Task<JellyfinSession> LoginAsync(Uri server, string username, string password, CancellationToken ct);
  Task<QuickConnectCode> InitiateQuickConnectAsync(Uri server, CancellationToken ct);
  Task<bool> IsQuickConnectApprovedAsync(Uri server, string secret, CancellationToken ct);
  Task<JellyfinSession> CompleteQuickConnectAsync(Uri server, string secret, CancellationToken ct);
}
internal static class JellyfinHttp {
  static string AuthorizationHeader(JellyfinClientInfo client, string? token);
  static Task<T> SendAsync<T>(HttpClient http, HttpRequestMessage req, JsonTypeInfo<T> type, CancellationToken ct);
}
```
- **`AuthorizationHeader` exact format:** `MediaBrowser Client="Matinee", Device="{DeviceName}", DeviceId="{DeviceId}", Version="{Version}"`, followed by `, Token="{token}"` when a token is given.
- **`SendAsync` errors:** a 401 throws `AuthExpiredException`; any other failure status throws `HttpRequestException` with the status code.
- **Endpoints:**
  - `POST /Users/AuthenticateByName` with body `{"Username","Pw"}`, returning `{User:{Id}, AccessToken}`.
  - `POST /QuickConnect/Initiate`, returning `{Secret, Code}`.
  - `GET /QuickConnect/Connect?secret=`, returning `{Authenticated}`.
  - `POST /Users/AuthenticateWithQuickConnect` with body `{"Secret"}`, returning the same shape as login.

`StubHttpHandler` (test helper) records each `HttpRequestMessage` with its body as a string, and returns queued `(HttpStatusCode, string json)` responses.

- [ ] **Step 1: Write failing `ServerAddressTests`** (Review Focus 2) as a theory of input → expected `Uri.ToString()`:
  - `"192.0.2.10:8096"` → `"http://192.0.2.10:8096/"`
  - `"http://jellyfin.example.com:8096/"` → `"http://jellyfin.example.com:8096/"`
  - `"https://media.example.com/jellyfin"` → `"https://media.example.com/jellyfin/"`
  - `"  jellyfin.example.com:8096  "` → `"http://jellyfin.example.com:8096/"`
  - `"https://x/jellyfin/web/index.html"` → `"https://x/jellyfin/"` (strips `/web...`)
  - `""` and `"ht!tp://"` throw `FormatException`.
- [ ] **Step 2: Write failing `JellyfinAuthenticatorTests`:**
  - `LoginPostsCredentialsAndParsesSession`: asserts path `/Users/AuthenticateByName`, the JSON body, the `Authorization` header with no `Token`, and the returned `UserId` and `AccessToken`.
  - `LoginKeepsPathBase`: server `https://x/jellyfin/` → request to `/jellyfin/Users/AuthenticateByName`.
  - `WrongPasswordThrowsAuthExpired`: a 401 throws `AuthExpiredException` (Review Focus 5).
  - `QuickConnectFlow`: initiate → poll false → poll true → complete, checking each request's path and query.
  - `ServerErrorThrowsHttpRequestException`: a 500.
- [ ] **Step 3: Run** `dotnet test tests/Matinee.Jellyfin.Tests`. Expected: FAIL.
- [ ] **Step 4: Implement `ServerAddress.Normalize`.** Default the scheme to `http`, keep the path base, strip anything from `/web` onward, and ensure a trailing slash. Build requests by combining relative paths against the base without a leading slash, so the path base survives.
- [ ] **Step 5: Implement `JellyfinHttp`, the DTOs, `JellyfinJsonContext` (source-generated, case-insensitive property names) and `JellyfinAuthenticator`.**
- [ ] **Step 6: Run.** Expected: PASS.
- [ ] **Step 7: Commit** `feat(jellyfin): server address, login, quick connect`

---

### Task 8: `JellyfinServer`: browsing and images

**Files:**
- Create: `src/Matinee.Jellyfin/JellyfinServer.cs`, `Dto/ItemDtos.cs`, `Mapping/ItemMapper.cs`
- Modify: `src/Matinee.Jellyfin/JellyfinJsonContext.cs` (register the DTOs)
- Test: `tests/Matinee.Jellyfin.Tests/JellyfinServerBrowsingTests.cs`, `tests/Matinee.Jellyfin.Tests/Fixtures/*.json`

**Interfaces:**
- Consumes: `JellyfinSession`, `JellyfinClientInfo`, `JellyfinHttp`, `JellyfinJsonContext` (Task 7); `IMediaServer` and the models (Task 2).
- Produces: `sealed class JellyfinServer(HttpClient http, JellyfinSession session, JellyfinClientInfo client) : IMediaServer`. This task implements the browsing members and `GetImageUri`. Task 9 implements the rest, which throw `NotImplementedException` until then.

**Endpoint mapping.** Every request carries the token header. `{u}` is `session.UserId`.

| Method | Request |
|---|---|
| `GetLibrariesAsync` | `GET /UserViews?userId={u}`. `CollectionType` `movies`→Movies, `tvshows`→Shows; `music`, `photos`, `musicvideos`, `books`, `livetv`, `playlists` are excluded; anything else → Other. |
| `GetNextUpAsync` | `GET /Shows/NextUp?userId={u}&limit={n}&fields=UserData` |
| `GetResumeAsync` | `GET /UserItems/Resume?userId={u}&limit={n}&mediaTypes=Video` |
| `GetLatestAsync` | `GET /Items/Latest?userId={u}&parentId={id}&limit={n}` (bare JSON array) |
| `GetLibraryItemsAsync` | `GET /Items?userId={u}&parentId={id}&recursive=true&includeItemTypes=Movie,Series&sortBy=SortName&startIndex={s}&limit={n}` → `PagedResult` from `Items` + `TotalRecordCount` |
| `GetEpisodesAsync` | `GET /Shows/{seriesId}/Episodes?userId={u}&fields=UserData` |
| `GetImageUri` | `{base}Items/{id}/Images/{Primary\|Backdrop\|Thumb}?maxWidth={w}&quality=90`. Images need no token. |

**`ItemMapper` field mapping:**
- `Type` to `MediaItemKind`.
- `ParentIndexNumber` → `SeasonNumber`, `IndexNumber` → `EpisodeNumber`.
- `RunTimeTicks` → `Runtime`.
- `UserData.PlaybackPositionTicks` → `ResumePosition` (null when 0).
- `UserData.Played` → `Played`.

- [ ] **Step 1: Add the JSON fixtures.** Use realistic Jellyfin 10.10 shapes: `userviews.json` (movies, tvshows, music), `nextup.json`, `items-page.json` (TotalRecordCount 1234), `episodes.json`, `latest.json` (bare array).
- [ ] **Step 2: Write failing tests:**
  - `LibrariesMapKindsAndHideMusic`
  - `NextUpMapsEpisodeFieldsAndResume`
  - `ZeroResumeTicksMapsToNull`
  - `LibraryItemsArePaged` (asserts the query string and `TotalCount == 1234`)
  - `LatestParsesBareArray`
  - `ImageUriHasNoToken`
  - `ExpiredTokenOnBrowseThrowsAuthExpired` (Review Focus 5)
- [ ] **Step 3: Run** with `--filter JellyfinServerBrowsingTests`. Expected: FAIL.
- [ ] **Step 4: Implement the DTOs, `ItemMapper`, and the browsing members of `JellyfinServer`.**
- [ ] **Step 5: Run.** Expected: PASS.
- [ ] **Step 6: Commit** `feat(jellyfin): libraries, next up, resume, items, episodes, images`

---

### Task 9: `JellyfinServer`: direct play, segments, reporting

**Files:**
- Modify: `src/Matinee.Jellyfin/JellyfinServer.cs`, `Dto/ItemDtos.cs`, `Mapping/ItemMapper.cs`
- Create: `src/Matinee.Jellyfin/Dto/PlaybackDtos.cs`
- Test: `tests/Matinee.Jellyfin.Tests/JellyfinServerPlaybackTests.cs`, `Fixtures/item-full.json`, `Fixtures/segments.json`

**Interfaces:**
- Consumes: everything from Tasks 2, 7 and 8; `LanguageCodes.Normalize`.
- Produces: the remaining `IMediaServer` members on `JellyfinServer`.

**`GetPlaybackSourceAsync`:**
- Request: `GET /Users/{u}/Items/{id}?fields=MediaSources,MediaStreams,Chapters`, then take `MediaSources[0]`.
- `StreamUri` = `{base}Videos/{id}/stream?static=true&mediaSourceId={msid}`.
- `RequestHeaders` = `{ "Authorization": <header with token> }`.
- Audio and subtitle tracks come from `MediaStreams`, using `Type` of `Audio` or `Subtitle`. Languages are normalized. The title is `DisplayTitle`, falling back to `Title`.
- External subtitles get `ExternalUri` = `{base}` + `DeliveryUrl` (relative).
- `Duration` comes from `RunTimeTicks`, and `Bitrate` from `MediaSources[0].Bitrate`.

**`GetSegmentsAsync`:**
- Request: `GET /MediaSegments/{id}`, which returns `{Items:[{Type, StartTicks, EndTicks}]}`.
- `Intro` → Intro and `Outro` → Outro. Other types (`Recap`, `Preview`, `Commercial`, `Unknown`) are ignored.
- A 404 returns an empty list, for servers without segment support.

**Reporting:**
- `POST /Sessions/Playing`, `/Sessions/Playing/Progress` and `/Sessions/Playing/Stopped`.
- Body: `{ItemId, MediaSourceId, PositionTicks, IsPaused, AudioStreamIndex, SubtitleStreamIndex, PlayMethod:"DirectPlay", CanSeek:true}`. A null subtitle index is sent as `-1`.

- [ ] **Step 1: Add the fixtures.** `item-full.json` has 2 audio tracks (eng default, `"de"`), 3 subtitles (eng full, eng forced, an external hun with `DeliveryUrl`) and 4 chapters. `segments.json` has Intro, Outro and Recap.
- [ ] **Step 2: Write failing tests:**
  - `StreamUriIsStaticDirectPlayWithoutToken`: asserts `static=true` and `mediaSourceId`, that there's no `api_key` or `ApiKey` in the URI, and that the header contains the token.
  - `TracksAreMappedAndNormalized`: `"de"` → `"ger"`, plus the forced flag and the external URI.
  - `ChaptersAndDurationMapped`.
  - `SegmentsKeepIntroOutroOnly`.
  - `SegmentsNotFoundGivesEmpty`.
  - `ProgressReportBodyUsesTicksAndDirectPlay`: 90 s → `PositionTicks` 900000000, subtitle null → `-1`.
  - `StartAndStopHitCorrectPaths`.
- [ ] **Step 3: Run** with `--filter JellyfinServerPlaybackTests`. Expected: FAIL.
- [ ] **Step 4: Implement the members per the bullets above.**
- [ ] **Step 5: Run the whole suite** with `dotnet test`. Expected: all PASS, with no warnings.
- [ ] **Step 6: Commit** `feat(jellyfin): direct-play source, media segments, playback reporting`
