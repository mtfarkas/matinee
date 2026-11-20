# Self-updater Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Installed copies of Matinee offer each new release in a banner, and one click verifies, installs and restarts
into it, through a separate Native AOT updater that also serves as the setup exe and the uninstaller.

**Architecture:** A new AOT-compatible library, `src/Matinee.Update`, holds everything that isn't Windows UI: manifest
verification, versions, update sources, the install-folder rules, staging and the folder swap, the hand-off arguments
and the setup bundle format. It's referenced by the app, by the new `src/Matinee.Updater` exe and by the build tool.
The updater's modes are orchestration over small host interfaces (UI, processes, elevation, shell integration), with a
Windows host behind them, so the logic is tested on Linux with fakes. The app adds an update service, a banner on the
root view model and a "Check for updates" button.

**Tech Stack:** .NET 10, C#, Native AOT (updater), Avalonia + CommunityToolkit.Mvvm (app), xunit, Win32 task dialog
and source-generated COM (`[GeneratedComInterface]`) for the updater's UI and shortcuts.

**Spec:** `docs/superpowers/specs/2026-11-20-self-updater-design.md`

## Global Constraints

- Windows only for now: platform id `win-x64`. Everything under `src/` is AOT-compatible (`Directory.Build.props`);
  warnings are errors, so Windows-only APIs carry `[SupportedOSPlatform("windows")]` and are reached only behind
  `OperatingSystem.IsWindows()`.
- No new third-party dependency. Only the BCL and what the repo already uses.
- The only trusted key is `build/release-signing.pub.pem`, embedded at build time. Signatures are ECDSA P-256 over
  SHA-256, DER (`DSASignatureFormat.Rfc3279DerSequence`), as `ReleaseAssets.Verify` checks them.
- `release.json` schema 1 is unchanged: `schema`, `version`, `tag`, `packages.<platform>.{file,size,sha256}`.
- Default update source: `https://github.com/mtfarkas/matinee/releases/latest/download/`. Override:
  environment variable `MATINEE_UPDATE_SOURCE` (an `http(s)` base URL or a local folder path).
- Data directory: `%LOCALAPPDATA%\Matinee`. Staged downloads: `<data>\updates\<version>\`.
- Default install folder: `%LOCALAPPDATA%\Programs\Matinee`. Installed-apps key:
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Matinee`.
- File list in every package: `matinee-files.txt`. Package zip has a top-level `Matinee/` folder.
- Setup exe name: `Matinee-<version>-<platform>-setup.exe`. Updater exe name: `Matinee.Updater.exe`.
- Timings: first check 10 s after services start, then every 24 h; wait for Matinee to exit 30 s; rename retries
  10 × 500 ms; the progress dialog appears after 500 ms; "started" = the new `Matinee.exe` still running, or exited
  with code 0, 5 s after launch.
- Matinee is never started elevated by our code. Setup and uninstall refuse to run elevated.
- Copy (exact):
  - Banner: `Matinee {v} is available.` · `Downloading Matinee {v}… {n}%` ·
    `Matinee {v} is available. Extract Matinee from the zip to update it.` ·
    `Matinee {v} is available. Move Matinee into a folder of its own to update it.` ·
    `Couldn't download the update.` · `The update didn't pass its check.`
  - Buttons: `Update now`, `Update now (needs admin)`, `Later`, `Cancel`, `Retry`.
  - About: `Check for updates`; results `Matinee is up to date ({v}).` / `Couldn't check for updates.`
  - Updater: `Close the other Matinee windows to finish updating.` ·
    `Run setup normally. It asks for admin rights itself if the folder needs them.` · `Pick an empty folder.`
- Windows-only behaviour (task dialog, UAC, registry, shortcuts, the real swap on NTFS) is checked by hand; those checks
  go in `docs/superpowers/notes/2026-11-20-self-updater-deferred.md` (Task 12), per `CLAUDE.md`.
- CI: new test projects run in the Linux `portable` job. No new Windows jobs.

## Review Focus

1. **A download cut off part-way (network drop, disk full, Cancel)**: the partial file is deleted and never handed to
   the updater, and the banner goes to Failed with Retry. Test in Task 10.
2. **A newer release with no `win-x64` package**: no banner, and a manual check says up to date with the running
   version. Test in Task 2.
3. **Leftovers from a crashed earlier run** (`Matinee.new-0.7.0` or `Matinee.old-0.6.1` already next to the install
   folder): staging and the swap delete or step around them, and don't fail. Test in Task 4.
4. **An install folder not named `Matinee`, or with spaces and non-ASCII characters** (`D:\Apps\Zoë's Matinee`): the
   swap keeps the folder's own name, and the hand-off arguments round-trip it exactly. Tests in Tasks 4 and 5.
5. **"Update now" clicked while a check or download is already running, or in two windows**: one download, one
   hand-off. Tests in Task 10 (service) and Task 7 (updater waits for every `Matinee.exe` in the folder).

---

### Task 1: `Matinee.Update` library — manifest, signature, versions

**Files:**
- Create: `src/Matinee.Update/Matinee.Update.csproj`, `src/Matinee.Update/ReleaseManifest.cs`,
  `src/Matinee.Update/ManifestVerifier.cs`, `src/Matinee.Update/AppVersion.cs`, `src/Matinee.Update/TrustedKey.cs`
- Create: `tests/Matinee.Update.Tests/Matinee.Update.Tests.csproj`, `tests/Matinee.Update.Tests/ManifestVerifierTests.cs`,
  `tests/Matinee.Update.Tests/AppVersionTests.cs`
- Modify: `Matinee.slnx` (both projects), `.github/workflows/ci.yml` (`portable` loop: `Core Jellyfin Build Update`)

