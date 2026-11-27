# Inno Setup installer and background updates — design

## Intent

Matinee's Windows setup is homegrown: `Matinee.Updater.exe` in setup mode, with the package appended to it, a Windows
task dialog for a "wizard", and its own folder swap, rollback and elevation code (about 5,400 lines across
`src/Matinee.Update` and `src/Matinee.Updater`, with some 50 open items in
`docs/superpowers/notes/2026-11-20-self-updater-deferred.md`). The owner wants an "industry standard" installer: the
setup wizard people know, less code to maintain alone, and a path to a signed installer once the repo is public.

The owner also wants updates to work the way VS Code's do: the update downloads in the background, a notice offers to
restart into it, and closing Matinee installs it. Least friction.

Success: a new user downloads `Matinee-<version>-win-x64-setup.exe`, goes through a familiar wizard, and from then on
updates arrive with at most one click (Restart to update) or none (close Matinee). The custom setup, uninstall, swap
and elevation code is gone.

This replaces the installer and update hand-off parts of `docs/superpowers/specs/2026-11-20-self-updater-design.md`.
That spec's anti-goal "no new third-party dependency (… Inno Setup …)" and its non-goal "background download or
install-on-exit" are reversed by the owner (2026-11-27). Its other rules (signed manifest, Matinee never elevated, a
failed update leaves the old version working) stand.

## Goals

- A setup exe built with **Inno Setup 7**: install mode choice, folder, desktop shortcut, the license, install, finish.
- Uninstall from Settings → Apps, by Inno's uninstaller.
- Updates downloaded in the background, verified against the signed `release.json`, installed by running the new setup
  exe silently: either on **Restart to update** or when Matinee closes.
- The portable zip keeps shipping, as a copy that doesn't update itself.
- Delete `Matinee.Updater` and the parts of `Matinee.Update` only it used.
- A release build where code signing can be added later without redesign (see Signing).

## Non-goals

- Signing in this work. The owner will apply for free open-source signing (SignPath Foundation) once the repo is
  public; this design leaves the steps for it, empty.
- Migrating installs made by the old custom setup. Only the owner has one; they uninstall it once by hand. No code
  looks for the old `HKCU\…\Uninstall\Matinee` entry or old installs.
- In-place updating of a portable (unzipped) copy.
- Delta updates, release channels, winget/Store listings (winget is a likely follow-up: Inno's silent switches are
  what it needs).
- An MSI.
- Linux/macOS (shelved / not planned).

## Anti-goals

