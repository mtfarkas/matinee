# Inno Setup installer and background updates — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or
> superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Replace the custom `Matinee.Updater` setup/uninstall/swap with an Inno Setup 7 installer, and make in-app
updates download in the background and install through that setup (Restart to update, or on close).

**Architecture:** The release's package job (Windows) compiles `build/installer/Matinee.iss` over the published app
folder into `Matinee-<v>-win-x64-setup.exe`; the release job (Linux) lists it in the signed `release.json` as each
platform's `installer`. The app verifies the manifest as today, downloads the setup into
`%LOCALAPPDATA%\Matinee\updates\<v>\`, checks its hash, and starts it unelevated with Inno's silent switches; setup's
Restart Manager closes Matinee and setup relaunches it as the original user. `Matinee.Updater` and the swap code go.

**Tech Stack:** .NET 10 (`net10.0`), Avalonia 12.1.6, CommunityToolkit.Mvvm, xUnit, Inno Setup 7.1.1 (x64 edition),
GitHub Actions.

**Spec:** `docs/superpowers/specs/2026-11-27-inno-installer-design.md`

## Global Constraints

- Matinee never runs elevated: setup is started **unelevated** (never `runas`); Inno raises its own UAC for all-users;
  every launch of `Matinee.exe` from setup uses `runasoriginaluser`.
- Nothing is started unless it matches the verified manifest: the app re-checks the setup's size and SHA-256 just
  before starting it.
- `release.json` stays `"schema": 1`; `installer` is an added object (`file`, `size`, `sha256`) inside each platform's
  package entry. Older clients must keep parsing it.
- Setup file name: `Matinee-<version>-<platform>-setup.exe`. Zip name unchanged: `Matinee-<version>-<platform>.zip`.
- Windows CI runners only where needed: the Inno compile runs only in the release `package` job; `ci.yml` gets no
  Windows work for it.
- Banner copy (exact): "Matinee {v} is available." · "Downloading Matinee {v}… {n}%" · "Matinee {v} is ready." ·
  "Installing Matinee {v}…" · "Couldn't download the update." · "The update didn't pass its check." ·
  "Couldn't install Matinee {v}." · "The update wasn't installed." · "Matinee is already being updated." Buttons:
  **Download**, **Restart to update** (UAC shield for all-users), **Retry**, **Cancel**, **Later**.
- Setup copy (exact): "Pick an empty folder." (refused folder) · "Also remove your settings and sign-in?" (only-me
  uninstall, default No).
- The banner never shows in the player (unchanged `RootViewModel.ShowsUpdateBanner`).
- Deferred findings and the owner's manual checks go into
  `docs/superpowers/notes/2026-11-27-inno-installer-deferred.md`, committed before the work is reported done
  (CLAUDE.md).

## Review Focus

1. **Setup's Restart Manager close arrives while the player overlay window is open** (two top-level windows each get
   `WM_QUERYENDSESSION`/`WM_ENDSESSION`): Matinee must close exactly once, flushing settings, and must not treat it as a
   user close (no second setup) or as a shutdown. Pinned by Task 7's `SessionSignalTests` and
   `SetupCloseRequestIsHandledOnce`.
2. **The downloaded setup is changed on disk after download** (user-writable folder): starting it must re-verify and
   refuse. Pinned by Task 5's `StartSetupRefusesASetupThatNoLongerMatches`.
3. **`updates\` holds folders the app didn't expect** (a non-version name, a version newer than the offer, a
   half-written download): clean-up touches only versions ≤ the running one; a partial download is re-fetched, never
   started. Pinned by Task 5's `CleanUpRemovesOnlyInstalledVersions` and `AStagedSetupWithTheWrongHashIsFetchedAgain`.
4. **Matinee closes with no verified offer this run** (offline start, check failed): no install on close, whatever is
   on disk. Pinned by Task 5's `InstallOnCloseNeedsThisRunsReadyUpdate`.
5. **A previous attempt failed and the user closes Matinee again**: install on close must not retry silently every
   close; only **Retry** does. Pinned by Task 5's `InstallOnCloseSkipsAnAttemptedUpdate`.

---

### Task 1: `installer` in the release manifest

**Files:**
- Modify: `src/Matinee.Update/ReleaseManifest.cs`
- Modify: `src/Matinee.Update/UpdateChecker.cs`
- Test: `tests/Matinee.Update.Tests/ManifestVerifierTests.cs` (parsing), `tests/Matinee.Update.Tests/UpdateCheckerTests.cs`

**Interfaces:**
- Produces: `public sealed record ManifestPackage(string File, long Size, string Sha256, ManifestPackage? Installer = null);`
  The installer itself is a `ManifestPackage` with `Installer == null`.
- Produces: `UpdateChecker.CheckAsync` returns `CheckResult.Available` only when the platform's package has an
  `Installer`; otherwise `CheckResult.UpToDate(current)`.

- [ ] **Step 1: Write the failing tests**

In `ManifestVerifierTests` (or a new `ReleaseManifestTests.cs` beside it, whichever holds the parse tests):

```csharp
[Fact]
public void ParsesAPackagesInstaller()
{
    var json = """{"schema":1,"version":"0.12.0","tag":"v0.12.0","packages":{"win-x64":{"file":"Matinee-0.12.0-win-x64.zip","size":10,"sha256":"aa","installer":{"file":"Matinee-0.12.0-win-x64-setup.exe","size":12,"sha256":"bb"}}}}"""u8;
    var package = ReleaseManifest.Parse(json).Packages["win-x64"];
    Assert.Equal(new ManifestPackage("Matinee-0.12.0-win-x64-setup.exe", 12, "bb"), package.Installer);
}