**Interfaces:**
- Produces:
  - `public sealed record ManifestPackage(string File, long Size, string Sha256);`
  - `public sealed record ReleaseManifest(AppVersion Version, string Tag, IReadOnlyDictionary<string, ManifestPackage> Packages)`
    with `public static ReleaseManifest Parse(ReadOnlySpan<byte> json)` (throws `UpdateCheckException` on bad JSON,
    `schema != 1`, a bad version or a package with a missing field).
  - `public sealed class UpdateCheckException(string message) : Exception(message);`
  - `public static class ManifestVerifier { public static ReleaseManifest VerifyAndParse(byte[] json, byte[] signature, string publicKeyPem); }`
    — verifies first, parses second; a bad signature throws `UpdateCheckException("signature")`.
  - `public readonly record struct AppVersion(int Major, int Minor, int Patch) : IComparable<AppVersion>` with
    `static bool TryParse(string? text, out AppVersion v)` (accepts `1.2.3` and `1.2.3+anything`; rejects prereleases
    like `1.2.3-beta`, which this project doesn't publish) and `ToString()` → `1.2.3`.
  - `public static class TrustedKey { public static string Pem { get; } }` — the embedded `build/release-signing.pub.pem`
    (`<EmbeddedResource Include="../../build/release-signing.pub.pem" LogicalName="release-signing.pub.pem" />`).

- [ ] **Step 1: Write the failing tests.** Each test makes its own P-256 key, as `ReleaseAssetsTests` does.
  - `VerifiesAndParsesASignedManifest`: sign a schema-1 manifest with version `0.7.0` and a `win-x64` package →
    `Version == new AppVersion(0,7,0)`, `Packages["win-x64"].Sha256` matches.
  - `RejectsATamperedManifest`: flip one byte after signing → throws `UpdateCheckException`.
  - `RejectsASignatureFromAnotherKey`, `RejectsSchema2`, `RejectsAPackageWithoutSha256`.
  - `TrustedKeyIsTheCommittedPublicKey`: `TrustedKey.Pem` equals `File.ReadAllText("<repo>/build/release-signing.pub.pem")`
    after normalising line endings.
  - `AppVersion`: `0.10.0 > 0.9.9`, `1.0.0 > 0.99.99`, `TryParse("0.6.0+ff7f801")` → `0.6.0`, `TryParse("1.2")`,
    `TryParse("1.2.3-beta")` and `TryParse(null)` → false.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.Update.Tests` — expected: build fails (types missing).
- [ ] **Step 3: Implement** the types above. Parse with `Utf8JsonReader`/`JsonDocument` (no reflection serializer, for
  AOT). The test project mirrors `Matinee.Build.Tests.csproj` (xunit 2.9.3, `<Using Include="Xunit" />`).
- [ ] **Step 4: Run** `dotnet test tests/Matinee.Update.Tests` — expected: all pass.
- [ ] **Step 5: Commit** `feat(update): a library that verifies the signed release manifest`

### Task 2: Update sources and the check

**Files:**
- Create: `src/Matinee.Update/UpdateSource.cs`, `src/Matinee.Update/UpdateChecker.cs`
- Test: `tests/Matinee.Update.Tests/UpdateSourceTests.cs`, `tests/Matinee.Update.Tests/UpdateCheckerTests.cs`

**Interfaces:**
- Consumes: Task 1.
- Produces:
  - `public interface IUpdateSource { Task<byte[]> ReadAsync(string name, long maxBytes, CancellationToken ct);
    Task DownloadAsync(string name, string destination, long expectedSize, IProgress<double>? progress, CancellationToken ct); }`
    `DownloadAsync` writes to `destination + ".part"`, aborts with `UpdateCheckException("size")` once more than
    `expectedSize` bytes arrive, deletes the `.part` on any failure or cancellation, and renames it on success.
  - `public sealed class HttpUpdateSource(HttpClient http, Uri baseUri) : IUpdateSource`,
    `public sealed class FolderUpdateSource(string folder) : IUpdateSource`.
  - `public static class UpdateSources { public static readonly Uri Default; public static IUpdateSource Resolve(string? overrideValue, HttpClient http); }`
    — null/empty → default; `http://` or `https://` → HTTP (a trailing `/` is added); anything else → folder.
  - `public abstract record CheckResult { sealed record UpToDate(AppVersion Latest); sealed record Available(ReleaseManifest Manifest, ManifestPackage Package, byte[] ManifestBytes, byte[] Signature); sealed record Failed(string Reason); }`
  - `public sealed class UpdateChecker(IUpdateSource source, string publicKeyPem) { Task<CheckResult> CheckAsync(AppVersion current, string platform, CancellationToken ct); }`
    reads `release.json` (max 64 KiB) and `release.json.sig` (max 1 KiB).

- [ ] **Step 1: Write the failing tests** (folder source over a temp dir; HTTP source over a stub `HttpMessageHandler`).
  - `NewerVersionWithPackageIsAvailable`; `SameVersionIsUpToDate`; `OlderVersionIsUpToDate` (never offers a downgrade).
  - `NewerVersionWithoutThisPlatformIsUpToDate` → `UpToDate(current)` (Review Focus 2).
  - `MissingManifestFails` (404 / no file) → `Failed`; `BadSignatureFails` → `Failed`, never `UpToDate`.
  - `DownloadOverExpectedSizeAbortsAndLeavesNoFile`; `CancelledDownloadLeavesNoFile`; `DownloadReportsProgressUpTo1`.
  - `ResolvePicksHttpForUrlsAndFolderOtherwise`; `ResolveDefaultsToGithubLatestDownload`.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.Update.Tests` — expected: the new tests fail to compile.
- [ ] **Step 3: Implement.** HTTP uses `HttpCompletionOption.ResponseHeadersRead` and streams with a byte counter.
- [ ] **Step 4: Run** the tests — expected: pass.
- [ ] **Step 5: Commit** `feat(update): update sources and the update check`

### Task 3: Install folder rules

**Files:**
- Create: `src/Matinee.Update/InstallFolder.cs`, `src/Matinee.Update/FileList.cs`
- Test: `tests/Matinee.Update.Tests/InstallFolderTests.cs`

**Interfaces:**
- Produces:
  - `matinee-files.txt` format: first line `version=<x.y.z>`, then one relative path per line, `/`-separated, sorted
    ordinal, not listing itself. `public sealed record FileList(AppVersion Version, IReadOnlyList<string> Files)` with
    `static FileList Read(string path)`, `static FileList Build(string folder, AppVersion version)`, `void Write(string path)`.
    `public const string FileList.Name = "matinee-files.txt";`
  - `public enum FolderKind { Matinee, Mixed, NotMatinee, Missing }` — `Matinee`: `Matinee.exe` + a readable file list
    + every file in the folder (recursively) is listed or is the list itself; `Mixed`: has both but extra files;
    `NotMatinee`: no list (0.6.0 and earlier) or no exe; `Missing`: folder doesn't exist.
  - `public static class InstallFolder`:
    `FolderKind Inspect(string folder)`, `FileList? ReadList(string folder)`,
    `bool IsWritable(string folder)` (create and delete a probe file in the folder **and** in its parent; false on
    `UnauthorizedAccessException`/`IOException`),
    `bool IsUnderTemp(string folder, string tempPath)` (full-path prefix, case-insensitive on Windows),
    `bool IsEmptyOrMissing(string folder)`.

- [ ] **Step 1: Write the failing tests:** `CleanFolderIsMatinee`; `ExtraFileMakesItMixed` (a `notes.txt` in the folder,
  and a file in a subfolder); `NoListIsNotMatinee`; `MissingFolderIsMissing`; `FileListRoundTrips` (`Build` → `Write` →
  `Read`, version kept, paths `/`-separated and sorted); `IsUnderTempMatchesSubfoldersOnly` (`C:\Temp\x` under
  `C:\Temp\`, `C:\Temporary` not); `ReadOnlyFolderIsNotWritable` (Unix: `chmod 0555` the parent; skip on Windows).
- [ ] **Step 2: Run** the tests — expected: compile failure.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the tests — expected: pass.
- [ ] **Step 5: Commit** `feat(update): the rules for what counts as a Matinee folder`

### Task 4: Staging, the folder swap and rollback

**Files:**
- Create: `src/Matinee.Update/Staging.cs`, `src/Matinee.Update/FolderSwap.cs`
- Test: `tests/Matinee.Update.Tests/StagingTests.cs`, `tests/Matinee.Update.Tests/FolderSwapTests.cs`

**Interfaces:**
- Consumes: Task 1 (`ManifestPackage`, `AppVersion`), Task 3 (`FileList`, `InstallFolder`).
- Produces:
  - `public static class PackageCheck { static void Verify(string zipPath, ManifestPackage expected); }` — size then
    SHA-256; throws `UpdateCheckException("package")`.
  - `public static class Staging { static string Extract(string zipPath, string installFolder, AppVersion version); }`
    — deletes any existing `<parent>\<name>.new-<version>`, extracts the zip's `Matinee/` folder contents into it
    (entries outside `Matinee/` or with `..` are rejected: `UpdateCheckException("package")`), and requires
    `Matinee.exe` and a file list whose version equals `version`. Returns the staging path.
  - `public sealed record SwapResult(string OldFolder);`
    `public static class FolderSwap`:
    `SwapResult Swap(string installFolder, string stagingFolder, AppVersion oldVersion, Action<TimeSpan>? sleep = null)`
    — renames install → `<parent>\<name>.old-<oldVersion>` (if that exists, `.old-<oldVersion>-2`, `-3`, …), then
    staging → install; each rename retried 10 × 500 ms (`sleep` is injectable for tests); if the second rename fails,
    renames the old folder back and rethrows.
    `void Rollback(string installFolder, SwapResult swap)` — moves the failed new folder aside and the old one back.
    `void DeleteLeftovers(string installFolder)` — deletes `<name>.old-*` and `<name>.new-*` siblings, best effort.
    For a fresh install (`installFolder` missing, or empty — an empty folder is deleted first), `Swap` just renames
    staging into place (`OldFolder` = "").

- [ ] **Step 1: Write the failing tests:**
  - `VerifyRejectsWrongSizeAndWrongHash`.
  - `ExtractStripsTheTopLevelFolder`; `ExtractRejectsZipSlip` (an entry `Matinee/../evil.txt`);
    `ExtractRejectsAPackageOfAnotherVersion`; `ExtractReplacesAStaleStagingFolder` (Review Focus 3).
  - `SwapKeepsTheFolderName`: install folder `Zoë's Matinee` with a space and `ë` → after swap it holds the new files and
    `Zoë's Matinee.old-0.6.1` holds the old (Review Focus 4).
  - `SwapStepsAroundAnExistingOldFolder` → `.old-0.6.1-2` (Review Focus 3).
  - `SwapRestoresTheOldFolderWhenTheSecondRenameFails` (make the staging path vanish before the call).
  - `RollbackPutsTheOldVersionBack`; `FreshInstallMovesStagingIntoPlace`; `DeleteLeftoversRemovesOldAndNewSiblingsOnly`.
- [ ] **Step 2: Run** — expected: compile failure.
- [ ] **Step 3: Implement** with `Directory.Move`.
- [ ] **Step 4: Run** — expected: pass.
- [ ] **Step 5: Commit** `feat(update): staging, the folder swap and rollback`

### Task 5: Hand-off arguments and the setup bundle

**Files:**
- Create: `src/Matinee.Update/UpdaterArgs.cs`, `src/Matinee.Update/SetupBundle.cs`
- Test: `tests/Matinee.Update.Tests/UpdaterArgsTests.cs`, `tests/Matinee.Update.Tests/SetupBundleTests.cs`

**Interfaces:**
- Produces:
  - `public enum UpdaterMode { Update, Swap, Rollback, RemoveFiles, Uninstall, Setup }` — `Swap`, `Rollback` and
    `RemoveFiles` are the elevated helper steps.
  - `public sealed record UpdaterArgs(UpdaterMode Mode, string? Install = null, string? Package = null, string? Manifest = null, string? Signature = null, int? Pid = null, string? OldFolder = null, string? ResultFile = null)`
    with `IReadOnlyList<string> ToArgs()` (for `ProcessStartInfo.ArgumentList`: `update --install <dir> --package …`)
    and `static UpdaterArgs Parse(IReadOnlyList<string> args)`; empty args → `Setup`. Unknown options throw
    `ArgumentException`. Each mode's required options are checked in `Parse`.
  - `SetupBundle` layout: `[updater exe][zip][release.json][release.json.sig][trailer]`; trailer = zip length,
    manifest length, signature length (3 × little-endian `long`) + 8-byte magic `MTNSETUP`.
    `static void Write(string updaterExe, string zip, byte[] manifest, byte[] signature, string output)`;
    `static SetupPayload? TryRead(string exePath)` with
    `public sealed record SetupPayload(byte[] Manifest, byte[] Signature, long ZipOffset, long ZipLength)` and
    `void SetupPayload.ExtractZip(string exePath, string destination)`.

- [ ] **Step 1: Write the failing tests:** `ArgsRoundTripWithSpacesAndNonAscii` (install `C:\Users\Zoë Smith\Apps\My Matinee`,
  pid 4242; Review Focus 4); `EmptyArgsMeanSetup`; `UpdateWithoutPidIsRejected`; `UnknownOptionIsRejected`;
  `BundleRoundTrips` (write over a fake exe and zip → `TryRead` returns the manifest, signature and the exact zip bytes);
  `PlainExeHasNoPayload`; `TruncatedTrailerHasNoPayload`.
- [ ] **Step 2: Run** — compile failure.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** — pass.
- [ ] **Step 5: Commit** `feat(update): updater arguments and the setup bundle format`

### Task 6: Updater project and the update, swap and rollback modes

**Files:**
- Create: `src/Matinee.Updater/Matinee.Updater.csproj` (`OutputType` `WinExe`, `PublishAot` true,
  `InvariantGlobalization` true, `ApplicationManifest` `app.manifest`, `AssemblyName` `Matinee.Updater`,
  references `Matinee.Update`), `src/Matinee.Updater/app.manifest` (Common Controls 6.0 dependency — the task dialog
  needs it — `asInvoker`, per-monitor-v2 DPI aware), `src/Matinee.Updater/Program.cs`,
  `src/Matinee.Updater/Host.cs`, `src/Matinee.Updater/UpdateFlow.cs`
- Create: `tests/Matinee.Updater.Tests/Matinee.Updater.Tests.csproj`, `tests/Matinee.Updater.Tests/FakeHost.cs`,
  `tests/Matinee.Updater.Tests/UpdateFlowTests.cs`
- Modify: `Matinee.slnx`, `.github/workflows/ci.yml` (`portable`: add `Updater`)

**Interfaces:**
- Consumes: Tasks 1–5.
- Produces (`Host.cs`, the platform seam):
  - `public interface IUpdaterUi { IProgressWindow Progress(string title, string text); void Error(string title, string text); bool AskRetry(string title, string text); InstallChoice? AskInstall(InstallPrompt prompt); bool Done(string title, string text, string openLabel); bool? AskUninstall(); }`
    `public interface IProgressWindow : IDisposable { void Report(double fraction); }` (the Windows one only appears
    after 500 ms).
  - `public interface IProcesses { bool WaitForExit(int pid, TimeSpan timeout); IReadOnlyList<int> RunningFrom(string folder, string exeName); LaunchOutcome StartAndWatch(string exe, TimeSpan watch); }`
    `public enum LaunchOutcome { Started, Failed }`
  - `public interface IElevation { bool IsElevated { get; } int? RunElevated(UpdaterArgs args); }` — null = UAC declined.
  - `public interface IShellIntegration { RegisteredInstall? FindRegistered(); void Register(string folder, AppVersion version, long sizeBytes, bool desktopShortcut); void UpdateVersion(string folder, AppVersion version); void Unregister(); }`
    `public sealed record RegisteredInstall(string Folder, AppVersion? Version);`
  - `public sealed record UpdaterHost(IUpdaterUi Ui, IProcesses Processes, IElevation Elevation, IShellIntegration Shell, string TempPath, string SelfPath, string DataDirectory, string PublicKeyPem);`
  - `public static class UpdateFlow { int RunUpdate(UpdaterArgs a, UpdaterHost h); int RunSwap(UpdaterArgs a, UpdaterHost h); int RunRollback(UpdaterArgs a, UpdaterHost h); }`
    Exit codes: 0 done, 1 failed (previous version in place), 2 cancelled. `RunSwap` writes the `SwapResult.OldFolder`
    to `a.ResultFile` for the outer updater.
- `RunUpdate` does spec "Update mode" steps 1–7:
  1. `WaitForExit(pid, 30 s)`, then `RunningFrom(install, "Matinee.exe")` must be empty; otherwise `AskRetry` with
     `Close the other Matinee windows to finish updating.` (Cancel → exit 2, nothing changed).
  2. `ManifestVerifier.VerifyAndParse` with `h.PublicKeyPem`; `PackageCheck.Verify`; the folder must be either
     `InstallFolder.Inspect == Matinee` with a `FileList` version older than the manifest's, or empty/missing (setup's
     fresh install, which uses the same swap path). Any failure → `Error`, exit 1. This check is a shared helper used
     by `RunUpdate`, `RunSwap` and `SetupFlow`.
  3. If `InstallFolder.IsWritable(install)`: `Staging.Extract` + `FolderSwap.Swap` in-process. Otherwise
     `Elevation.RunElevated(args with Mode = Swap, ResultFile = <temp>)`: null → `Error("…wasn't installed…")`,
     relaunch the current Matinee, exit 2; non-zero → exit 1 after relaunching the current one.
  4. `StartAndWatch(<install>\Matinee.exe, 5 s)`: `Failed` → `Rollback` (in-process, or elevated `Rollback` mode),
     start the old version, `Error`, exit 1.
  5. Success → (writable only) `FolderSwap.DeleteLeftovers`; delete `<data>\updates\`; `Shell.UpdateVersion` when the
     registered folder equals `install` (ordinal-ignore-case, full paths); exit 0.
- `RunSwap` refuses unless `IsElevated`, verifies again on its own (step 2), deletes leftovers, then extracts and swaps.
- `Program.Main`: parse args; on Windows build the Windows host (Task 8); non-Windows → print "Windows only", exit 1.

- [ ] **Step 1: Write the failing tests** over `FakeHost` (records calls; folders are real temp dirs, packages are real
  zips signed by a test key):
  - `UpdatesAWritableFolderAndRelaunches` — new files in place, `StartAndWatch` called on the new exe, exit 0, leftovers gone.
  - `WaitsForEveryMatineeInTheFolder` — `RunningFrom` returns one pid, then empty after `AskRetry` → proceeds (Review Focus 5).
  - `OtherWindowsAndCancelChangesNothing` → exit 2, folder untouched.
  - `RefusesATamperedPackage`, `RefusesAnOlderSignedManifest` (replay → downgrade), `RefusesAMixedFolder` → exit 1, untouched.
  - `UnwritableFolderGoesThroughElevatedSwap` — `RunElevated` gets `Mode == Swap` and the same paths.
  - `DeclinedUacRelaunchesTheCurrentVersion` → exit 2.
  - `FailedStartRollsBack` — `StartAndWatch` returns `Failed` once → old files back, old exe started, exit 1.
  - `SwapModeRefusesWhenNotElevated`.
  - `UpdatesTheRegisteredVersionOnlyForTheRegisteredFolder`.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.Updater.Tests` — compile failure.
