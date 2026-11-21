# Matinee Login + Browsing Implementation Plan (plan 2 of 4)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build the first runnable Matinee app: sign in (password or Quick Connect), a token kept with DPAPI, the sidebar rail built from the server's libraries, Home (Next Up, Continue Watching, Recently added), virtualized library grids, the series → season → episode pages, movie and episode details pages (track pickers, resume or start over, bitrate), Search, and a minimal account page with sign-out. Images are requested resized and cached in memory and on disk. Pressing Play produces a fully resolved `PlayRequest` and hands it to an `IPlaybackLauncher`. Plan 3 supplies the real launcher.

**Architecture:**
- **Core:** gains the platform-free pieces: `ImageRef` on `MediaItem`, item details, settings and account stores, `PlaybackPlanner` (which turns an item plus track memory into a `PlayRequest`), and `TrackPreferences` (which turns a user's pick into a remembered preference).
- **Jellyfin:** gains server probing, details, seasons, search, image tags and logout.
- **`Matinee.App`** (new, Avalonia 12):
  - MVVM with CommunityToolkit.Mvvm source generators;
  - a hand-written composition root (no DI container, no reflection), for cold start;
  - compiled bindings;
  - a static view locator.
- **ViewModels** are plain .NET and are unit-tested with a fake `IMediaServer`. One headless Avalonia test project covers the shell and grid virtualization.

**Tech Stack:** .NET 10, C#, Avalonia 12.1.6 (+ Avalonia.Themes.Fluent, Avalonia.Headless.XUnit for view tests), CommunityToolkit.Mvvm (latest stable), System.Security.Cryptography.ProtectedData, Microsoft.Extensions.TimeProvider.Testing (tests), xUnit.

**Spec:** `docs/superpowers/specs/2026-11-17-matinee-design.md`
**Inputs from plan 1:** the code on `main`, and the deferred minors in plan 1's final report. This plan fixes #2 (redaction), #3 (base URI without a trailing slash), #4 (Quick Connect disabled), #5 (legacy route) and #6 (`IsAotCompatible` on tests). #1 (zero duration) belongs to plan 3.

## Global Constraints

- **Build settings (from plan 1):** `net10.0`, `Nullable` enabled, `TreatWarningsAsErrors`. Library projects (`Matinee.Core`, `Matinee.Jellyfin`) are `IsAotCompatible`. `Matinee.App` uses `<AvaloniaUseCompiledBindingsByDefault>true</AvaloniaUseCompiledBindingsByDefault>`.
- **Jellyfin 10.10+ only.** Refuse older servers at login with a clear message. Never request a transcode.
- **The access token travels only in the `Authorization` header, never in a URL.** Image URLs need no token.
- **The token is stored with Windows DPAPI** (`DataProtectionScope.CurrentUser`). Everything else local lives under `%LOCALAPPDATA%\Matinee`, passed into stores as a directory so tests use temp dirs.
- **The server is a Raspberry Pi that's "modest at serving images":**
  - always request resized images (`maxWidth`) and cache them in memory and on disk;
  - never request an image the server didn't list a tag for;
  - at most 4 concurrent image downloads.
- **Visual direction B:** dark UI, a narrow icon rail (Home, one entry per library with a movies, shows or other icon, Search, then Settings at the bottom). Next Up uses wide 16:9 thumbnails with a thin progress bar, the title and "S2 E5 · 22 min left". Library rows and grids use 2:3 posters. Flat, no Material look, no busy chrome.
- **Hidden library types:** music, photos, music videos, books, live TV, playlists and boxsets (plan 1 already filters them).
- **"Snappy" (measured in plan 4; this plan must not preclude it):**
  - cold start under 1.5 s to an interactive Home with a warm image cache;
  - under 150 MB RAM while browsing;
  - smooth scrolling through 1,000+ posters.
  - So: virtualized grids, thumbnail-sized decoded images, no reflection-based DI or view location, and no network on the UI thread before the first frame.
- No playback speed, no transcoding fallbacks, nothing from the spec's non-goals.

## Review Focus

1. **Server unreachable or slow** (Pi asleep, Tailscale down, a timeout).
   - Expected: the shell appears immediately with a saved session, and each page shows an inline "Can't reach {ServerName}" with Retry instead of hanging or crashing.
   - Pinned in Task 8 (`HomeShowsErrorWithRetryWhenServerUnreachable`) and Task 5 (`StartupWithSavedSessionDoesNotTouchNetwork`).
2. **Token revoked mid-browse.** Several requests return 401 at once.
   - Expected: exactly one trip back to login, with "Your session expired. Sign in again.", and the stored token deleted.
   - Pinned in Task 5 (`ConcurrentAuthExpiredNavigatesToLoginOnce`).
3. **Fast scrolling through 1,000+ items.**
   - Expected: no request storm on the Pi (≤ 4 concurrent downloads, duplicate requests merged, cancelled when scrolled away) and bounded memory.
   - Pinned in Task 7 (`DiskImageCache` tests) and Task 9 (`PagedItemSource` dedupe test, headless `GridRealizesOnlyVisibleRows`).
4. **Missing metadata:** no image, no runtime, no year, no overview, an episode without season or episode numbers, a series with no seasons.
   - Expected: placeholders, no crash, and no image requests for images that don't exist.
   - Pinned in Task 1 (`ItemWithoutImageTagsHasNoImageRefs`) and Task 8 (`NextUpLabelHandlesMissingNumbersAndRuntime`).
5. **Login mistakes:** a typo'd address, a missing port, an old Jellyfin, Quick Connect disabled, a wrong password, Quick Connect cancelled.
   - Expected: each gets its own message, and nothing is stored on failure.
   - Pinned in Task 2 (`ServerProbe` tests) and Task 6 (`LoginViewModel` tests).

---

### Task 1: Core model additions and Jellyfin details, seasons, search and image tags

**Files:**
- Modify: `src/Matinee.Core/Models/MediaItem.cs`, `src/Matinee.Core/IMediaServer.cs`
- Create: `src/Matinee.Core/Models/MediaItemDetails.cs`
- Modify: `src/Matinee.Jellyfin/JellyfinServer.cs`, `Dto/ItemDtos.cs`, `Mapping/ItemMapper.cs`, `JellyfinJsonContext.cs`
- Test: `tests/Matinee.Jellyfin.Tests/JellyfinServerDetailsTests.cs`; update `JellyfinServerBrowsingTests.cs`, `JellyfinServerPlaybackTests.cs` and the fixtures (add image tags)

**Interfaces (Produces, namespace `Matinee.Core`):**
```csharp
sealed record ImageRef(string ItemId, ImageKind Kind, string Tag);
// MediaItem gains three trailing optional parameters (existing callers keep compiling):
record MediaItem(..., bool Played, ImageRef? Poster = null, ImageRef? Landscape = null, ImageRef? Backdrop = null);
sealed record MediaItemDetails(MediaItem Item, string? Overview, int? Year, IReadOnlyList<string> Genres,
    string? OfficialRating, PlaybackSource? Source);   // Source null for Series/Season
// IMediaServer: replace GetImageUri(string, ImageKind, int) with
Uri GetImageUri(ImageRef image, int maxWidth);
Task<MediaItemDetails> GetItemDetailsAsync(string itemId, CancellationToken ct);
Task<IReadOnlyList<MediaItem>> GetSeasonsAsync(string seriesId, CancellationToken ct);
Task<IReadOnlyList<MediaItem>> SearchAsync(string query, int limit, CancellationToken ct);
```

**Image ref mapping** (in `ItemMapper`, from `ImageTags`, `BackdropImageTags`, `SeriesPrimaryImageTag`, `ParentThumbItemId` + `ParentThumbImageTag`, `ParentBackdropItemId` + `ParentBackdropImageTags`). A ref exists only when its tag exists.
- **Poster (2:3):**
  - Movie, Series, Season: own `Primary`.
  - Season with no Primary: the series' Primary (`SeriesId` + `SeriesPrimaryImageTag`).
  - Episode: the series' Primary.
- **Landscape (16:9):**
  - Episode: own `Primary` (the screenshot), else the parent's Thumb, else the parent's Backdrop[0].
  - Others: own `Thumb`, else own Backdrop[0].
- **Backdrop:** own Backdrop[0], else the parent's Backdrop[0].

**Endpoints:**
- **All list endpoints** (NextUp, Resume, Latest, Items, Episodes, Seasons, Search) append `&enableImageTypes=Primary,Backdrop,Thumb&imageTypeLimit=1`.
- **`GetItemDetailsAsync`:** `GET /Items/{id}?userId={u}&fields=MediaSources,MediaStreams,Chapters,Overview,Genres`.
  - `Source` is built with plan 1's `ToPlaybackSource` when `MediaSources` is non-empty, otherwise null.
  - `Year` comes from `ProductionYear`.
- **`GetPlaybackSourceAsync`:** now uses the same route (plan 1 minor #5).
- **`GetSeasonsAsync`:** `GET /Shows/{seriesId}/Seasons?userId={u}&fields=UserData` plus the image params.
- **`SearchAsync`:** `GET /Items?userId={u}&searchTerm={escaped}&includeItemTypes=Movie,Series,Episode&recursive=true&limit={n}` plus the image params.
- **`GetImageUri`:** `{base}Items/{id}/Images/{Kind}?tag={tag}&maxWidth={w}&quality=90`. `Backdrop` uses `Images/Backdrop/0`.

- [ ] **Step 1: Add image tags to the fixtures.** Add `ImageTags`, `BackdropImageTags`, `SeriesPrimaryImageTag` and `ParentThumb*` fields to `nextup.json`, `items-page.json` and `episodes.json`. Leave one item in each without any tags. Add `details-movie.json` (Overview, ProductionYear 2018, Genres, OfficialRating "PG-13", one media source) and `seasons.json` (two seasons, one without its own Primary).
- [ ] **Step 2: Write failing tests** in `JellyfinServerDetailsTests`:
  - `EpisodePosterIsSeriesPrimaryAndLandscapeIsOwnPrimary`
  - `EpisodeWithoutScreenshotFallsBackToParentThumb`
  - `ItemWithoutImageTagsHasNoImageRefs` (Review Focus 4)
  - `SeasonWithoutPrimaryUsesSeriesPrimary`
  - `ImageUriCarriesTagAndWidthButNoToken`: expects `https://x/jellyfin/Items/movie-1/Images/Primary?tag=t1&maxWidth=300&quality=90`, and Backdrop uses `/Backdrop/0`.
  - `DetailsMapOverviewYearGenresAndSource`
  - `SeriesDetailsHaveNullSource`
  - `SeasonsRequestPathAndQuery`
  - `SearchEscapesTermAndRequestsMoviesSeriesEpisodes`: the term `"blade runner & co"` arrives as `searchTerm=blade%20runner%20%26%20co`.
  - In the browsing and playback tests, update every expected query string for the appended image params and the playback-source route.
- [ ] **Step 3: Run** `dotnet test tests/Matinee.Jellyfin.Tests`. Expected: FAIL (does not compile).
- [ ] **Step 4: Implement** the models, the DTO fields, the mapper rules above, and the new and changed `JellyfinServer` members.
- [ ] **Step 5: Run** `dotnet test Matinee.slnx`. Expected: all PASS.
- [ ] **Step 6: Commit** `feat: item details, seasons, search and tagged image refs`

---

### Task 2: Server probe, Quick Connect availability, logout and redaction

**Files:**
- Create: `src/Matinee.Jellyfin/ServerProbe.cs`, `Dto/SystemDtos.cs`
- Modify: `src/Matinee.Jellyfin/JellyfinAuthenticator.cs`, `JellyfinSession.cs`, `JellyfinHttp.cs`, `Dto/AuthDtos.cs`, `JellyfinJsonContext.cs`
- Test: `tests/Matinee.Jellyfin.Tests/ServerProbeTests.cs`; extend `JellyfinAuthenticatorTests.cs`

**Interfaces (Produces, namespace `Matinee.Jellyfin`):**
```csharp
sealed record PublicServerInfo(Uri ServerUri, string ServerName, Version Version, bool QuickConnectEnabled);
enum ProbeFailure { InvalidAddress, Unreachable, NotJellyfin, UnsupportedVersion }
sealed class ServerProbeException(ProbeFailure reason, string message) : Exception(message) { ProbeFailure Reason { get; } }
sealed class ServerProbe(HttpClient http, JellyfinClientInfo client) {
  Task<PublicServerInfo> ProbeAsync(string input, CancellationToken ct);
}
// JellyfinSession gains a trailing optional UserName; ToString of JellyfinSession, QuickConnectCode
// and AuthenticateByNameRequest redacts AccessToken / Secret / Pw as "***".
sealed record JellyfinSession(Uri ServerUri, string UserId, string AccessToken, string? UserName = null);
sealed class QuickConnectUnavailableException : Exception;
// JellyfinAuthenticator additions:
Task LogoutAsync(JellyfinSession session, CancellationToken ct);   // POST /Sessions/Logout with token; errors swallowed
```

**`ProbeAsync` rules:**
- **Invalid address:** `ServerAddress.Normalize` throws → `InvalidAddress`.
- **Candidates, in order:** the normalized URI. Then, only when the input had no scheme and no explicit port, the same host on port `8096`.
- **Per candidate:** `GET System/Info/Public` with a 5 s timeout (linked CTS).
  - A connection failure or timeout moves on to the next candidate.
  - A 2xx whose JSON lacks `Version` → `NotJellyfin`.
  - A `Version` below `10.10.0` → `UnsupportedVersion`, with the message "This server runs Jellyfin {v}. Matinee needs 10.10 or newer."
- **All candidates fail** → `Unreachable`.
- **`QuickConnectEnabled`:** `GET QuickConnect/Enabled` (a bare JSON `true`/`false`). Any failure means false.
- **Result:** `ServerName` comes from the response, falling back to the host.

**Also:**
- `JellyfinHttp.Request` appends `/` to a base URI path that lacks one (plan 1 minor #3).
- `InitiateQuickConnectAsync` maps a 401 to `QuickConnectUnavailableException` (plan 1 minor #4).
- Login and Quick Connect completion fill `UserName` from `User.Name`.

- [ ] **Step 1: Write failing `ServerProbeTests`** using `StubHttpHandler`. Add an `EnqueueException(Exception)` overload for connection failures.
  - `ProbesTypedAddressFirst`
  - `FallsBackToPort8096WhenNoPortTyped`: the first candidate throws `HttpRequestException`; the second answers; the result is `http://jellyfin.example.com:8096/`.
  - `DoesNotTryFallbackWhenPortTyped`
  - `OldServerIsUnsupported` (`"10.9.11"`)
  - `NonJellyfinResponseIsNotJellyfin` (`{"hello":1}`)
  - `UnreachableWhenAllCandidatesFail`
  - `GarbageAddressIsInvalid`
  - `QuickConnectFlagReadFromEnabledEndpoint`
  - `QuickConnectFlagFalseWhenEndpointFails`
- [ ] **Step 2: Write failing authenticator tests:**
  - `LoginFillsUserName`
  - `SessionToStringRedactsToken`: `Assert.DoesNotContain("tok-abc", session.ToString())`.
  - `QuickConnectCodeToStringRedactsSecret`
  - `QuickConnectDisabledThrowsUnavailable`
  - `LogoutPostsWithTokenAndSwallowsErrors`
  - `BaseUriWithoutTrailingSlashKeepsPathBase`: `new Uri("https://x/jellyfin")` → `/jellyfin/Users/AuthenticateByName`.
- [ ] **Step 3: Run** `dotnet test tests/Matinee.Jellyfin.Tests`. Expected: FAIL.
- [ ] **Step 4: Implement** per the rules above. Redaction overrides `PrintMembers`.
- [ ] **Step 5: Run** `dotnet test Matinee.slnx`. Expected: PASS.
- [ ] **Step 6: Commit** `feat(jellyfin): server probe, quick connect availability, logout, redacted records`

---

### Task 3: Local stores: settings, account and the DPAPI secret store

**Files:**
- Create: `src/Matinee.Core/Storage/AtomicJsonFile.cs`, `src/Matinee.Core/Settings/AppSettings.cs`, `Settings/SettingsStore.cs`, `Settings/SettingsJsonContext.cs`, `src/Matinee.Core/Account/SavedAccount.cs`, `Account/AccountStore.cs`, `Account/ISecretStore.cs`
- The DPAPI implementation of `ISecretStore` is Windows-only, so it lives in the App project (Task 5).
- Test: `tests/Matinee.Core.Tests/SettingsStoreTests.cs`, `AccountStoreTests.cs`

**Interfaces (Produces, namespace `Matinee.Core`):**
```csharp
static class AtomicJsonFile {   // the tmp + Flush(true) + File.Move pattern from TrackMemoryStore; missing/corrupt/unreadable -> null
  static T? Read<T>(string path, JsonTypeInfo<T> type) where T : class;
  static Task WriteAsync<T>(string path, T value, JsonTypeInfo<T> type, CancellationToken ct);
}
sealed record AppSettings(TrackPreference DefaultTracks) {
  static AppSettings Default { get; }   // DefaultTracks = new(null, SubtitleMode.Off, null)
}
sealed class SettingsStore(string dataDirectory) { AppSettings Load(); Task SaveAsync(AppSettings s, CancellationToken ct); } // settings.json
sealed record SavedAccount(Uri ServerUri, string ServerName, string UserId, string UserName);
sealed class AccountStore(string dataDirectory) {
  string DeviceId { get; }            // device.json; generated once (Guid "N"), then stable
  SavedAccount? Load();               // account.json
  Task SaveAsync(SavedAccount a, CancellationToken ct);
  void Delete();
}
interface ISecretStore { string? ReadToken(); void WriteToken(string token); void DeleteToken(); }
```
Plan 4 adds more `AppSettings` members. The record shape and the `with`-friendly defaults must allow that.

- [ ] **Step 1: Write failing tests:**
  - `SettingsDefaultWhenMissing`
  - `SettingsRoundTrip`
  - `CorruptSettingsFallBackToDefault`
  - `DeviceIdIsStableAcrossInstances`
  - `DeviceIdSurvivesAccountDelete`
  - `AccountRoundTripAndDelete`
  - `CorruptAccountLoadsAsNull`
- [ ] **Step 2: Run** `dotnet test tests/Matinee.Core.Tests --filter "SettingsStoreTests|AccountStoreTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.** `TrackMemoryStore` keeps its own code (it needs its locking). Don't refactor it.
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(core): settings, account and secret-store abstractions`

---

### Task 4: `PlaybackPlanner` and `TrackPreferences`

**Files:**
- Create: `src/Matinee.Core/Playback/PlayRequest.cs`, `Playback/PlaybackPlanner.cs`, `src/Matinee.Core/Tracks/TrackPreferences.cs`
- Test: `tests/Matinee.Core.Tests/PlaybackPlannerTests.cs`, `TrackPreferencesTests.cs`, `tests/Matinee.Core.Tests/Fakes/FakeMediaServer.cs`

**Interfaces (Produces):**
```csharp
enum ResumeChoice { Resume, StartOver }
sealed record PlayRequest(MediaItem Item, PlaybackSource Source, TrackSelection Tracks, TimeSpan StartPosition);
sealed class PlaybackPlanner(IMediaServer server, TrackMemoryStore memory, Func<TrackPreference> defaults) {
  Task<PlayRequest> PlanAsync(MediaItem item, ResumeChoice resume, CancellationToken ct);
  PlayRequest Plan(MediaItem item, PlaybackSource source, ResumeChoice resume);   // when the details page already has the source
}
static class TrackPreferences {
  // What to remember after the user picks tracks (details page now, mid-playback in plan 3).
  static TrackPreference FromPick(AudioTrack? audio, SubtitleTrack? subtitle, TrackPreference? previous);
}
```
**Rules:**
- **Remembered preference:** `memory.Get(item.SeriesId)` only for episodes that have a `SeriesId`. Movies use only `defaults()`, as the spec says.
- **Start position:** `Resume` uses `item.ResumePosition ?? Zero`; `StartOver` uses `Zero`.
- **`FromPick`:**
  - Audio language: the picked track's language, or `previous?.AudioLanguage` when audio is null.
  - Subtitle null → mode `Off`, keeping `previous?.SubtitleLanguage`.
  - A forced subtitle → `ForcedOnly`, with its language.
  - Otherwise `Full`, with its language.
  - An `und` language is stored as null.

`FakeMediaServer` (a test helper, reused by the App tests via a linked file) has settable result properties per member, records calls, and can be told to throw per member.

- [ ] **Step 1: Write failing tests:**
  - `EpisodeUsesSeriesMemory`
  - `MovieIgnoresMemoryAndUsesDefaults`
  - `ResumeUsesServerPositionAndStartOverUsesZero`
  - `PlanAsyncFetchesSourceOnce`
  - `FromPickForcedSubtitleIsForcedOnly`
  - `FromPickNoSubtitleIsOffAndKeepsLanguage`
  - `FromPickNullAudioKeepsPreviousAudio`
  - `FromPickUndeterminedLanguageStoredAsNull`
- [ ] **Step 2: Run** with `--filter "PlaybackPlannerTests|TrackPreferencesTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(core): playback planner and track preference from user picks`

---

### Task 5: App scaffold: shell, theme, navigation, session guard, DPAPI

**Files:**
- Create: `src/Matinee.App/Matinee.App.csproj` (WinExe, `ApplicationManifest` PerMonitorV2 like the spike), `Program.cs`, `App.axaml(.cs)`, `AppServices.cs`, `MainWindow.axaml(.cs)`
- Create: `src/Matinee.App/Theme/Colors.axaml`, `Typography.axaml`, `Controls.axaml`, `Icons.axaml`
- Create: `src/Matinee.App/Navigation/PageViewModel.cs`, `Navigator.cs`, `ViewLocator.cs`, `RootViewModel.cs`, `SessionGuard.cs`
- Create: `src/Matinee.App/Platform/Windows/DpapiSecretStore.cs`, `src/Matinee.App/Playback/IPlaybackLauncher.cs`, `Playback/PendingPlaybackLauncher.cs`
- Modify: `Directory.Build.props` (`IsAotCompatible` condition → `$(MSBuildProjectDirectory.StartsWith('$(MSBuildThisFileDirectory)src'))`, plan 1 minor #6), `Matinee.slnx`
- Test: `tests/Matinee.App.Tests/` (xUnit + Avalonia.Headless.XUnit. If that package version needs xunit.v3, this project uses xunit.v3; the other test projects stay as they are): `NavigatorTests.cs`, `SessionGuardTests.cs`, `DpapiSecretStoreTests.cs`, `StartupTests.cs`. Link `tests/Matinee.Jellyfin.Tests/StubHttpHandler.cs` and `tests/Matinee.Core.Tests/Fakes/FakeMediaServer.cs` in as `<Compile Include=... Link=...>`; don't copy them.

**Interfaces (Produces, namespace `Matinee.App`):**
```csharp
abstract class PageViewModel : ObservableObject {
  virtual Task OnNavigatedToAsync(CancellationToken ct);   // ct cancelled when the page is left
  [ObservableProperty] string? ErrorMessage; [ObservableProperty] bool IsLoading;
  IAsyncRelayCommand RetryCommand { get; }                 // re-runs OnNavigatedToAsync
}
sealed class Navigator : ObservableObject {
  PageViewModel? Current { get; } bool CanGoBack { get; }
  void Push(PageViewModel page); void GoBack(); void Reset(PageViewModel root);   // Reset clears the stack (rail clicks)
}
sealed class RootViewModel : ObservableObject { ObservableObject Current { get; } void ShowLogin(string? message); void ShowShell(); }
sealed class SessionGuard(RootViewModel root, ISecretStore secrets, AccountStore account) {
  Task RunAsync(Func<Task> action);   // catches AuthExpiredException -> clear token+account, ShowLogin("Your session expired. Sign in again.") once
}
interface IPlaybackLauncher { Task LaunchAsync(PlayRequest request, CancellationToken ct); }
// PendingPlaybackLauncher: shows the non-blocking notice "Playback arrives in the next update." (replaced in plan 3)
sealed class DpapiSecretStore(string dataDirectory) : ISecretStore;   // token.bin, CurrentUser, entropy UTF8("Matinee.v1"); [SupportedOSPlatform("windows")]
static class ViewLocator { static Control Build(object viewModel); }   // a switch over VM types; no reflection
```
**Composition root (`AppServices`):**
- Data dir: `%LOCALAPPDATA%\Matinee`.
- One `HttpClient` for the API (15 s timeout) and one for images (30 s).
- `JellyfinClientInfo(Environment.MachineName, accountStore.DeviceId, assembly version)`.
- The stores, plus the `JellyfinServer` created after login.

**Startup:**
- `Main` builds `AppServices`, reads the account and the token synchronously (both small local files), and shows the shell if both exist, otherwise Login.
- No network call happens before the first frame.
- A token that can't be decrypted (corrupt, another user) counts as signed out.

**Input:** Esc, mouse XButton1 and Alt+Left call `Navigator.GoBack`.

**Theme tokens (Colors.axaml):**

| Token | Value |
|---|---|
| `Bg` | `#0F1115` |
| `Rail` | `#0B0C0F` |
| `Surface` | `#171A20` |
| `SurfaceHover` | `#1F232B` |
| `Stroke` | `#262A33` |
| `Text` | `#ECEEF2` |
| `TextMuted` | `#9AA0AB` |
| `Accent` | `#F0B44C` |
| `OnAccent` | `#111318` |
| `ProgressTrack` | `#3A3F49` |

- **Base theme:** FluentTheme, Dark variant, restyled through these tokens. Corner radius 8 for cards, 6 for controls. No shadows, no ripples.
- **Typography:** the system font, at sizes Display 28 semibold, Title 20 semibold, Body 14, Caption 12 (TextMuted).
- **Icons:** `StreamGeometry` resources: home, movies, shows, folder (other), search, settings, play, back.

- [ ] **Step 1: Create the projects** and wire them into `Matinee.slnx`. Fix the `IsAotCompatible` condition. `dotnet build` should succeed with 0 warnings. Check that `dotnet msbuild tests/Matinee.Core.Tests -getProperty:IsAotCompatible` prints empty.
- [ ] **Step 2: Write failing tests:**
  - `NavigatorPushBackReset`
  - `LeavingPageCancelsItsToken`
  - `SessionGuardClearsTokenAndShowsLogin`
  - `ConcurrentAuthExpiredNavigatesToLoginOnce` (Review Focus 2: ten `RunAsync` calls that all throw `AuthExpiredException` → `ShowLogin` called once)
  - `DpapiRoundTrip`
  - `DpapiCorruptFileReadsAsNull`
  - `DpapiFileIsNotPlaintext` (the token bytes don't appear in `token.bin`)
  - headless `StartupWithoutAccountShowsLogin`
  - headless `StartupWithSavedSessionDoesNotTouchNetwork` (Review Focus 1: a stub handler that fails the test on any request before the first frame; the shell is visible)
- [ ] **Step 3: Run** `dotnet test tests/Matinee.App.Tests`. Expected: FAIL.
- [ ] **Step 4: Implement** the types above, the theme, and `MainWindow`. The window hosts `RootViewModel.Current` through `ViewLocator`. The shell view is a placeholder until Task 8.
- [ ] **Step 5: Run** `dotnet test Matinee.slnx`. Expected: PASS. Also run `dotnet run --project src/Matinee.App`: it opens on the Login placeholder.
- [ ] **Step 6: Commit** `feat(app): avalonia shell, theme, navigation, session guard, dpapi token store`

---

### Task 6: Login

**Files:**
- Create: `src/Matinee.App/Features/Login/LoginViewModel.cs`, `LoginView.axaml(.cs)`
- Test: `tests/Matinee.App.Tests/LoginViewModelTests.cs`

**Interfaces:**
- **Consumes:** `ServerProbe`, `JellyfinAuthenticator`, `PublicServerInfo`, `ProbeFailure`, `QuickConnectUnavailableException` (Task 2); `AccountStore`, `ISecretStore` (Tasks 3, 5); `RootViewModel` (Task 5).
- **Produces:**
  - `sealed partial class LoginViewModel : ObservableObject` with `LoginStep Step` (`Server`, `Credentials`, `QuickConnect`), `ServerAddress`, `Username`, `Password`, `QuickConnectCode`, `ErrorMessage`, `IsBusy`, and the commands `ConnectCommand`, `SignInCommand`, `StartQuickConnectCommand`, `CancelQuickConnectCommand`, `ChangeServerCommand`.
  - A constructor taking a `TimeProvider`, used for polling.
  - An `event Action<JellyfinSession, PublicServerInfo> SignedIn`. `AppServices` handles it: it saves the account and the token, builds the `JellyfinServer`, and calls `ShowShell`.

**Messages (exact copy):**

| Case | Message |
|---|---|
| `InvalidAddress` | "That doesn't look like a server address." |
| `Unreachable` | "Can't reach that server. Check the address and that it's running." |
| `NotJellyfin` | "That address answered, but it isn't a Jellyfin server." |
| `UnsupportedVersion` | the probe's message |
| Wrong password (`AuthExpiredException` from `LoginAsync`) | "Wrong username or password." |
| Quick Connect unavailable | "Quick Connect is turned off on this server." |

**Behaviour:**
- **Quick Connect button:** shown only when `QuickConnectEnabled`.
- **Quick Connect polling:** every 3 s through the `TimeProvider`. It stops on approval (then completes and signs in), on Cancel, and on leaving the page.
- **Pre-filled address:** the last server's address, when an expired session sent the user back.

- [ ] **Step 1: Write failing tests** (fake probe and authenticator via `StubHttpHandler`, `FakeTimeProvider`):
  - `ConnectMovesToCredentialsWithServerName`
  - one test per probe failure checking its message
  - `WrongPasswordShowsMessageAndStoresNothing`
  - `SuccessfulLoginRaisesSignedInOnce`
  - `QuickConnectPollsEveryThreeSecondsUntilApproved`
  - `CancelQuickConnectStopsPolling`
  - `QuickConnectHiddenWhenDisabled`
  - `QuickConnectUnavailableShowsMessage`
  - `BusyPreventsDoubleSubmit`
- [ ] **Step 2: Run** `dotnet test tests/Matinee.App.Tests --filter LoginViewModelTests`. Expected: FAIL.
- [ ] **Step 3: Implement the VM and the view.** The view is a centred 360-DIP-wide card on `Bg`, holding the app name, one step at a time, the primary button in `Accent`, and the error in `TextMuted` above the button. Enter submits.
- [ ] **Step 4: Run.** Expected: PASS. Then sign in to the real server manually and check that `token.bin` and `account.json` appear.
- [ ] **Step 5: Commit** `feat(app): login with password and quick connect`

---

### Task 7: Image pipeline

**Files:**
- Create: `src/Matinee.App/Images/ImageSizes.cs`, `DiskImageCache.cs`, `LruCache.cs`, `RemoteImage.cs`
- Test: `tests/Matinee.App.Tests/ImageSizesTests.cs`, `DiskImageCacheTests.cs`, `LruCacheTests.cs`

**Interfaces (Produces):**
```csharp
static class ImageSizes { static int Bucket(double logicalWidth, double renderScaling); }   // smallest of 160,240,320,480,640,960,1280,1920 >= px, else 1920
sealed class DiskImageCache(string directory, HttpClient http, long capacityBytes = 500L * 1024 * 1024, int maxConcurrent = 4) {
  Task<string?> GetFileAsync(Uri uri, string key, CancellationToken ct);   // path of the cached file, null on 404/failure
}
sealed class LruCache<TKey, TValue>(long budget, Func<TValue, long> cost) where TKey : notnull {
  bool TryGet(TKey key, out TValue value); void Add(TKey key, TValue value);   // evicts least-recently-used beyond budget; disposes IDisposable values
}
// The app uses LruCache<string, Bitmap>(48L * 1024 * 1024, b => b.PixelSize.Width * b.PixelSize.Height * 4L)
static class RemoteImage {   // attached properties for Image controls
  AttachedProperty<ImageRef?> Source; AttachedProperty<double> DecodeWidth;   // logical width the slot is drawn at
}
```
**Rules:**
- **Key:** `{itemId}_{kind}_{tag}_{bucket}`. Tags change when the art changes, so files never need revalidation.
- **`DiskImageCache`:**
  - one download per key at a time (concurrent callers share the same task);
  - a `SemaphoreSlim(maxConcurrent)` around downloads;
  - writes go to `.tmp`, then a move;
  - a hit touches `LastAccessTimeUtc`;
  - after each write, when the total exceeds capacity, the oldest-accessed files are evicted down to 90 %;
  - cancelling the caller cancels the download only when no other caller is still waiting.
- **`RemoteImage`:**
  - On a change of `Source` or of the control's `DecodeWidth`, cancel the previous load.
  - Check the bitmap `LruCache` first; on a miss, call `DiskImageCache` off the UI thread, then `Bitmap.DecodeToWidth(stream, bucket)`, then set the bitmap with a 120 ms opacity fade.
  - A null `Source` shows the placeholder: a `Surface` fill with a centred muted kind icon.
- **Locations:** the image directory is `%LOCALAPPDATA%\Matinee\images`. The URI comes from `IMediaServer.GetImageUri(ref, bucket)`.

- [ ] **Step 1: Write failing tests:**
  - `BucketRoundsUpWithScaling`: 150 at 1.25 → 240; 320 at 1.0 → 320; 5000 → 1920.
  - `HitDoesNotDownloadAgain`
  - `ConcurrentRequestsForSameKeyDownloadOnce`
  - `NeverMoreThanFourDownloadsInFlight`: a blocking stub handler, 20 keys, max in flight observed = 4.
  - `NotFoundReturnsNull`
  - `CancelledDownloadLeavesNoPartialFile`
  - `EvictsOldestBeyondCapacity`
  - `LruEvictsLeastRecentlyUsedOverBudget`: plain objects with a cost function.
  - `LruDisposesEvictedValues`
- [ ] **Step 2: Run** with `--filter "ImageSizesTests|DiskImageCacheTests|LruCacheTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(app): resized image download, disk and memory caches`

---

### Task 8: Rail and Home

**Files:**
- Create: `src/Matinee.App/Features/Shell/ShellViewModel.cs`, `ShellView.axaml(.cs)`, `RailItem.cs`
- Create: `src/Matinee.App/Features/Home/HomeViewModel.cs`, `HomeView.axaml(.cs)`, `src/Matinee.App/Features/Cards/MediaCardViewModel.cs`, `LandscapeCard.axaml`, `PosterCard.axaml`
- Create: `src/Matinee.App/Formatting/Labels.cs`
- Test: `tests/Matinee.App.Tests/ShellViewModelTests.cs`, `HomeViewModelTests.cs`, `LabelsTests.cs`

**Interfaces:**
- **Consumes:** `IMediaServer` (plan 1 + Task 1), `Navigator`, `SessionGuard`, `PageViewModel` (Task 5), `PlaybackPlanner` (Task 4), `IPlaybackLauncher` (Task 5).
- **Produces:**
  - **`ShellViewModel`:** `ObservableCollection<RailItem> Rail` (Home, then the libraries in server order, then Search; Settings is pinned at the bottom), `RailItem Selected`, and `Navigator Pages`. Selecting a rail item calls `Pages.Reset(...)`.
  - **`RailItem`:** `(string Label, Geometry Icon, Func<PageViewModel> Create)`. Libraries map to icons: Movies → movies, Shows → shows, Other → folder.
  - **Pages not built yet:** Library → `LibraryViewModel` (Task 9), Search → `SearchViewModel`, Settings → `AccountViewModel` (Task 12). Until a page's task lands, its rail item creates a `PlaceholderPageViewModel` ("Coming soon"), which that task deletes.
  - **`HomeViewModel : PageViewModel`:**
    - `NextUp` and `ContinueWatching` (`ObservableCollection<MediaCardViewModel>`), plus `RecentlyAdded` (`ObservableCollection<HomeRow>` where `HomeRow(string Title, IReadOnlyList<MediaCardViewModel> Items)`, one per library: "Recently added in {Library}").
    - Limits: NextUp 12, Resume 12, Latest 16. All requests start concurrently.
    - Rows with no items are hidden.
  - **`MediaCardViewModel`:** `Item`, `Title`, `Subtitle`, `Progress` (0–1 or null), `Image` (`ImageRef?`), `OpenCommand` (series → series page, season → season page, others → details), and `PlayCommand` (`PlanAsync(item, Resume)` → launcher).
  - **`Labels`:**
    - `NextUp(MediaItem)` → "S2 E5 · 22 min left"
    - `Runtime(TimeSpan?)` → "1 h 42 min" / "22 min"
    - `Position(TimeSpan)` → "18:40" / "1:02:03"
    - `Bitrate(long?)` → "12.4 Mbps" / "850 kbps"
    - Minutes left are rounded up. A missing season or episode number drops the "S.. E.." part; a missing runtime drops the minutes part.

**Layout:**
- **Rail:** 72 DIP wide on `Rail`. Each item is a 48×48 hit area with a 24-DIP icon; the selected item has an `Accent` 3-DIP bar on its left edge and the label in a tooltip.
- **Home rows:** scroll horizontally. Next Up cards are 320×180 with a 3-DIP progress bar (`ProgressTrack`/`Accent`) and the title + label below. Poster cards are 150×225.
- **Cards:** hover lightens to `SurfaceHover` and shows a centred play button on landscape cards.
- **Errors:** every network call runs through `SessionGuard.RunAsync`. `HttpRequestException` and timeouts set `ErrorMessage = "Can't reach {ServerName}."` with Retry.

- [ ] **Step 1: Write failing tests:**
  - `RailBuiltFromLibrariesInOrderWithIcons`
  - `SelectingRailResetsNavigator`
  - `HomeLoadsAllSectionsConcurrently`
  - `EmptyRowsAreHidden`
  - `HomeShowsErrorWithRetryWhenServerUnreachable` (Review Focus 1)
  - `RetryReloads`
  - `PlayFromNextUpResumesAutomatically`: the launcher gets the `StartPosition` = the resume position.
  - `NextUpLabelHandlesMissingNumbersAndRuntime` (Review Focus 4)
  - `LabelsFormatPositionsRuntimesAndBitrates`
  - `AuthExpiredDuringHomeGoesToLogin`
- [ ] **Step 2: Run** with `--filter "ShellViewModelTests|HomeViewModelTests|LabelsTests"`. Expected: FAIL.
- [ ] **Step 3: Implement the VMs, the views and the card templates.**
- [ ] **Step 4: Run.** Expected: PASS. Then a manual run against the real server: the rail shows Movies and Shows, and Home fills.
- [ ] **Step 5: Commit** `feat(app): rail and home`

---

### Task 9: Virtualized library grid

**Files:**
- Create: `src/Matinee.App/Features/Library/PagedItemSource.cs`, `GridRows.cs`, `LibraryViewModel.cs`, `LibraryView.axaml(.cs)`
- Test: `tests/Matinee.App.Tests/PagedItemSourceTests.cs`, `GridRowsTests.cs`, `LibraryViewTests.cs` (headless)

**Interfaces (Produces):**
```csharp
sealed class PagedItemSource(Func<int, int, CancellationToken, Task<PagedResult<MediaItem>>> fetch, int pageSize = 100) {
  int Count { get; }                         // TotalCount after InitializeAsync
  Task InitializeAsync(CancellationToken ct);
  MediaItem? Get(int index);                 // null while its page loads; first access to a page starts its load
  event Action<int, int>? RangeLoaded;       // (start, count)
}
static class GridRows { static int Columns(double availableWidth, double cardWidth, double gap); static IReadOnlyList<GridRow> Build(int count, int columns); }
sealed record GridRow(int Index, int Start, int Count);
sealed partial class LibraryViewModel(MediaLibrary library, ...) : PageViewModel { PagedItemSource Items; ObservableCollection<GridRow> Rows; void OnViewportWidthChanged(double width); }
```
**Rules:**
- **`PagedItemSource`:**
  - at most one in-flight request per page;
  - a failed page is retried on its next access, but no sooner than 2 s later;
  - out-of-range `Get` → null.
- **Grid layout:**
  - Card 150 DIP wide, gap 16, poster 2:3, title below.
  - Columns = `max(1, floor((width + gap) / (card + gap)))`.
  - Rows are rebuilt only when the column count changes.
- **View:** an `ItemsControl` over `Rows` with a `VirtualizingStackPanel`. Each row is a horizontal `StackPanel` of slots bound by index, so an unloaded slot shows the placeholder.
- **Sorting:** by SortName (the server's sort).

- [ ] **Step 1: Write failing tests:**
  - `ColumnsFitWidth` (1280 → 7, 100 → 1)
  - `RowsCoverAllItems` (1234 items, 7 columns → 177 rows, the last holding 2)
  - `FirstAccessLoadsPageOnce`
  - `ConcurrentAccessToSamePageFetchesOnce` (Review Focus 3)
  - `FailedPageRetriesAfterDelay`
  - `OutOfRangeIsNull`
  - headless `GridRealizesOnlyVisibleRows`: 1,000 fake items in a 1280×800 window, fewer than 12 row containers realized, and scrolling to the end realizes the last row.
- [ ] **Step 2: Run** with `--filter "PagedItemSourceTests|GridRowsTests|LibraryViewTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run.** Expected: PASS. Then manually: the Movies grid scrolls without hitches, and Task Manager shows memory steady after a full scroll.
- [ ] **Step 5: Commit** `feat(app): virtualized library grid with paged loading`

---

### Task 10: Series and season pages

**Files:**
- Create: `src/Matinee.App/Features/Series/SeriesViewModel.cs`, `SeriesView.axaml(.cs)`, `SeasonViewModel.cs`, `SeasonView.axaml(.cs)`
- Test: `tests/Matinee.App.Tests/SeriesViewModelTests.cs`

**Interfaces:**
- **Consumes:** `GetItemDetailsAsync`, `GetSeasonsAsync`, `GetEpisodesAsync` (Task 1); `MediaCardViewModel`, `Labels` (Task 8).
- **Produces:**
  - **`SeriesViewModel(MediaItem series, ...)`:** `Details`, `Seasons` (poster cards). The season count drives the subtitle, e.g. "3 seasons".
  - **`SeasonViewModel(MediaItem series, MediaItem season, ...)`:** `Episodes` (landscape cards: "E5 · The Trial", runtime or time left, watched check, progress), and `NextToWatch` (the first unplayed episode, which shows a "Continue" button).

**Behaviour:**
- **Series page:** a backdrop header (with the item's `Backdrop`, a `Bg` gradient at the bottom), the title, year, genres and overview (4 lines, expandable), then a row of season posters.
- **No seasons:** "No episodes yet." instead of the row.
- **Season page episodes:** one `GetEpisodesAsync` call per series, cached in the series VM, then filtered by `SeasonNumber` and ordered by episode number.

- [ ] **Step 1: Write failing tests:**
  - `SeasonsListedWithCount`
  - `SeriesWithNoSeasonsShowsEmptyState`
  - `SeasonFiltersAndOrdersEpisodes`
  - `EpisodesFetchedOncePerSeries`
  - `NextToWatchIsFirstUnplayed`
- [ ] **Step 2: Run** with `--filter SeriesViewModelTests`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(app): series and season pages`

---

### Task 11: Movie and episode details

**Files:**
- Create: `src/Matinee.App/Features/Details/DetailsViewModel.cs`, `TrackOption.cs`, `DetailsView.axaml(.cs)`
- Test: `tests/Matinee.App.Tests/DetailsViewModelTests.cs`

**Interfaces:**
- **Consumes:** `GetItemDetailsAsync` (Task 1); `PlaybackPlanner.Plan`, `TrackPreferences.FromPick` (Task 4); `TrackMemoryStore`, `TrackSelector` (plan 1); `SettingsStore` (Task 3); `IPlaybackLauncher` (Task 5).
- **Produces:**
  - **`DetailsViewModel(MediaItem item, ...)`:** `Details`, `AudioOptions` and `SubtitleOptions` (`ObservableCollection<TrackOption>`), `SelectedAudio`, `SelectedSubtitle`, `ResumeLabel` (null when there's no resume position), `BitrateLabel`, and the commands `ResumeCommand`, `StartOverCommand`, `PlayCommand` (shown when there's no resume position).
  - **`TrackOption(string Label, AudioTrack? Audio, SubtitleTrack? Subtitle)`.**

**Behaviour:**
- **Preselection:** comes from `Plan(item, source, Resume).Tracks`.
- **Subtitle options:** "Off" first. Each track's label is its title, plus " (Forced)" or " (External)" when that applies.
- **Changing a picker:**
  - For an episode: `memory.Set(seriesId, FromPick(...))`, then `SaveAsync`, so the next episode of the series uses it.
  - For a movie: nothing is stored; the pick applies only to this play.
- **Resume / Start over:** "Resume from {Position}" and "Start over" both launch with the picked tracks (`request with { Tracks = picked }`).
- **Bitrate:** `Labels.Bitrate(Source.Bitrate)` is the last part of the meta line. It's omitted when the bitrate is null.
- **No media source** (a missing file): the play buttons are disabled, with "This item has no playable file."

- [ ] **Step 1: Write failing tests:**
  - `PreselectsFromSeriesMemory`
  - `MoviePreselectsFromDefaults`
  - `ChangingEpisodeTracksUpdatesSeriesMemory`
  - `ChangingMovieTracksDoesNotTouchMemory`
  - `ResumeLaunchesAtResumePositionWithPickedTracks`
  - `StartOverLaunchesAtZero`
  - `NoResumeShowsPlayOnly`
  - `SubtitleOptionsStartWithOffAndMarkForcedAndExternal`
  - `ItemWithoutSourceDisablesPlay`
- [ ] **Step 2: Run** with `--filter DetailsViewModelTests`. Expected: FAIL.
- [ ] **Step 3: Implement the VM and the view.** The view has a backdrop header like the series page, a meta line ("2018 · 1 h 31 min · PG-13 · 12.4 Mbps"), the overview, two `ComboBox` pickers side by side, and the buttons (the primary one in `Accent`).
- [ ] **Step 4: Run.** Expected: PASS.
- [ ] **Step 5: Commit** `feat(app): details page with track pickers and resume`

---

### Task 12: Search, and the account page with sign-out

**Files:**
- Create: `src/Matinee.App/Features/Search/SearchViewModel.cs`, `SearchView.axaml(.cs)`, `src/Matinee.App/Features/Settings/AccountViewModel.cs`, `AccountView.axaml(.cs)`
- Test: `tests/Matinee.App.Tests/SearchViewModelTests.cs`, `AccountViewModelTests.cs`

**Interfaces:**
- **Consumes:** `SearchAsync` (Task 1), `JellyfinAuthenticator.LogoutAsync` (Task 2), the stores (Tasks 3, 5), `RootViewModel` (Task 5), `MediaCardViewModel` (Task 8).
- **Produces:**
  - **`SearchViewModel(TimeProvider time, ...)`:** `Query`, `Results` (poster cards for movies and series, landscape cards for episodes, grouped as "Movies", "Shows", "Episodes"), `IsSearching`, `NoResults`.
  - **`AccountViewModel`:** `ServerName`, `UserName`, `ServerAddress`, `SignOutCommand`.

**Behaviour:**
- **Search:**
  - starts 300 ms after the last keystroke (through the `TimeProvider`), and cancels the previous search;
  - needs a trimmed query of 2 characters or more;
  - limit 40;
  - Ctrl+F anywhere in the shell selects the Search rail item and focuses the box.
- **Sign out:** `LogoutAsync` (best effort), delete the token and the account, `ShowLogin(null)`. The device id is kept.
- **Settings page:** shows only the account section in this plan. Plan 4 adds the rest.

- [ ] **Step 1: Write failing tests:**
  - `SearchWaits300msAfterLastKeystroke`
  - `NewKeystrokeCancelsPendingSearch`
  - `ShortQueryDoesNotSearch`
  - `ResultsGroupedByKind`
  - `NoResultsFlag`
  - `SignOutRevokesClearsAndShowsLogin`
  - `SignOutStillSignsOutWhenServerUnreachable`
- [ ] **Step 2: Run** with `--filter "SearchViewModelTests|AccountViewModelTests"`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test Matinee.slnx`. Expected: all PASS, 0 warnings. Then a manual pass on the real server: sign in (password, then Quick Connect), browse every screen, search, sign out, sign in again.
- [ ] **Step 5: Commit** `feat(app): search and account sign-out`