[Fact]
public void APackageWithoutAnInstallerStillParses() // schema-1 manifests from before this change
{
    var json = """{"schema":1,"version":"0.11.1","tag":"v0.11.1","packages":{"win-x64":{"file":"a.zip","size":1,"sha256":"aa"}}}"""u8;
    Assert.Null(ReleaseManifest.Parse(json).Packages["win-x64"].Installer);
}

[Theory]
[InlineData("""{"file":"s.exe","size":1}""")]          // no sha256
[InlineData("""{"file":"s.exe","sha256":"bb"}""")]     // no size
[InlineData("\"s.exe\"")]                              // not an object
public void AMalformedInstallerIsRefused(string installer)
{
    var json = Encoding.UTF8.GetBytes($$"""{"schema":1,"version":"0.12.0","tag":"v0.12.0","packages":{"win-x64":{"file":"a.zip","size":1,"sha256":"aa","installer":{{installer}}}}}""");
    Assert.Throws<UpdateCheckException>(() => ReleaseManifest.Parse(json));
}
```

In `UpdateCheckerTests`: `AReleaseWithoutAnInstallerIsNotOffered` — a newer signed manifest whose package has no
`installer` gives `CheckResult.UpToDate` with `Latest == current`. Update the existing "available" test's manifest to
include an `installer` so it still expects `Available`.

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test tests/Matinee.Update.Tests --filter "FullyQualifiedName~ReleaseManifest|FullyQualifiedName~ManifestVerifier|FullyQualifiedName~UpdateChecker"`
Expected: FAIL (no `Installer` property).

- [ ] **Step 3: Implement**

`ReleaseManifest.Parse`: read an optional `installer` property per package with the same field rules as the package
(a present-but-malformed one throws `UpdateCheckException($"package {name} has a malformed installer")`). Factor the
file/size/sha256 read into one private helper used for both. `UpdateChecker.CheckAsync`: add `|| package.Installer is
null` to the up-to-date condition.

- [ ] **Step 4: Run the Update tests**

Run: `dotnet test tests/Matinee.Update.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add src/Matinee.Update tests/Matinee.Update.Tests
git commit -m "feat(update): release manifest lists each package's installer"
```

---

### Task 2: Release assets list the setup exes built by the package job

**Files:**
- Modify: `build/Matinee.Build/ReleaseAssets.cs`
- Modify: `build/Matinee.Build/Program.cs` (usage text only)
- Test: `tests/Matinee.Build.Tests/ReleaseAssetsTests.cs`

**Interfaces:**
- Consumes: Task 1's manifest shape (written here, parsed by `ReleaseManifest.Parse` in the tests).
- Produces: `release-assets --dir DIR --version V` now expects, beside every `Matinee-V-<platform>.zip` whose platform
  starts with `win-`, a `Matinee-V-<platform>-setup.exe`, and writes it into the manifest as `installer` and into
  `SHA256SUMS.txt`. It no longer builds setup exes and no longer reads anything inside the zip.

- [ ] **Step 1: Rewrite the tests**

Replace the setup-bundle tests (the ones that assert a built setup exe, and
`…has no Matinee/Matinee.Updater.exe…`) with:
- `ListsEachZipsSetupAsItsInstaller`: dir holds `Matinee-0.6.0-win-x64.zip` and `Matinee-0.6.0-win-x64-setup.exe`
  (any bytes); after `Run`, `ReleaseManifest.Parse(release.json).Packages["win-x64"].Installer` equals
  `new ManifestPackage("Matinee-0.6.0-win-x64-setup.exe", <its length>, <its sha256>)`, and `SHA256SUMS.txt` has one
  line for each of the two files.
- `AWindowsZipWithoutItsSetupFails`: only the zip; `BuildFailure` message contains
  `Matinee-0.6.0-win-x64.zip has no Matinee-0.6.0-win-x64-setup.exe beside it`.