- [ ] **Step 3: Implement** `UpdateFlow`, `Host.cs` and `Program.cs` (Windows host wiring comes in Task 8; until then
  `Program` builds it behind `OperatingSystem.IsWindows()` with a stub that throws).
- [ ] **Step 4: Run** the tests — pass. Run `dotnet build Matinee.slnx -c Release` — no warnings.
- [ ] **Step 5: Commit** `feat(updater): the updater exe with its update, swap and rollback modes`

### Task 7: Setup and uninstall modes

**Files:**
- Create: `src/Matinee.Updater/SetupFlow.cs`, `src/Matinee.Updater/UninstallFlow.cs`
- Test: `tests/Matinee.Updater.Tests/SetupFlowTests.cs`, `tests/Matinee.Updater.Tests/UninstallFlowTests.cs`

**Interfaces:**
- Consumes: Task 6 host types; Task 5 `SetupBundle`; Tasks 3–4.
- Produces:
  - `public sealed record InstallPrompt(AppVersion Version, string DefaultFolder, AppVersion? ExistingVersion, Func<string, bool> NeedsAdmin, Func<string, string?> ValidateFolder);`
    `public sealed record InstallChoice(string Folder, bool DesktopShortcut);`
  - `public static class SetupFlow { int Run(UpdaterHost h, string defaultFolder); }` — reads its payload with
    `SetupBundle.TryRead(h.SelfPath)` (none → `Error("Run Matinee to update it.")`, exit 1).
  - `public static class UninstallFlow { int Run(UpdaterArgs a, UpdaterHost h, string dataDirectory); }`