- Matinee running as admin, ever: not after an install, not after an update. (Inno's `runasoriginaluser` launch.)
- An update that leaves a broken install. Inno rolls back a failed install; the old version must still start.
- An admin prompt that appears out of nowhere after the user closed Matinee.
- Setup or uninstall deleting files it didn't install (a user who picks a shared folder must not lose its contents).
- Running anything that didn't pass the signed manifest check: the app verifies the setup exe's size and SHA-256
  against the verified `release.json` before starting it.
- An update starting while Windows is shutting down or signing out.
- The update banner showing in the player.

## Constraints

- .NET 10, `net10.0` (not a Windows TFM), self-contained ReadyToRun `win-x64` package built by `build/Matinee.Build`
  (`publish` command) in the `package` job of `.github/workflows/release-please.yml`, which runs on `windows-latest`.
  The `release` job (manifest, checksums, signatures, upload) runs on `ubuntu-latest`.
- Windows CI runners only where needed (owner's standing preference). Inno's compiler is Windows-only, so the setup
  exe is built in the existing Windows package job, nowhere else.
- `release.json` is signed (ECDSA P-256, key `build/release-signing.pub.pem`) by the release job; that check stays the
  root of trust for updates.
- Settings, sign-in and caches live in `%LOCALAPPDATA%\Matinee`; nothing writes into the install folder.
- Matinee is GPL-3.0; libmpv is GPL; `THIRD-PARTY-NOTICES.md` and `licenses/` ship in the package already.

## Approaches

- **Inno Setup 7 (picked by the owner).** Free, mature, actively developed (7.1.1, Oct 2026), build-time only. Gives
  the standard wizard, per-user or all-users installs, silent install switches, Restart Manager for files in use, and
  rollback of a failed install. Costs: a script in Inno's format (Pascal for custom logic), a Windows-only compiler,
  and files are replaced in place instead of the old whole-folder swap.
- **Velopack.** Deletes the most code and adds delta updates (~100 MB package, mostly unchanged libmpv), but its
  installer is a one-click splash (the wizard only via its MSI mode), it brings its own layout and feed and leaves the
  signed `release.json` unused, and it's a runtime dependency with a single main maintainer. Not picked.
- **Keep the custom setup and polish it.** Keeps all the code and open items; the task dialog never looks like a
  standard wizard. Not picked.
- Also weighed and dropped: WiX v7 / MSI (enterprise-oriented, steep, OSMF licence step), MSIX via the Store (sandbox
  and review friction; worth revisiting later as an extra channel because the Store signs packages), NSIS (older,
  no advantage over Inno).

## Design

### The setup wizard

Script: `build/installer/Matinee.iss` (committed). Version and paths are passed in from the build (`ISCC /D…`).

Pages, in order:

1. **License**, shown read-only with **Next** (Inno's `InfoBeforeFile`, not `LicenseFile`): the GPL doesn't ask anyone
   to accept it to use the program, and an "I accept" choice would suggest otherwise. Text: `LICENSE` (GPL-3.0).
2. **Install for**: "Only for me" (default) or "All users" (Inno's `PrivilegesRequiredOverridesAllowed=dialog`, with
   `PrivilegesRequired=lowest`). All users asks for admin.
3. **Folder**: default `{localappdata}\Programs\Matinee` for only-me, `{autopf}\Matinee` for all users. Setup refuses
   a folder that exists, isn't empty and isn't a Matinee install ("Pick an empty folder"): a Matinee install is a
   folder holding `Matinee.exe` and `matinee-files.txt`.
4. **Tasks**: "Create a desktop shortcut" (unchecked).
5. Install progress.
6. **Finish**: "Launch Matinee" (checked), launched not elevated.

No welcome page, no Start menu folder page (one Start menu shortcut, `Matinee`, no group).

**Icon (owner's request).** The setup exe, its wizard window and the uninstaller use Matinee's own icon, not Inno's
generic one: `SetupIconFile` set to the app's icon (`src/Matinee.App/Assets/matinee.ico`, the one in
`<ApplicationIcon>`), and `UninstallDisplayIcon={app}\Matinee.exe` for Settings → Apps. The wizard's small image in
the top-right corner (`WizardSmallImageFile`) shows the Matinee mark too, rendered from `branding/matinee.svg` at the
sizes Inno asks for and committed as `build/installer/` images (builder picks the sizes and the rendering tool; a
one-off render is fine). The large left-side image is off (`WizardStyle=modern` without it), so the pages look like a
current installer rather than a 2000s one.

The installed-apps entry: name "Matinee", version, publisher "Matinee", icon from `Matinee.exe`, no modify/repair.
Inno writes it under HKCU for only-me and HKLM for all users. A fixed `AppId` GUID (generated once, committed) ties
every version's setup to the same install.

Running setup again over an existing install (a newer version) upgrades it in place: same folder, same mode, no folder
or mode pages (Inno's `UsePreviousAppDir`/`UsePreviousPrivileges`, `DisableDirPage=auto`). Running an older or equal
version over a newer install says so and stops; no downgrades from setup.

**Files left from an older version.** The package's `matinee-files.txt` lists every file. On upgrade, before copying,
setup deletes the files on the *installed* version's list that aren't in the new one; nothing else. Uninstall deletes
exactly the files on the list (Inno tracks what it installed; the list is the guard for files from a version installed
before a file was dropped), then the folder if empty.

**Uninstall** of an only-me install asks "Also remove your settings and sign-in?" (checkbox, unchecked). Yes removes
`%LOCALAPPDATA%\Matinee` of that user. An all-users uninstall doesn't offer the checkbox and keeps every user's data:
it runs elevated, possibly as an admin who typed their own credentials, so "your settings" would be the wrong
person's. (My call, after the builder check; all-users is the uncommon case.) Silent uninstall keeps the data. If
Matinee is running, Inno's Restart Manager asks to close it.

### The update flow (app)

The check is unchanged: on startup (after the home page is up) and every 24 h, plus Settings → About → Check for
updates. Fetch and verify `release.json` + `.sig`; an update is offered when its version is newer than the running
one and the manifest has an `installer` for `win-x64`.

How the app knows its kind of install: it is **installed** when its folder holds Inno's uninstaller (`unins000.exe`)
next to `Matinee.exe`; otherwise it's **portable**. It is **all-users** when that folder isn't writable by the current
user (the existing probe: create and delete a file). (Builder may choose a sturdier marker, e.g. a file setup writes;
the rule is that a zip copy is never treated as installed.)

**Installed, only-me:**

1. When an update is found, download the setup exe in the background into
   `%LOCALAPPDATA%\Matinee\updates\<version>\`, then verify size and SHA-256 against the verified manifest. Keep the
   manifest and signature beside it. A download already there and verified isn't fetched again.
2. **Metered connection** (Windows reports the connection as metered): don't download in the background. The banner
   shows "Matinee 0.12.0 is available." with **Download** and **Later**; Download does step 1 with progress.
3. When the verified setup is ready, the banner says "Matinee 0.12.0 is ready." with **Restart to update** and **Later**.
4. **Restart to update**: flush settings, then start the setup **unelevated** (never `runas`) with
   `/SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS` plus a Matinee switch that asks setup to relaunch Matinee
   when done. Matinee does **not** exit on its own: the banner shows "Installing Matinee 0.12.0…" (no buttons) and
   Matinee waits for setup's Restart Manager (`/CLOSEAPPLICATIONS`) to ask it to close, then closes normally (settings
   flushed, and no install on close, since setup is already running). Setup shows only its progress window and
   relaunches Matinee on success from a `[Run]` entry with `runasoriginaluser`, so Matinee comes back as the user who
   clicked, never elevated. If setup exits before asking Matinee to close (declined UAC, or an early failure), Matinee
   stays open and the banner says "The update wasn't installed." with **Restart to update** and **Later**.
   (My call, after the builder check: starting setup with `runas` would make the elevated account Inno's "original
   user", so Matinee would relaunch as admin, or as another account when an admin types their own credentials.
   Starting it unelevated and letting Inno raise its own UAC prompt keeps the real user, and Restart Manager's close
   request is the signal that setup really got going. One flow for every mode.)
5. **Install on close**: when a verified setup is waiting and Matinee exits normally (the user closes the last
   window), start it with `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART` and no relaunch switch, then exit. Not when the
   session is ending (shutdown, sign-out), not when another Matinee window from the same folder is still running, not
   on a crash.
6. **Later** hides the banner until the next launch; the downloaded setup stays and still installs on close.

**Installed, all-users:** no install on close (it would need an admin prompt after the user closed the app). The
setup still downloads in the background (same metered rule), and the banner says "Matinee 0.12.0 is ready." with
**Restart to update** (with the UAC shield) and **Later**. Restart to update runs setup exactly as in step 4, passing
`/ALLUSERS` so Inno raises its own UAC prompt; Windows asks for admin once. Declined UAC is the "setup exited before
asking Matinee to close" case of step 4.

**Portable:** no background download. Banner: "Matinee 0.12.0 is available." with **Download** (opens the GitHub
release page in the browser) and **Later**. Running from inside a zip (folder under `%TEMP%`) gets the same banner.

**Failure.** Setup that fails rolls back (Inno) and leaves the old version. Just before the app starts setup (Restart
to update or install on close), it writes an "attempted" marker for that version beside the download. On the next
launch, the banner says "Couldn't install Matinee 0.12.0." with **Retry** (runs Restart to update) and **Later** only
when that marker exists and the running version is still older. A setup that is downloaded but was never started (Later
then a crash, a shutdown, an all-users install the user hasn't restarted yet) just shows "ready" again. Retry clears
the marker before it starts setup again. (My call, after the builder check.) After a successful update, the first
launch of the new version deletes `%LOCALAPPDATA%\Matinee\updates\`.

**One at a time.** The existing per-folder `UpdateLock` keeps two windows from both starting setup.

Settings → About keeps **Check for updates** and its messages.

### Release manifest

`release.json` stays schema 1. Each platform's entry gains an `installer` object (`file`, `size`, `sha256`), next to
the existing zip fields:

```json
"packages": {
  "win-x64": {
    "file": "Matinee-0.12.0-win-x64.zip", "size": 104857600, "sha256": "…",
    "installer": { "file": "Matinee-0.12.0-win-x64-setup.exe", "size": 106954752, "sha256": "…" }
  }
}
```

Older clients ignore it (the parser reads only the fields it knows). New clients ignore a manifest without it (no
update offered on that platform). `SHA256SUMS.txt` keeps covering zips and setup exes.

### Build and release

- `package` job (Windows): `publish` builds the app folder and `matinee-files.txt` as today (minus the updater),
  zips it, then compiles `build/installer/Matinee.iss` over the same folder into
  `artifacts/Matinee-<version>-win-x64-setup.exe`. Inno 7 is installed on the runner at a pinned version, its download
  checked against a pinned SHA-256 (the way `build/deps.json` pins libmpv). Both files are uploaded as the job's
  artifact.
- `release` job (Linux): `ReleaseAssets.cs` no longer builds setup exes (`SetupBundle` goes). It checks each zip has
  its setup exe of the same version, writes `release.json` with both, signs it, writes and signs `SHA256SUMS.txt`, and
  uploads.
- README: how to install (setup or portable zip), how updates work, that a portable copy doesn't update itself, and
  the SmartScreen warning until releases are signed.

### Signing (later, not in this work)

The package job is laid out as separate steps so signing slots in without moving anything:

1. publish the app folder;
2. **sign** `Matinee.exe` and Matinee's own DLLs (empty step for now);
3. zip; compile the setup with a **pre-signed uninstaller** (Inno's `SignedUninstaller=yes` with
   `SignedUninstallerDir`; empty for now, so Inno uses an unsigned one);
4. **sign** the setup exe (empty step for now);
5. upload.

SignPath signs files on its own service (upload an artifact, get the signed one back) rather than through a local
`signtool` call during the Inno compile, which is why the uninstaller is signed separately rather than through Inno's
`SignTool=` directive. The release job hashes whatever the package job produced, so signed files flow into the
manifest unchanged. The ECDSA manifest signature is independent of Authenticode and stays either way.

### Removed

- `src/Matinee.Updater` and `tests/Matinee.Updater.Tests`, entirely.
- From `src/Matinee.Update`: `FolderSwap`, `Staging` (except the package size/hash check, which moves to the
  download code), `InstallFolder` (except the writable probe and temp-folder detection the app still uses),
  `SetupBundle`, `UpdaterArgs`, and anything else only the updater used. `FileList` stays if the build tool uses it.
- From `src/Matinee.App/Updates`: `UpdaterLauncher` becomes a setup launcher.
- The Native AOT publish of the updater, its ILCompiler pin (deferred item 1), and the C++ build tools need.
- The self-updater deferred note: items that were only about removed code are marked done ("removed by the Inno
  installer plan"), not deleted.

## Left to the builder

- How the app tells it's installed vs portable, within the rule above.
- How Matinee's relaunch switch is passed to and read by setup (`[Code]` checking a custom command-line parameter, a
  `[Run]` entry with `runasoriginaluser`).
- How metered connections are detected from `net10.0` (e.g. the `INetworkCostManager` COM interface).
- Detecting session end vs a normal close in Avalonia, and telling Restart Manager's close request (it sends
  `WM_QUERYENDSESSION` with `ENDSESSION_CLOSEAPP`) apart from a real shutdown, so that request closes Matinee cleanly
  and is never mistaken for either a shutdown or a user close.
- How the stale-file deletion is written (Pascal `[Code]` reading both lists, or `[InstallDelete]` entries generated
  by the build).
- Retry/timeout numbers, banner styling (existing notice style), log messages.
- How the pinned Inno download is cached on the runner.