- `ASetupOfAnotherVersionFails`: keep the existing stray-setup test as is (`CheckSetups` stays).
- The manifest still verifies against the test public key (keep that assertion).

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test tests/Matinee.Build.Tests --filter FullyQualifiedName~ReleaseAssets`
Expected: FAIL.

- [ ] **Step 3: Implement**

`Package` record gains `Package? Installer`. `Packages(dir, version)` attaches each zip's setup (size, `Files.Sha256`)
and throws the message above for a `win-*` zip without one. `Manifest(...)` writes the nested `installer` object after
`sha256`. Delete `ExtractUpdater`, the scratch folder and the `SetupBundle.Write` loop; `SHA256SUMS.txt` lines are the
zips then the setups, each sorted ordinally. Update the `release-assets` usage line in `Program.cs` to say it lists the
setup exes found beside the zips.

- [ ] **Step 4: Run the Build tests**

Run: `dotnet test tests/Matinee.Build.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add build/Matinee.Build tests/Matinee.Build.Tests
git commit -m "feat(build): release assets list the package job's setup exes as installers"
```

---

### Task 3: The Inno Setup script and the `installer` build command

**Files:**
- Create: `build/installer/Matinee.iss`
- Create: `build/installer/wizard-small-55.bmp`, `wizard-small-83.bmp`, `wizard-small-110.bmp` (32-bit BMP with alpha,
  rendered once from `branding/matinee.svg` with any tool; commit the images, not the tool)
- Create: `build/Matinee.Build/Installer.cs`
- Modify: `build/Matinee.Build/Publish.cs` (drop the updater), `build/Matinee.Build/Program.cs` (new command)
- Test: `tests/Matinee.Build.Tests/InstallerTests.cs`, `tests/Matinee.Build.Tests/PackageLayoutTests.cs` (sample file
  names only)

**Interfaces:**
- Produces: `internal static class Installer { public static IReadOnlyList<string> IsccArguments(string script, string version, string publishDir, string outputDir, string repoRoot); public static string FindIscc(string? explicitPath); public static void Run(string? isccPath, TextWriter log); }`
- Produces: CLI `installer [--iscc PATH]`: compiles `artifacts/publish/Matinee/` (from a previous `publish`) into
  `artifacts/Matinee-<version>-win-x64-setup.exe`. Version is read from `artifacts/publish/Matinee/matinee-files.txt`
  (`FileList.Read`), so it always matches the folder being packed.
- Produces: the setup's command-line contract used by Task 5: `/SILENT` or `/VERYSILENT`, `/SUPPRESSMSGBOXES`,
  `/NORESTART`, `/CLOSEAPPLICATIONS`, `/CURRENTUSER` or `/ALLUSERS`, `/LOG="<path>"`, and Matinee's own `/RELAUNCH`.
- Produces: `InstallFolder.Uninstaller = "unins000.exe"` is the file setup leaves in `{app}` (Inno's default name;
  don't set `UninstallFilesDir`).

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact]
public void IsccGetsTheVersionAndFolders()
{
    var args = Installer.IsccArguments(@"C:\r\build\installer\Matinee.iss", "0.12.0", @"C:\r\artifacts\publish\Matinee", @"C:\r\artifacts", @"C:\r");
    Assert.Equal(["/Qp", "/DAppVersion=0.12.0", @"/DPublishDir=C:\r\artifacts\publish\Matinee", @"/DOutputDir=C:\r\artifacts", @"/DRepoRoot=C:\r", @"C:\r\build\installer\Matinee.iss"], args);
}

[Fact]
public void AMissingIsccSaysWhereItLooked()
{
    var failure = Assert.Throws<BuildFailure>(() => Installer.FindIscc(Path.Combine(Path.GetTempPath(), "nope", "ISCC.exe")));
    Assert.Contains("ISCC.exe", failure.Message);
}

[Fact]
public void TheScriptKeepsItsDecisions() // guards against an edit quietly undoing a spec rule
{
    var iss = File.ReadAllText(Path.Combine(Repo.Root, "build", "installer", "Matinee.iss"));
    Assert.Contains("PrivilegesRequired=lowest", iss);
    Assert.Contains("PrivilegesRequiredOverridesAllowed=dialog commandline", iss);
    Assert.Contains("InfoBeforeFile=", iss);
    Assert.DoesNotContain("LicenseFile=", iss);
    Assert.Contains("SetupIconFile=", iss);
    Assert.Contains("runasoriginaluser", iss);
}
```