- Setup rules (spec "Setup mode" and "What counts as a Matinee folder"):
  - `Elevation.IsElevated` → `Error` with `Run setup normally. It asks for admin rights itself if the folder needs them.`, exit 1.
  - Verify the payload's manifest signature and the zip against it before showing anything else.
  - `Shell.FindRegistered()` with an existing folder → prompt with `ExistingVersion`; same or newer → `Done` offering
    Open only. Otherwise default folder `%LOCALAPPDATA%\Programs\Matinee`.
  - `ValidateFolder(folder)` returns null when the folder is empty/missing or `InstallFolder.Inspect == Matinee`,
    else `Pick an empty folder.`; a `Matinee` folder that isn't registered is adopted (updated if older, then registered).
  - Install = write the bundled zip, `release.json` and `.sig` to a temp folder, then the same stage-and-swap path as
    `UpdateFlow` (elevated `Swap` with those paths when `NeedsAdmin`), then `Shell.Register(folder, version, size, desktopShortcut)`, then `Done` → Open starts
    `Matinee.exe` with `StartAndWatch`.
- Uninstall rules: refuse when elevated (same copy); `RunningFrom` non-empty → `AskRetry`; `AskUninstall()` → null =
  cancel, true/false = also remove data; delete every file on the folder's `FileList` (elevated helper when not
  writable: the elevated `RemoveFiles` step with `--install`, which runs only when elevated), then the folder if empty;
  `Shell.Unregister()`; delete `dataDirectory` if asked. When started from inside the install folder, the flow first
  copies itself to `TempPath` and re-runs from there (`SelfPath` under the install folder → copy, start, exit 0).

- [ ] **Step 1: Write the failing tests:** `RefusesWhenElevated`; `FreshInstallRegistersAndOffersOpen`;
  `RegisteredOlderInstallIsUpdatedInPlace`; `RegisteredSameVersionOffersOpenOnly`; `NonEmptyForeignFolderIsRefused`;
  `UnregisteredMatineeFolderIsAdopted`; `TamperedPayloadIsRefusedBeforeAnyPrompt`; `UninstallDeletesOnlyListedFiles`
  (an extra `notes.txt` survives with its folder); `UninstallKeepsDataUnlessAsked`; `UninstallFromInsideTheFolderRelaunchesFromTemp`.
- [ ] **Step 2: Run** — compile failure.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** — pass.
- [ ] **Step 5: Commit** `feat(updater): setup and uninstall modes`

### Task 8: The Windows host

**Files:**
- Create: `src/Matinee.Updater/Windows/TaskDialogUi.cs`, `src/Matinee.Updater/Windows/FolderPicker.cs`,
  `src/Matinee.Updater/Windows/WindowsProcesses.cs`, `src/Matinee.Updater/Windows/WindowsElevation.cs`,
  `src/Matinee.Updater/Windows/WindowsShell.cs`, `src/Matinee.Updater/Windows/Native.cs`