(`Repo.Root` is the existing helper in `tests/Matinee.Build.Tests/Repo.cs`; use its actual member name.)

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test tests/Matinee.Build.Tests --filter FullyQualifiedName~InstallerTests`
Expected: FAIL (no `Installer`, no script).

- [ ] **Step 3: Write `build/installer/Matinee.iss`**

`[Setup]` values (decided; copy exactly):

| Directive | Value |
|---|---|
| `AppId` | `{{<new GUID, generated once>}` (keep it forever; it ties every version to one install) |
| `AppName` / `AppVerName` | `Matinee` / `Matinee {#AppVersion}` |
| `AppVersion`, `VersionInfoVersion` | `{#AppVersion}` |
| `AppPublisher` | `Matinee` |
| `AppPublisherURL`, `AppSupportURL`, `AppUpdatesURL` | `https://github.com/mtfarkas/matinee` |
| `DefaultDirName` | `{autopf}\Matinee` (Inno maps `{autopf}` to `%LOCALAPPDATA%\Programs` for only-me) |
| `PrivilegesRequired` | `lowest` |
| `PrivilegesRequiredOverridesAllowed` | `dialog commandline` |
| `UsePreviousPrivileges`, `UsePreviousAppDir` | `yes` |
| `DisableDirPage` | `auto` |
| `DisableProgramGroupPage`, `DisableWelcomePage`, `DisableReadyPage` | `yes` |
| `InfoBeforeFile` | `{#RepoRoot}\LICENSE` |
| `SetupIconFile` | `{#RepoRoot}\src\Matinee.App\Assets\matinee.ico` |
| `UninstallDisplayIcon` | `{app}\Matinee.exe` |
| `UninstallDisplayName` | `Matinee` |
| `WizardStyle` | `modern` |
| `WizardSmallImageFile` | the three BMPs, comma-separated |
| `CloseApplications` | `yes` |
| `RestartApplications` | `no` |
| `ArchitecturesAllowed`, `ArchitecturesInstallIn64BitMode` | `x64compatible` |
| `MinVersion` | `10.0` |
| `OutputDir` / `OutputBaseFilename` | `{#OutputDir}` / `Matinee-{#AppVersion}-win-x64-setup` |
| `Compression` / `SolidCompression` | `lzma2/max` / `yes` |
| `SetupLogging` | `yes` |

`#ifdef SignedUninstallerDir` → `SignedUninstaller=yes` and `SignedUninstallerDir={#SignedUninstallerDir}`; `#endif`
(the hook for signing later; not defined by `IsccArguments` today).

Sections:
- `[Tasks]`: `desktopicon`, "Create a desktop shortcut", `Flags: unchecked`.
- `[Files]`: `Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs`.
  Also `Source: "{#PublishDir}\matinee-files.txt"; DestName: "new-files.txt"; Flags: dontcopy` for the stale-file step.
- `[Icons]`: `{autoprograms}\Matinee` → `{app}\Matinee.exe`; `{autodesktop}\Matinee`, `Tasks: desktopicon`.
- `[Run]`:
  - `Filename: "{app}\Matinee.exe"; Description: "Launch Matinee"; Flags: nowait postinstall skipifsilent runasoriginaluser`
  - `Filename: "{app}\Matinee.exe"; Flags: nowait runasoriginaluser; Check: ShouldRelaunch`
- `[Code]` (Pascal; signatures and behaviour):
  - `function ShouldRelaunch: Boolean;` — true when `WizardSilent` and a `/RELAUNCH` parameter is on the command line
    (scan `ParamStr(1..ParamCount)`, case-insensitive).
  - `function InitializeSetup: Boolean;` — read `DisplayVersion` from
    `Software\Microsoft\Windows\CurrentVersion\Uninstall\{AppId}_is1` under `HKA` (falls back to checking both `HKCU`
    and `HKLM`); if it is ≥ `{#AppVersion}` (`StrToVersion` + `ComparePackedVersion`): unless silent, show
    "Matinee {installed} is already installed." and return False; silent returns False too (exit code tells the app).
  - `function NextButtonClick(CurPageID: Integer): Boolean;` — on `wpSelectDir`: if `WizardDirValue` exists, isn't
    empty, and lacks either `Matinee.exe` or `matinee-files.txt`, `MsgBox('Pick an empty folder.', mbError, MB_OK)`
    and return False.
  - `procedure CurStepChanged(CurStep: TSetupStep);` — on `ssInstall`: if `{app}\matinee-files.txt` exists, load it
    and the new list (`ExtractTemporaryFile('new-files.txt')`), and `DeleteFile` each `{app}\<path>` (with `/`→`\`)
    on the old list but not the new one; skip the first (`version=`) line and any line containing `..`, `:` or a
    leading `\`/`/`. Nothing else is deleted.
  - `procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);` — on `usPostUninstall`: if not
    `UninstallSilent` and not `IsAdminInstallMode`, `MsgBox('Also remove your settings and sign-in?', mbConfirmation,
    MB_YESNO or MB_DEFBUTTON2)`; on Yes `DelTree(ExpandConstant('{localappdata}\Matinee'), True, True, True)`.
    (A message box rather than a checkbox: Inno's uninstaller has no custom pages. My call.)

Uninstall of program files is Inno's own log, which accumulates over upgrades, so it removes every file any version
installed and nothing else.

- [ ] **Step 4: Implement `Installer.cs` and the CLI command**

`FindIscc(explicitPath)`: the explicit path, else env `ISCC`, else `%ProgramFiles%\Inno Setup 7\ISCC.exe`, else
`%ProgramFiles(x86)%\Inno Setup 7\ISCC.exe`; throw `BuildFailure("ISCC.exe not found (tried …); install Inno Setup 7 or pass --iscc")`
listing what was tried. `Run`: require `artifacts/publish/Matinee/Matinee.exe`, read the version from its file list,
exec ISCC with `IsccArguments`, check the expected setup exe exists, log its size. Reuse `Publish`'s `Exec` (make it
`internal` in a small shared helper, or move it to `Files`). Add `installer [--iscc PATH]` to `Program.cs` usage and
switch.

- [ ] **Step 5: Drop the updater from `Publish.cs`**

Remove `UpdaterExe`, the updater publish and copy, and its check. Update the class summary (no updater). In
`PackageLayoutTests`, replace the sample `Matinee.Updater.exe` with another file name (e.g. `libmpv-2.dll`) and adjust
the expected lists.

- [ ] **Step 6: Run the Build tests, then a real compile**

Run: `dotnet test tests/Matinee.Build.Tests`
Expected: PASS.
Then on a Windows machine with Inno Setup 7.1.1 installed:
`dotnet run --project build/Matinee.Build -- fetch-deps; dotnet run --project build/Matinee.Build -- publish; dotnet run --project build/Matinee.Build -- installer`
Expected: `artifacts/Matinee-<version>-win-x64-setup.exe` exists and ISCC reported no warnings. If the dev machine has
no Inno, record that in the deferred note; Task 4's CI run is then the first compile.

- [ ] **Step 7: Commit**

```bash
git add build tests/Matinee.Build.Tests
git commit -m "feat(installer): Inno Setup script and installer build command; package without the updater"
```

---

### Task 4: Release workflow builds the setup, with signing slots

**Files:**
- Modify: `.github/workflows/release-please.yml`

**Interfaces:**
- Consumes: `installer` CLI (Task 3), `release-assets` expecting setups beside zips (Task 2).

- [ ] **Step 1: Package job steps, in this order**

1. existing checkout and setup;
2. `Package` (existing `publish`);
3. `Sign app files` — `if: false` placeholder with a comment: Authenticode for `Matinee.exe` and `Matinee*.dll` in
   `artifacts/publish/Matinee/` goes here (SignPath), before the zip is rebuilt from the signed folder. Note in the
   comment that signing here means re-running the zip step after it, so `publish` must then be split (left for the
   signing work);
4. `Install Inno Setup` — download the pinned Inno Setup 7.1.1 x64 installer to `$RUNNER_TEMP`, check its SHA-256
   against a pinned value (env `INNO_URL`, `INNO_SHA256` at the job level; take both from jrsoftware.org's official
   download, and record where the hash came from in a comment), install with
   `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /CURRENTUSER /DIR="$RUNNER_TEMP\inno"`, and export
   `ISCC=$RUNNER_TEMP\inno\ISCC.exe` to `$GITHUB_ENV`;
5. `Installer` — `dotnet run --project build/Matinee.Build -- installer`;
6. `Sign setup` — `if: false` placeholder (SignPath; also where a pre-signed uninstaller would be prepared and passed as
   `SignedUninstallerDir`);
7. `Upload package` — `path:` lists both `artifacts/Matinee-*-${{ matrix.rid }}.zip` and
   `artifacts/Matinee-*-${{ matrix.rid }}-setup.exe`.

- [ ] **Step 2: Release job**

Update the "Checksums, manifest and signatures" comment: setups come from the package job; `release-assets` lists them
as installers. The upload step already uploads `Matinee-*-setup.exe`; keep it.

- [ ] **Step 3: Lint**

Run: `docker run --rm -v "$PWD:/repo" --workdir /repo rhysd/actionlint:1.7.12 -color` (or rely on CI's `workflows` job
if Docker isn't available locally; say so in the deferred note).
Expected: no findings.

- [ ] **Step 4: Commit**

```bash
git add .github/workflows/release-please.yml
git commit -m "ci(release): build the Inno setup in the package job, with signing slots"
```

---

### Task 5: Update service: install kinds, staged setups, starting setup

**Files:**
- Modify: `src/Matinee.Update/InstallFolder.cs` (add kind detection), `src/Matinee.Update/UpdateSource.cs` (release
  page URL)
- Modify: `src/Matinee.App/Updates/UpdateService.cs`
- Create: `src/Matinee.App/Updates/SetupLauncher.cs` (replaces `UpdaterLauncher.cs`, which is deleted)
- Modify: `src/Matinee.App/Updates/UpdateServiceFactory.cs`
- Test: `tests/Matinee.Update.Tests/InstallFolderTests.cs`, `tests/Matinee.App.Tests/UpdateServiceTests.cs`

**Interfaces:**
- Produces (Matinee.Update):
  - `public enum InstallKind { Portable, PerUser, AllUsers }`
  - `InstallFolder.Uninstaller` = `"unins000.exe"`
  - `public static InstallKind InstallFolder.KindOf(string folder, string tempPath)` — `Portable` when under temp or
    `{folder}\unins000.exe` is missing; else `PerUser` when `IsWritable(folder)`; else `AllUsers`.
  - `public static Uri UpdateSources.ReleasePage(string tag)` → `https://github.com/mtfarkas/matinee/releases/tag/{tag}`
    (tag URL-escaped).
- Produces (Matinee.App.Updates):
  - `public sealed record UpdateOffer(AppVersion Version, InstallKind Kind, CheckResult.Available Check, bool Manual = false)`
    (replaces `Blocker`; `UpdateBlocker` is deleted).
  - `public sealed record StagedUpdate(AppVersion Version, string Setup, bool Attempted);`
  - `public enum SetupMode { Restart, OnClose }`
  - `public interface ISetupLauncher { Task<int>? TryStart(string setup, IReadOnlyList<string> args, string installFolder); }`
    — null when it couldn't start or another setup holds this folder's `UpdateLock`; the task completes with setup's
    exit code.
  - `UpdateService` constructor: replace `IUpdaterLauncher launcher` with `ISetupLauncher launcher` and add
    `Func<bool> otherInstancesRunning` (true when another `Matinee.exe` from this folder is running).
  - `UpdateService.Kind` (`InstallKind`, computed once).
  - `Task<StagedUpdate> DownloadAsync(UpdateOffer offer, IProgress<double>? progress, CancellationToken ct)` —
    downloads `offer.Check.Package.Installer` (not the zip) to `<data>\updates\<v>\<installer file>`; when that file is
    already there and passes `PackageCheck.Verify`, returns it without downloading; `Attempted` is true when
    `<data>\updates\<v>\attempted` exists. Throws `UpdateCheckException("package")` for a portable install.
  - `StagedUpdate? FindStaged(UpdateOffer offer)` — the verified staged setup for that offer, or null; no download.
  - `Task<int>? StartSetup(StagedUpdate staged, SetupMode mode)` — re-verifies the file against this run's offer
    (`PackageCheck.OpenVerified`, kept open until the process is started), writes the `attempted` marker, then
    `launcher.TryStart` with the arguments below. Null when verification fails or the launcher returns null (the marker
    is removed again in that case).
  - `bool InstallOnClose()` — starts `StartSetup(ready, SetupMode.OnClose)` and returns true only when: this run has a
    verified ready update (a `DownloadAsync` that completed this run), `Kind == PerUser`, `!ready.Attempted`,
    `!otherInstancesRunning()`, and no setup was started this run.
  - `void ClearAttempt(StagedUpdate staged)` — deletes the marker (Retry calls it before `StartSetup`).
  - `Start()` also runs the clean-up: deletes `<data>\updates\<name>` folders whose name parses as a version ≤
    `current`; leaves anything else.
  - Removed: `HandOff`, `ComputeBlocker`, `IUpdaterLauncher`.
- Setup arguments (exact, in this order):
  - Restart: `/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS {/CURRENTUSER|/ALLUSERS} /LOG=<data>\updates\<v>\setup.log /RELAUNCH`
  - OnClose: `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /CURRENTUSER /LOG=<data>\updates\<v>\setup.log`

- [ ] **Step 1: Write the failing tests**

`InstallFolderTests`:
- `AFolderWithoutTheUninstallerIsPortable`, `AFolderUnderTempIsPortable` (even with `unins000.exe`),
  `AWritableInstalledFolderIsPerUser`; the all-users case is `[WindowsFact]` or Unix read-only like the existing
  `ReadOnlyFolderIsNotWritable` (reuse its setup).

`UpdateServiceTests` (adapt `WriteRelease` so the manifest has an `installer` entry for a fake setup file, and
`_install` has `unins000.exe`; replace the fake updater launcher with a `FakeSetupLauncher` that records
`(setup, args)` and returns a `TaskCompletionSource<int>.Task`):
- `DownloadsTheInstallerNotTheZip` — the staged file is `<data>/updates/0.7.0/Matinee-0.7.0-win-x64-setup.exe`.
- `AVerifiedStagedSetupIsNotFetchedAgain` — second `DownloadAsync` makes `CountingSource.Downloads == 1`.
- `AStagedSetupWithTheWrongHashIsFetchedAgain` — overwrite the staged file; next `DownloadAsync` downloads again.
- `StartSetupPassesTheRestartArguments` — for `PerUser`, args equal the Restart list above with `/CURRENTUSER`, and the
  `attempted` marker exists.
- `StartSetupRefusesASetupThatNoLongerMatches` — corrupt the staged file after download → `StartSetup` returns null,
  the launcher was not called, no marker.
- `AFailedLaunchLeavesNoMarker` — launcher returns null → null and no marker.
- `AnAttemptedSetupIsReportedAsAttempted` — marker present → `FindStaged(...)!.Attempted` is true.
- `InstallOnCloseNeedsThisRunsReadyUpdate` — staged file on disk from "an earlier run" (written directly), no
  `DownloadAsync` this run → `InstallOnClose()` false, launcher not called.
- `InstallOnCloseStartsTheVerySilentSetup` — after `DownloadAsync` → true, args equal the OnClose list.
- `InstallOnCloseSkipsAnAttemptedUpdate`, `InstallOnCloseSkipsWhenAnotherWindowIsOpen`,
  `InstallOnCloseSkipsAfterRestartToUpdate` (a `StartSetup(Restart)` earlier this run).
- `CleanUpRemovesOnlyInstalledVersions` — folders `0.5.0`, `0.6.0`, `0.7.0`, `junk` under `updates`; after `Start()`
  only `0.7.0` and `junk` remain.
- `APortableCopyDoesNotDownload` — `unins000.exe` absent → `DownloadAsync` throws `UpdateCheckException`.
- Delete the tests of `HandOff` and of `UpdateBlocker`; keep the join/cancel/flight tests, now staging the installer.

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test tests/Matinee.Update.Tests tests/Matinee.App.Tests --filter "FullyQualifiedName~InstallFolder|FullyQualifiedName~UpdateService"`
Expected: FAIL.

- [ ] **Step 3: Implement**

As the Interfaces block says. `SetupLauncher` (`[SupportedOSPlatform("windows")]`) keeps `UpdaterLauncher`'s mutex
pattern (create `UpdateLock.NameFor(installFolder)` without ownership; null if not `created`; dispose it when the
process exits) but starts the setup in place (no copy to temp) with `UseShellExecute = false` and no `Verb`, returning
a task completed from `Process.Exited` with `ExitCode`. `UpdateServiceFactory` passes `new SetupLauncher()` and an
`otherInstancesRunning` that compares `Process.GetProcessesByName("Matinee")` main-module paths (excluding the current
process id, case-insensitive; a process whose module can't be read counts as "not ours").

- [ ] **Step 4: Run the tests**

Run: `dotnet test tests/Matinee.Update.Tests tests/Matinee.App.Tests --filter "FullyQualifiedName~InstallFolder|FullyQualifiedName~UpdateService"`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add src/Matinee.Update src/Matinee.App/Updates tests
git commit -m "feat(update): stage the setup exe and start it for an update"
```

---

### Task 6: The banner: background download, ready, restart, failure

**Files:**
- Modify: `src/Matinee.App/Updates/UpdateBannerViewModel.cs`, `src/Matinee.App/Updates/UpdateBanner.axaml`
- Modify: `src/Matinee.App/AppServices.cs` (constructor call)
- Test: `tests/Matinee.App.Tests/UpdateBannerViewModelTests.cs`, `tests/Matinee.App.Tests/UpdateBannerViewTests.cs`

**Interfaces:**
- Consumes: Task 5's `UpdateService` members, `UpdateOffer.Kind`, `StagedUpdate`, `SetupMode`, `UpdateSources.ReleasePage`.
- Produces: `public enum BannerState { Hidden, Available, Downloading, Ready, Installing, Failed, Blocked }`
- Produces: `UpdateBannerViewModel(UpdateService service, Func<bool> isMetered, Func<Uri, bool> openBrowser, Action<Exception>? log = null)`
  (the exit callback, pid and `isPlaying` go: setup's close request ends the app, Task 7).
- Produces commands: `DownloadCommand`, `RestartCommand`, `RetryCommand`, `CancelCommand`, `LaterCommand`; visibility
  flags `CanDownload`, `CanRestart`, `CanRetry`, `IsDownloading`, `CanDismiss`; `ShowsShield` (Restart, all-users).

Behaviour (decided):
- Offer, `Kind == Portable` → `Available`, Download opens `UpdateSources.ReleasePage(tag)`; Later.
- Offer, installed: if `FindStaged` → `Ready` (or `Failed` "Couldn't install Matinee {v}." when `Attempted`).
  Else if `isMetered()` → `Available` (Download starts a visible download). Else start a background download with the
  banner `Hidden`; on success → `Ready`; on failure → `Available` (log the error), so Download can try in the open.
- Visible Download → `Downloading` (progress, Cancel) → `Ready`; failures → `Failed` with "Couldn't download the
  update." or "The update didn't pass its check."; Cancel → `Available`. Busy (`UpdateService.Busy`) → `Blocked`
  "Matinee is already being updated."
- Restart (and Retry after an install failure, which first calls `ClearAttempt`) → `StartSetup(staged, Restart)`;
  null → `Failed` "The update wasn't installed."; otherwise `Installing` (no buttons). When the returned task
  completes while the app is still running → `Failed` "The update wasn't installed." with Restart available again
  (Retry button label stays "Restart to update" here: use `CanRestart`).
- Later hides until next launch, as today; a manual check brings it back, as today.
- `Preview(...)` updated for the new states (used by the view tests).

- [ ] **Step 1: Write the failing tests**

Replace the "Update now"/hand-off tests with, at minimum:
`PortableOfferOpensTheReleasePage`, `InstalledOfferDownloadsQuietlyThenShowsReady` (state stays `Hidden` until the
download completes; then text "Matinee 0.7.0 is ready."), `MeteredOfferWaitsForDownload`,
`AStagedSetupShowsReadyWithoutDownloading`, `AnAttemptedSetupShowsCouldNotInstall`, `RestartShowsInstalling`,
`SetupThatExitsEarlyShowsNotInstalled` (complete the fake launcher's task with 1),
`AllUsersRestartShowsTheShield`, `RetryClearsTheAttemptFirst`, `QuietDownloadFailureOffersDownload`. View tests: each
state renders its buttons (`DownloadButton`, `RestartButton`, `RetryButton`, `CancelButton`, `LaterButton`) and the
progress bar only while downloading.

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test tests/Matinee.App.Tests --filter FullyQualifiedName~UpdateBanner`
Expected: FAIL.

- [ ] **Step 3: Implement the view model, the XAML buttons and the `AppServices` call**

`AppServices` passes `isMetered` (Task 7's `MeteredConnection.IsMetered` on Windows, `() => false` elsewhere — until
Task 7 lands, `() => false`) and `BrowserLink.Open`. Remove `Root.PlayerClosed += Root.Update.PlayerClosed` and
`PlayerClosed()`.

- [ ] **Step 4: Run the App tests**

Run: `dotnet test tests/Matinee.App.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add src/Matinee.App tests/Matinee.App.Tests
git commit -m "feat(update): background download, restart to update, and install failures in the banner"
```

---

### Task 7: Windows: metered connections, setup's close request, install on close

**Files:**
- Create: `src/Matinee.App/Platform/Windows/MeteredConnection.cs`
- Create: `src/Matinee.App/Platform/Windows/SessionSignals.cs`
- Modify: `src/Matinee.App/App.axaml.cs`, `src/Matinee.App/AppServices.cs`
- Test: `tests/Matinee.App.Tests/SessionSignalTests.cs`, `tests/Matinee.App.Tests/AppServicesTests.cs` (or the file
  that tests exit wiring today)

**Interfaces:**
- Produces: `public static class MeteredConnection { public static bool IsMetered(); }` — Network List Manager
  `INetworkCostManager.GetCost` (CLSID `DCB00C01-570F-4A9B-8D69-199FDBA5723B`, IID
  `DCB00008-570F-4A9B-8D69-199FDBA5723B`); metered when the cost has any of `NLM_CONNECTION_COST_FIXED` (0x2),
  `VARIABLE` (0x4), `OVERDATALIMIT` (0x10000), `ROAMING` (0x40000). Any COM failure → false. Built-in COM or
  `[GeneratedComInterface]`, builder's choice.
- Produces: `public enum SessionSignal { None, SetupWantsClose, SessionEnding }` and
  `public static SessionSignal SessionSignals.Classify(uint msg, nint wParam, nint lParam)`:
  `WM_QUERYENDSESSION` (0x11) or `WM_ENDSESSION` (0x16) with `wParam != 0` → `SetupWantsClose` when
  `lParam & ENDSESSION_CLOSEAPP (0x1)`, else `SessionEnding`; everything else `None`.
- Produces: `public sealed class SessionWatcher` (in the same file): hooks a window with
  `Win32Properties.AddWndProcHookCallback`; `bool SessionEnding { get; }`, `bool ClosingForSetup { get; }`, and
  `event Action? SetupWantsClose` raised **once** per process, however many windows or messages report it. Never sets
  `handled` (Avalonia's default reply stands).
- Produces: `AppServices.CloseForSetupAsync()` (public; was `FlushAndExitAsync`): flush settings, then `Exit`.
- Produces: `AppServices.OnExit(bool sessionEnding, bool closingForSetup)` — calls `Updates?.InstallOnClose()` only
  when both are false.

- [ ] **Step 1: Write the failing tests**

```csharp
[Theory]
[InlineData(0x11u, 0, 0x1, SessionSignal.SetupWantsClose)]
[InlineData(0x16u, 1, 0x1, SessionSignal.SetupWantsClose)]
[InlineData(0x11u, 0, 0x0, SessionSignal.SessionEnding)]
[InlineData(0x11u, 0, unchecked((int)0x80000000), SessionSignal.SessionEnding)] // ENDSESSION_LOGOFF
[InlineData(0x16u, 0, 0x1, SessionSignal.None)]  // the end was cancelled
[InlineData(0x10u, 0, 0x0, SessionSignal.None)]  // WM_CLOSE
public void ClassifiesSessionMessages(uint msg, int wParam, int lParam, SessionSignal expected) =>
    Assert.Equal(expected, SessionSignals.Classify(msg, wParam, lParam));
```

`SetupCloseRequestIsHandledOnce` — feed the watcher's message handler (expose an `internal void OnMessage(uint, nint,
nint)` for tests) a CLOSEAPP query and end-session from two "windows"; the event fires once. `AppServicesTests`:
`ExitInstallsOnlyOnAPlainClose` — with a fake `UpdateService` dependency path (use the existing `CreateUpdates` seam
and the Task 5 fakes), `OnExit(false, false)` starts setup, `OnExit(true, false)` and `OnExit(false, true)` don't.

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test tests/Matinee.App.Tests --filter "FullyQualifiedName~SessionSignal|FullyQualifiedName~ExitInstalls"`
Expected: FAIL.

- [ ] **Step 3: Implement and wire**

`App.axaml.cs` (Windows only): create a `SessionWatcher` for the main window (and attach the player overlay window
when it's created, if it's a separate top-level; check `OverlayLink`); `SetupWantsClose += () =>
services.CloseForSetupAsync().Forget()`; `desktop.Exit += (_, _) => services.OnExit(watcher.SessionEnding,
watcher.ClosingForSetup)`. `AppServices` passes `MeteredConnection.IsMetered` to the banner on Windows.

- [ ] **Step 4: Run the App tests**

Run: `dotnet test tests/Matinee.App.Tests`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add src/Matinee.App tests/Matinee.App.Tests
git commit -m "feat(update): install on close, and close cleanly when setup asks"
```

---

### Task 8: Remove the custom updater; docs and notes

**Files:**
- Delete: `src/Matinee.Updater/`, `tests/Matinee.Updater.Tests/`
- Delete from `src/Matinee.Update/`: `FolderSwap.cs`, `SetupBundle.cs`, `UpdaterArgs.cs`, the extract half of
  `Staging.cs` (keep `PackageCheck`; rename the file to `PackageCheck.cs` if only that is left), and from
  `InstallFolder.cs` whatever only the updater used (`Inspect`, `FolderKind`, `ReadList`, `IsEmptyOrMissing` — check
  with a build). Their tests go with them (`FolderSwapTests`, `SetupBundleTests`, `UpdaterArgsTests`, the extract part
  of `StagingTests`).
- Modify: `Matinee.slnx`, `README.md`, `CONTRIBUTING.md`, `SECURITY.md`
- Modify: `docs/superpowers/notes/2026-11-20-self-updater-deferred.md`
- Create: `docs/superpowers/notes/2026-11-27-inno-installer-deferred.md`

- [ ] **Step 1: Delete and build**

Remove the files, the two projects from `Matinee.slnx`, and the `KnownILCompilerPack` override if it lived only in
the updater project.
Run: `dotnet build Matinee.slnx -c Release`
Expected: success, no warnings (warnings are errors). Fix stragglers (`grep -rn "Matinee.Updater\|UpdaterArgs\|FolderSwap\|SetupBundle" src tests build`
returns nothing).

- [ ] **Step 2: Full test run**

Run: `dotnet test Matinee.slnx -c Release --filter "FullyQualifiedName!~Matinee.Mpv.Tests."`
Expected: PASS.

- [ ] **Step 3: Docs**

- README: install with the setup exe (only me / all users, the license page), or the portable zip, which doesn't
  update itself; how updates work (background download, Restart to update, install on close; all-users installs ask
  for admin on Restart to update); SmartScreen warns until releases are signed. Replace the old setup/update text.
- CONTRIBUTING: the `installer` command and that it needs Inno Setup 7 (`--iscc` or `ISCC`); drop the
  `src/Matinee.Updater` row and the C++ build tools requirement; mention `build/installer/`.
- SECURITY: the updater scope line becomes "the in-app update check and the setup exe"; trust still rests on the
  signed `release.json`.

- [ ] **Step 4: Notes**

In `2026-11-20-self-updater-deferred.md`: mark every open item that concerns only removed code as
"**Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`)", keep the others open,
and update the status line. Don't delete items.

Create `2026-11-27-inno-installer-deferred.md` with a status line and, at least, these open items (each with what to
do and what to expect):
- Manual (owner): uninstall the old custom-setup install first (Settings → Apps → Matinee).
- Manual: fresh only-me install — license page with Next only, default folder `%LOCALAPPDATA%\Programs\Matinee`,
  desktop shortcut unchecked, Matinee icon on the setup exe, wizard and Settings → Apps, Launch Matinee works.
- Manual: all-users install into Program Files — UAC once, Matinee launched unelevated (Task Manager → Elevated: No).
- Manual: a non-empty foreign folder is refused with "Pick an empty folder."
- Manual: update only-me with a local update source (`MATINEE_UPDATE_SOURCE`) — background download, "is ready",
  Restart to update closes Matinee, progress window, Matinee reopens on the new version; then install on close with
  no window.
- Manual: all-users Restart to update — UAC, decline once ("The update wasn't installed."), accept once (reopens
  unelevated); no install on close.
- Manual: a file dropped between two versions is gone after the update; nothing else in the folder is touched.
- Manual: uninstall only-me with and without removing settings; all-users uninstall doesn't ask.
- Manual: close Matinee during Windows sign-out with an update ready — no setup runs.
- Manual: metered Wi-Fi (Settings → Network → metered) — banner shows Download instead of downloading.
- Follow-up: signing via SignPath once public — fill the two `if: false` steps, split `publish` so the zip is built
  from the signed folder, and prepare `SignedUninstallerDir`.
- Follow-up: winget manifest.
- Anything the implementation left unfixed (review minors).

- [ ] **Step 5: Commit**

```bash
git add -A
git commit -m "refactor(update): remove the custom updater; docs and notes for the Inno installer"
```