- Modify: `src/Matinee.Updater/Program.cs` (build the real host)

**Interfaces:**
- Consumes: Task 6 interfaces.
- Produces: `[SupportedOSPlatform("windows")]` implementations of `IUpdaterUi`, `IProcesses`, `IElevation`, `IShellIntegration`.
- Decisions:
  - `TaskDialogUi`: `TaskDialogIndirect` (comctl32 v6) via `LibraryImport`. Progress: the work runs on a worker thread;
    the dialog is created after 500 ms on the calling thread with `TDF_SHOW_PROGRESS_BAR` and updated with
    `TDM_SET_PROGRESS_BAR_POS`; closed when work ends. `AskInstall`: main text `Install Matinee {v}` (or
    `Update Matinee {old} to {v}`), content `To: {folder}`, verification checkbox `Add a desktop shortcut`, buttons
    `Change folder…` (re-shows the dialog after the picker), `Install` (with `TDM_SET_BUTTON_ELEVATION_REQUIRED_STATE`
    when `NeedsAdmin(folder)`), `Cancel`. `ValidateFolder` messages show as an error dialog, then the prompt again.
  - `FolderPicker`: `IFileOpenDialog` with `FOS_PICKFOLDERS`, via `[GeneratedComInterface]`.
  - `WindowsProcesses.RunningFrom`: `Process.GetProcessesByName("Matinee")` filtered on `MainModule.FileName` under the
    folder (skip processes that deny access). `StartAndWatch`: `UseShellExecute = false`, then `WaitForExit(5 s)`.
  - `WindowsElevation`: `Environment.IsPrivilegedProcess`; `RunElevated` starts `SelfPath` with `Verb = "runas"`,
    `UseShellExecute = true`, the args from `UpdaterArgs.ToArgs()` quoted for the command line; `Win32Exception` with
    `NativeErrorCode == 1223` → null.
  - `WindowsShell`: HKCU uninstall key values `DisplayName` `Matinee`, `DisplayVersion`, `Publisher` `Matinee`,
    `InstallLocation`, `DisplayIcon` `<folder>\Matinee.exe`, `EstimatedSize` (KB), `UninstallString`
    `"<folder>\Matinee.Updater.exe" uninstall --install "<folder>"`, `NoModify` 1, `NoRepair` 1. Shortcuts through
    `IShellLinkW` + `IPersistFile` (generated COM) at `%APPDATA%\Microsoft\Windows\Start Menu\Programs\Matinee.lnk` and,
    when asked, the user's desktop; `Unregister` deletes both and the key.
- [ ] **Step 1: Implement** the host and wire it in `Program.Main`.
- [ ] **Step 2: Verify** `dotnet publish src/Matinee.Updater -c Release -r win-x64 -o artifacts/updater` on Windows —
  expected: succeeds with no AOT/trim warnings; `Matinee.Updater.exe` is under 10 MB.
- [ ] **Step 3: Verify by hand** on Windows: `artifacts/updater/Matinee.Updater.exe` with no payload shows
  `Run Matinee to update it.` in a native task dialog.
- [ ] **Step 4: Commit** `feat(updater): the Windows host (task dialog, folder picker, UAC, shortcuts, installed-apps entry)`

### Task 9: Packaging and release assets

**Files:**
- Modify: `build/Matinee.Build/Publish.cs`, `build/Matinee.Build/ReleaseAssets.cs`, `build/Matinee.Build/Matinee.Build.csproj`
  (reference `src/Matinee.Update`), `.github/workflows/release-please.yml`
- Create: `build/Matinee.Build/PackageLayout.cs`
- Test: `tests/Matinee.Build.Tests/PackageLayoutTests.cs`, `tests/Matinee.Build.Tests/ReleaseAssetsTests.cs`

**Interfaces:**
- Consumes: Task 3 `FileList`, Task 5 `SetupBundle`.
- Produces:
  - `internal static class PackageLayout { static void WriteFileList(string folder, string version); static void Zip(string folder, string zipPath); }`
    — `Zip` puts every file under a top-level `Matinee/` entry.
  - `Publish.Run`: after the app publish, `dotnet publish src/Matinee.Updater -c Release -r win-x64 -o <artifacts/publish/updater>`
    and copy `Matinee.Updater.exe` into the package folder; check it's there; `PackageLayout.WriteFileList` last (after
    every copy); `PackageLayout.Zip` instead of `ZipFile.CreateFromDirectory`.
  - `ReleaseAssets.Run` (same signature), in order: packages → `release.json` + sig (unchanged) → for each package whose
    zip contains `Matinee/Matinee.Updater.exe`, `SetupBundle.Write` → `Matinee-<v>-<platform>-setup.exe` in `dir` →
    `SHA256SUMS.txt` over the zips **and** the setup exes → sign the sums. A stale `*-setup.exe` of another version in
    `dir` fails the release, like a stray zip.
  - Workflow `release` job: upload `Matinee-*-setup.exe` with the other assets.
- [ ] **Step 1: Write the failing tests:** `ZipHasTopLevelMatineeFolder`; `FileListListsEveryFileButItself`;
  `ReleaseAssetsBuildsASetupExeWhoseBundleVerifies` (a fake package zip with `Matinee/Matinee.Updater.exe` → setup exe
  exists, `SetupBundle.TryRead` gives the same `release.json` bytes, and the signature verifies);
  `SumsListTheSetupExe`; `PackageWithoutUpdaterGetsNoSetupExe`. Update existing `ReleaseAssetsTests` that assert the
  sums content.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.Build.Tests` — new tests fail.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `dotnet test tests/Matinee.Build.Tests` — pass. On Windows run
  `dotnet run --project build/Matinee.Build -- publish --platform win-x64` — expected: the zip has `Matinee/Matinee.exe`,
  `Matinee/Matinee.Updater.exe` and `Matinee/matinee-files.txt` with `version=<csproj version>`.
- [ ] **Step 5: Run** actionlint on the workflow (as the `workflows` CI job does). **Commit**
  `build: ship the updater and a file list in the package; build the setup exe in the release`

### Task 10: App update service and hand-off

**Files:**
- Create: `src/Matinee.App/Updates/UpdateService.cs`, `src/Matinee.App/Updates/UpdaterLauncher.cs`
- Modify: `src/Matinee.App/Matinee.App.csproj` (reference `Matinee.Update`)
- Test: `tests/Matinee.App.Tests/UpdateServiceTests.cs`

**Interfaces:**
- Consumes: Tasks 1–5.
- Produces:
  - `public enum UpdateBlocker { None, NeedsAdmin, RunningFromZip, SharedFolder }`
  - `public sealed record UpdateOffer(AppVersion Version, UpdateBlocker Blocker, CheckResult.Available Check);`
  - `public sealed record StagedUpdate(AppVersion Version, string Package, string Manifest, string Signature);`
  - `public interface IUpdaterLauncher { bool TryLaunch(UpdaterArgs args, string installFolder); }` — the real one takes
    a named mutex `Local\Matinee.Update.<SHA-256 of the lower-cased install folder, 16 hex>`, copies
    `Matinee.Updater.exe` to a new folder under the temp path, starts it with `ArgumentList`, and keeps the mutex until
    the process exits; returns false if the mutex is taken or the copy fails.
  - `public sealed class UpdateService(UpdateChecker checker, IUpdateSource source, AppVersion current, string platform, string installFolder, string dataDirectory, string tempPath, IUpdaterLauncher launcher, TimeProvider time, Action<string, Exception> log)`:
    - `event Action<UpdateOffer>? Offered;` — raised from automatic and manual checks when an update is available.
    - `void Start()` — first check 10 s later, then every 24 h; failures only logged.
    - `Task<CheckResult> CheckNowAsync(CancellationToken ct)` — concurrent calls share one in-flight check.
    - `Task<StagedUpdate> DownloadAsync(UpdateOffer offer, IProgress<double>? progress, CancellationToken ct)` —
      concurrent calls share one download; downloads to `<data>\updates\<v>\<file>`, runs `PackageCheck.Verify`,
      writes `release.json` and `.sig` beside it; on any failure deletes `<data>\updates\<v>\` and throws.
    - `bool HandOff(StagedUpdate staged, int pid)` — `UpdaterArgs(Update, installFolder, …, pid)` through the launcher.
    - `UpdateBlocker` is computed per offer: `IsUnderTemp` → `RunningFromZip`; `Inspect != Matinee` → `SharedFolder`;
      `!IsWritable` → `NeedsAdmin`; else `None`.
- [ ] **Step 1: Write the failing tests** (folder source over a temp dir with a test-key-signed release; a fake launcher;
  `FakeTimeProvider` if the tests already use one, else a manual `TimeProvider`):
  - `StartChecksAfter10SecondsAndEvery24Hours`.
  - `OfferCarriesTheBlocker` — temp-path install → `RunningFromZip`; folder without a file list → `SharedFolder`.
  - `TwoDownloadsAtOnceDownloadOnce` (Review Focus 5); `TwoChecksAtOnceReadTheManifestOnce`.
  - `FailedDownloadLeavesNoStagedFiles` — a source that throws mid-copy; and `TamperedPackageLeavesNoStagedFiles`
    (Review Focus 1).
  - `HandOffPassesTheInstallFolderAndPid`; `HandOffReturnsFalseWhenTheLauncherDoes`.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.App.Tests --filter UpdateService` — compile failure.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** — pass.
- [ ] **Step 5: Commit** `feat(app): an update service that checks, downloads, verifies and hands off`

### Task 11: Banner, About button and wiring

**Files:**
- Create: `src/Matinee.App/Updates/UpdateBannerViewModel.cs`, `src/Matinee.App/Updates/UpdateBanner.axaml(.cs)`
- Modify: `src/Matinee.App/Navigation/RootViewModel.cs`, `src/Matinee.App/MainWindow.axaml`,
  `src/Matinee.App/AppServices.cs`, `src/Matinee.App/App.axaml.cs`, `src/Matinee.App/Features/Shell/ShellContext.cs`,
  `src/Matinee.App/Features/Settings/SettingsViewModel.cs`, `src/Matinee.App/Features/Settings/SettingsView.axaml`
- Test: `tests/Matinee.App.Tests/UpdateBannerViewModelTests.cs`, `tests/Matinee.App.Tests/SettingsViewModelTests.cs`

**Interfaces:**
- Consumes: Task 10.
- Produces:
  - `public enum BannerState { Hidden, Available, Downloading, Blocked, Failed }`
  - `public sealed partial class UpdateBannerViewModel(UpdateService service, Func<bool> isPlaying, Func<Task> flushAndExit, int pid) : ObservableObject`
    with `BannerState State`, `string Text`, `string UpdateLabel`, `bool ShowsShield`, `double Progress`, and commands
    `UpdateNow`, `Later`, `Cancel`, `Retry`; `void PlayerClosed()`.
  - `RootViewModel.Update` (`UpdateBannerViewModel?`, set by `AppServices`); `MainWindow.axaml` shows the banner in row 1
    at the top, visible when `Update.State != Hidden` **and** `Player` is null (in the same style family as `notice`).
  - `ShellContext` gains `UpdateService? Updates = null` (last optional parameter).
  - Settings → About: `Check for updates` button beside `VersionLabel`, with a result line.
- Behaviour:
  - Offer with `Blocker` None/NeedsAdmin → `Available` (`Update now` / `Update now (needs admin)` + shield); RunningFromZip
    and SharedFolder → `Blocked` with their copy and only `Later`.
  - `Later` → `Hidden` for the rest of this run; later offers are ignored.
  - `UpdateNow` → `Downloading` with `Downloading Matinee {v}… {n}%` and `Cancel`; success → if `isPlaying()` wait for
    `PlayerClosed()`, then `HandOff`, then `flushAndExit()` (`SettingsStore.FlushAsync`, then the desktop lifetime's
    `Shutdown()`). Launcher refusal → `Failed`. Download failure → `Failed` with `Couldn't download the update.`;
    `UpdateCheckException("package")` → `The update didn't pass its check.`
  - About button: `UpToDate` → `Matinee is up to date ({v}).`; `Failed` → `Couldn't check for updates.`; `Available` →
    the banner (via `Offered`) and no extra text.
  - `AppServices` builds the service with `UpdateSources.Resolve(Environment.GetEnvironmentVariable("MATINEE_UPDATE_SOURCE"), <new HttpClient, 30 s timeout>)`,
    `TrustedKey.Pem`, the running version (`AppVersion.TryParse` of the informational version), platform `win-x64`,
    install folder `AppContext.BaseDirectory`, `Path.GetTempPath()`, and logs to `ErrorLog` category `update`;
    `Start()` after the root is shown. Tests (`AppEnvironment` built by tests) get no update service unless they pass one.
- [ ] **Step 1: Write the failing tests:** `OfferShowsAvailable`; `NeedsAdminShowsShieldLabel`; `FromZipOffersOnlyLater`;
  `LaterHidesForTheRun`; `DownloadProgressUpdatesText` (`42%`); `CancelReturnsToAvailable`; `FailureShowsRetry`;
  `TamperedPackageShowsCheckFailure`; `WhilePlayingHandOffWaitsForPlayerClosed`; `HandOffThenExits`;
  `AboutCheckReportsUpToDate`; `AboutCheckReportsFailure`.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.App.Tests --filter "UpdateBanner|SettingsViewModel"` — fail.
- [ ] **Step 3: Implement**, including the headless view if the App tests cover views of the same kind.
- [ ] **Step 4: Run** `dotnet test tests/Matinee.App.Tests` — all pass.
- [ ] **Step 5: Commit** `feat(app): the update banner and Check for updates`

### Task 12: README, manual checks and the deferred note

**Files:**
- Modify: `README.md` (install and update section; build section: Native AOT needs Visual Studio's "Desktop
  development with C++" workload for `publish`)
- Create: `docs/superpowers/notes/2026-11-20-self-updater-deferred.md`

- [ ] **Step 1: README.** Replace "To update, replace the folder… There's no auto-update in v1." with: install with
  `Matinee-<v>-win-x64-setup.exe` (any folder; per-user shortcuts and installed-apps entry) or unzip anywhere; updates
  come through the banner; a folder that needs admin asks once per update; copies from 0.6.0 and earlier, or sharing a
  folder with other files, update by hand once. How to test against a local source: `MATINEE_UPDATE_SOURCE`.
- [ ] **Step 2: Deferred note** (status line at the top: what's open). Items, each with what, where and a fix idea:
  - The manual checks, waiting on the owner. How to run them: build two versions (bump `<Version>` locally), run
    `release-assets` into a folder with `RELEASE_SIGNING_KEY` set to the real key, set `MATINEE_UPDATE_SOURCE` to that
    folder, start the older version.
    - Setup to the default folder: shortcut, installed-apps entry, "Open Matinee".
    - Setup run with "Run as administrator" refuses.
    - Setup to `C:\Program Files\Matinee`: one UAC prompt, the app opens unelevated (Task Manager "Elevated" column).
    - Banner → Update now: restarts on the new version, old folder gone.
    - Same in Program Files: shield on the button, one UAC prompt, the app unelevated afterwards.
    - UAC declined: the current version comes back.
    - Two Matinee windows open during an update.
    - Run from inside the zip (Explorer): the extract message.
    - Uninstall from Settings → Apps, with and without removing data.
    - A broken new version (e.g. delete `Matinee.dll` from a staged package and re-sign): rollback to the old one.
  - Any review findings left unfixed.
- [ ] **Step 3: Commit** `docs: installing and updating in the README; self-updater manual checks`
