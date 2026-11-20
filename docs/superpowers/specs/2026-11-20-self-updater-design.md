# Self-updater — design

## Intent

Installed copies of Matinee should pick up new releases on their own, so nobody downloads and unzips a release by hand
again. The owner wants this working before the GitHub repository goes public. The repo is private for now, so the
updater is developed and tested against a local update source, and starts working against GitHub once the repo is
public.

The release job already writes a signed manifest (`release.json` + `release.json.sig`) and signed checksums
(`SHA256SUMS.txt` + `.sig`), with ECDSA P-256 / SHA-256 signatures checked against `build/release-signing.pub.pem`
(see `build/Matinee.Build/ReleaseAssets.cs`). This design is the consumer of that work.

Success: the owner installs Matinee once with the setup exe (or unzips it anywhere), and from then on a banner offers
each new release, one click installs it and Matinee comes back on the new version. A copy in a folder that needs admin
rights updates the same way, after one Windows admin (UAC) prompt.

## Goals

- The app checks for updates and offers them in a banner; one click downloads, installs and restarts.
- A separate updater executable does the install, so files can be replaced while Matinee isn't running.
- Every update is verified against the signed manifest before anything is replaced: by the app before it hands off,
  and again by the updater itself.
- Install anywhere. Any copy updates in place, wherever it lives, including one unzipped by hand.
- A folder that needs admin rights to write gets a UAC prompt for the file swap only. Matinee itself never runs elevated.
- A failed update leaves the previous version working.
- A setup exe for the first install, which is the updater in install mode. Install and update share one code path.
- An installed-apps entry (Settings → Apps) with Uninstall.
- Shared core designed so macOS and Linux add an install step each later, without changing the manifest or the core.

## Non-goals

- macOS and Linux updaters. Only the seam for them (see Platform seam).
- Installing for all users on a machine. Shortcuts and the installed-apps entry are per user, even if the folder is in
  Program Files. The owner accepted this trade-off.
- Delta updates. Every update downloads the full package.
- Background download or install-on-exit. Nothing happens until the user clicks.
- Authenticode code signing of the exes (SmartScreen will warn on the first run of an unsigned setup exe). A later
  concern, needing a certificate.
- Release channels (beta/stable), forced updates, update scheduling settings.
- Finding unzipped copies that were never installed with setup (see Setup mode). The owner decided this.

## Anti-goals

- Matinee running as admin, for any reason. That would put the network client and libmpv, which parses media from the
  server, behind admin rights, and an over-the-shoulder admin password would run it as another user with that user's
  settings and sign-in.
- A half-replaced install folder. An update either lands whole or the previous version stays.
- Trusting anything the updater is told: arguments, the app's word that it verified the package, or the transport.
- The update banner showing during playback.
- A new third-party dependency (Velopack, WiX, Inno Setup, InstallShield and the like). The owner ruled these out.

## Constraints

- Windows only for now; the app is a self-contained, ReadyToRun `win-x64` folder zipped as
  `Matinee-<version>-win-x64.zip` (`build/Matinee.Build/Publish.cs`). .NET 10.
- `release.json` (schema 1) holds `version`, `tag` and, per platform, `file`, `size`, `sha256`. It doesn't change.
- Settings, sign-in and diagnostics live in `%LOCALAPPDATA%\Matinee` (the app's data directory). Nothing writes into
  the install folder, so replacing the folder whole loses nothing.
- v0.6.0 shipped without an updater. Anyone on it updates by hand once, to the first version that has one.
- The project keeps Windows CI runners to the jobs that need them. Updater logic that isn't Windows-specific (feed,
  verification, version rules, swap planning) is tested cross-platform; the Windows-only parts (task dialog, UAC,
  registry, shortcuts, the real swap) get manual checks by the owner, written into the deferred note.

## Approaches

- **A. Our own updater (picked).** A small Native AOT `Matinee.Updater.exe` in the package, with the Windows task dialog
  as its UI and the setup exe being the same updater with the package built in. It reuses the signed `release.json`
  exactly as it is and keeps today's folder layout. Cost: we write and test the swap, rollback and elevation ourselves,
  and each future OS needs its own install step.
- **B. Velopack.** Much less code, delta updates, macOS and Linux packaging included. But it brings its own folder
  layout (`Update.exe` + `current\`), its own release feed and CI step (the signed `release.json` would go unused or be
  bolted on), and doesn't document the "elevate only for a protected folder" behaviour this design depends on. Rejected
  by the owner: no new dependency for this.
- **Dropped: Matinee updating itself with no separate exe.** The exe can't run outside its ~100 MB self-contained
  folder, so "copy yourself to temp and swap" doesn't work.

The installer was also weighed: a custom setup (the updater in install mode) against an installer toolkit (WiX, Inno,
InstallShield). The owner picked custom: no extra dependency, and install and update share a code path.

## Design

### Pieces

- **Shared update library** (new, e.g. `src/Matinee.Update`), referenced by the app and the updater, trim- and
  AOT-compatible: reads and verifies `release.json` against the embedded public key, compares versions, verifies a
  downloaded package against the manifest's size and SHA-256, and holds the update-source abstraction. The committed
  `build/release-signing.pub.pem` is embedded at build time; it is the only key trusted.
- **`Matinee.Updater.exe`** (new project, Native AOT, `win-x64`, a few MB), shipped in the package next to `Matinee.exe`.
  Modes: update, elevated swap, setup, uninstall. UI is the Windows task dialog (`TaskDialogIndirect`: text, progress
  bar, buttons, one checkbox) and the standard folder picker (`IFileOpenDialog` with `FOS_PICKFOLDERS`). No UI framework.
- **The app**: update check, banner, download and verification, hand-off to the updater, Settings → About additions.
- **Build and release**: publish the updater into the package, build the setup exe, list it in the signed checksums,
  upload it.

### Update source

- Default: `https://github.com/mtfarkas/matinee/releases/latest/download/` — `release.json`, `release.json.sig`, and the
  package named in the manifest are fetched from there. No GitHub API calls, so no rate limits and no token.
- While the repo is private the default returns 404, and the check fails silently (see Checking). Nothing breaks.
- For development and testing, an environment variable (`MATINEE_UPDATE_SOURCE`) overrides the source with another base
  URL (e.g. `http://localhost:8080/`) or a local folder path. Not a user setting.
- The source is untrusted. Everything fetched from it is verified; a source can withhold updates but can't install
  anything that isn't signed.

### Checking

- On startup (after the home page is up, not on the startup path) and then every 24 hours while Matinee is open.
- Fetch `release.json` and `.sig`, verify the signature, and offer the update only if the manifest's `version` is newer
  than the running version (semantic version comparison; the running version is the informational version without the
  `+commit` suffix, as Settings → About shows today) and the manifest has a package for this platform.
- A failed automatic check (offline, 404, bad signature) does nothing visible; it's logged where the app logs today, if
  anywhere. A manual check from Settings → About reports the result: "Matinee is up to date (0.7.0).", "Couldn't check
  for updates." or the banner appearing.
- A bad signature is never shown as "up to date".

### Banner

Shows on the browsing pages, never in the player. Lives in the shell, so it survives navigation. States:

| State | Text | Actions |
|-------|------|---------|
| Available | "Matinee 0.7.0 is available." | **Update now** (with the UAC shield when admin is needed: "Update now (needs admin)"), **Later** |
| Downloading | "Downloading Matinee 0.7.0… 42%" | **Cancel** |
| Running from a zip | "Matinee 0.7.0 is available. Extract Matinee from the zip to update it." | **Later** |
| Shared folder | "Matinee 0.7.0 is available. Move Matinee into a folder of its own to update it." | **Later** |
| Failed | "Couldn't download the update." / "The update didn't pass its check." | **Retry**, **Later** |

- **Later** hides the banner until the next launch (also for that version).
- Running from a zip: the app's folder is inside the user's temp directory (Explorer runs an exe from a zip by
  extracting to temp, and deletes it afterwards). Detection rule is the builder's: at least "the install folder is
  under `%TEMP%`".
- Needs admin: the install folder, or its parent (the swap renames the folder), isn't writable by the current user.
  Probe by trying to create and delete a file, not by reading ACLs.
- "Update now" while a video is playing can't happen (the banner isn't shown there). If the user opens the player
  while downloading, the download continues and the hand-off waits until they're back on a browsing page.

### What counts as a Matinee folder

The swap renames and deletes a whole folder, so it must only ever touch a folder that holds Matinee and nothing else.
Today's zip has its files at the root, so "Extract here" into a shared folder like `Downloads` or `D:\Apps` is
possible. (My call, from the builder check; the owner can override.)

- **The package carries its own file list.** Publish writes `matinee-files.txt` into the package: every file's relative
  path. The updater, setup and uninstall read the list from the *installed* folder.
- **A folder is a Matinee install** when it has `Matinee.exe` and `matinee-files.txt`, and every file in it is on that
  list. Files the app creates in its own folder (none today) would be added to an allow-list here.
- **Not a clean Matinee folder** (other files mixed in, or no list, as in 0.6.0 and earlier): no update. The banner says
  "Matinee 0.7.0 is available. Move Matinee into a folder of its own to update it." with **Later**. The updater checks
  this again itself, and refuses with the same message.
- **The zip gets a top-level `Matinee\` folder**, so "Extract here" gives a folder of its own. `Publish.cs`, the README
  and the setup payload follow.
- **Uninstall** deletes only the files on the list, then removes the folder if it's empty, so it never deletes anything
  it didn't install.
- **Setup pointed at a folder** that is a Matinee install but has no installed-apps entry adopts it: updates it in place
  (if older) and registers it. A non-empty folder that isn't a Matinee install is refused ("Pick an empty folder").

### Already elevated, or several windows

(My calls, from the builder check.)

- **Setup or uninstall started with "Run as administrator"** (or over-the-shoulder as another user): refuse, with
  "Run setup normally. It asks for admin rights itself if the folder needs them." Otherwise the shortcuts, the HKCU entry
  and the default folder would land in the admin's profile, and "Open Matinee" would start Matinee elevated.
- **Matinee itself run as admin by the user:** the updater it starts is elevated too, and the relaunch is as well. That
  was the user's choice; the updater doesn't try to drop rights.
- **Several Matinee windows** (the app doesn't prevent a second copy): the updater waits for every `Matinee.exe`
  running from the install folder, not only the pid it was given. If others are still open after the timeout:
  "Close the other Matinee windows to finish updating." with Retry / Cancel. Only one hand-off runs at a time: the app
  takes a named lock (per install folder) before it starts the updater, and a second window that finds it taken does
  nothing.

### Download and hand-off (app)

1. Download the platform's package into `%LOCALAPPDATA%\Matinee\updates\<version>\`, with progress, cancellable.
   Abort if the size exceeds the manifest's `size`. Verify size and SHA-256 against the verified manifest. Keep the
   `release.json` and `.sig` next to it.
2. Copy `Matinee.Updater.exe` from the install folder to a fresh temp folder and start it from there (so the install
   folder holds no running exe and the new package can replace the updater too). Pass: the install folder, the staged
   package, manifest and signature paths, and the app's process id.
3. Save anything pending (settings writes in flight: `SettingsStore.FlushAsync` exists) and close normally.

### Update mode (updater)

1. Show nothing yet. Wait for the app's process to exit (by pid, timeout ~30 s; on timeout, tell the user Matinee is
   still running, with Retry / Cancel). Never kill it.
2. Verify again, independently: the manifest signature against the updater's embedded key, the package's size and
   SHA-256 against that manifest, the manifest's version newer than the version of `Matinee.exe` in the install folder
   (file version). This last rule stops an old, validly signed release from being replayed as a downgrade.
3. Extract the package to a staging folder next to the install folder (`<parent>\Matinee.new-<version>`; same volume,
   so the swap is a rename). Check it holds `Matinee.exe`.
4. Swap by renames: install folder → `<parent>\<name>.old-<oldversion>`, staging → install folder name. Retry renames
   briefly (antivirus and the search indexer hold files for a moment after exit). If the second rename fails, rename
   the old folder back.
5. Start the new `Matinee.exe`, not elevated. If it exits with an error within a few seconds, roll back (swap the old
   folder back), start the old version, and say the update failed. What counts as "started" is the builder's call
   within this rule.
6. On success, delete the old folder and `%LOCALAPPDATA%\Matinee\updates\`, update the installed-apps entry's version
   if the entry's install location is this folder, and exit.
7. A progress dialog ("Updating Matinee…") appears only if the work runs past about half a second. Errors appear as a
   task dialog with what happened and that the previous version is still in place.

### Elevated swap

When the install folder or its parent isn't writable:

- The updater (running normally) starts a second copy of itself with `runas` (UAC prompt) in elevated-swap mode, which
  does steps 2–4 (verify, extract, swap) and exits with a result code. It verifies on its own; it doesn't trust the
  outer updater.
- The outer updater, which never had admin rights, starts the new Matinee normally (step 5), so the app is never
  elevated.
- Rollback after a failed start needs a second elevated helper (a second prompt). Acceptable: it only happens on failure.
- The old folder isn't deleted in the admin case (that would need another prompt). The next elevated swap deletes old
  `.old-*` folders it finds next to the install folder.
- UAC declined: say the update wasn't installed, start the current Matinee again, and the banner offers it again next
  launch.

### Setup mode

The release gets one more asset, `Matinee-<version>-win-x64-setup.exe`: the updater with the package zip built in
(appended to the exe, with a small trailer the updater reads; the format is the builder's). Running it:

1. Look up the installed-apps entry (`HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\Matinee`). If it exists
   and its install folder still exists: "Update Matinee 0.6.1 to 0.7.0 in C:\…" — the same update path as above, with
   the built-in package as the staged package. If the installed version is the same or newer, say so and offer Open.
2. Otherwise: "Install Matinee 0.7.0 / To: %LOCALAPPDATA%\Programs\Matinee", a "☐ Add a desktop shortcut" checkbox,
   and **Change folder…** / **Install** / **Cancel**. Install shows the shield when the chosen folder needs admin, and
   uses the elevated swap for the file work. A chosen folder that exists and isn't empty and isn't a Matinee install is
   refused ("Pick an empty folder").
3. Progress, then "Matinee is installed." with **Open Matinee** / **Close**.
4. Writes: the Start menu shortcut, the optional desktop shortcut, and the installed-apps entry (display name, version,
   publisher, install location, icon, estimated size, uninstall command = the updater in uninstall mode, no modify or
   repair). All per user, under HKCU and the user's Start menu, even for a Program Files folder.

The setup exe carries the release's signed `release.json` and verifies its built-in package against it before
installing. The release's `SHA256SUMS.txt` (signed) covers the setup exe as a whole, so a downloaded setup exe can be
checked by hand.

Unzipped copies that were never installed aren't found by setup: it offers a fresh install, and the old copy keeps
working (both share `%LOCALAPPDATA%\Matinee`, so the new one starts signed in). The owner decided against tracking
where copies were last run from.

### Uninstall mode

Run from the installed-apps entry. If Matinee is running, ask to close it first (Retry / Cancel). Ask "Also remove
your settings and sign-in?" (checkbox, unchecked by default). Remove the shortcuts, the entry and the files on the
install's file list, then the folder if it's empty (with UAC if the folder needs it), and the data directory if asked. The updater deletes itself last, from a temp copy.

### Settings → About

Next to the version: **Check for updates**, with the result as described in Checking.

### Platform seam

The core (source, manifest verification, version rules, download and package verification, staging, waiting for the
app to exit) is platform-neutral. One interface covers what differs per OS: where the install lives and whether it's
writable, extract-and-swap, relaunch, shortcuts and registration, and the updater's UI. Windows is the only
implementation now. For later: macOS swaps the whole `.app` bundle (updater inside the bundle, copied out to temp);
Linux AppImage replaces the file at `$APPIMAGE`; a Flatpak or distro package turns the in-app updater off. The
manifest's per-platform entry stays the update package; first-install files (setup exe, `.dmg`) are extra release
assets the updater never reads.

### Build and release

- `Publish.cs`: publish `Matinee.Updater` (Native AOT, win-x64) into the package folder, and check it's there. Write
  `matinee-files.txt`, and zip with a top-level `Matinee\` folder.
- `ReleaseAssets.cs` (the `release-assets` command, in the release job) builds the setup exe after it signs
  `release.json`, from the updater inside the package zip plus the zip and the signed manifest, so setup verifies its
  package exactly as an update does. Then it writes `SHA256SUMS.txt` over the zips and the setup exes, and signs it.
  `release.json` is unchanged. (Settled while planning: the manifest only exists in the release job, so the setup exe
  is built there rather than in the package job.)
- `release-please.yml`: upload the setup exe with the other assets.
- README: replace "To update, replace the folder… There's no auto-update in v1." with how to install (setup exe or
  zip) and how updates work, including the one-time manual update from 0.6.0.

## Left to the builder

- Project and type names, the hand-off argument format, and how the shared library is split.
- How "the new version started" is detected for rollback, within the rule in Update mode step 5.
- The setup exe's payload format, and whether it also carries the signed manifest.
- Retry counts and timeouts for renames and for waiting on the app's exit.
- Whether the build tool reuses the shared library's verification code.
- Where the update check logs, if the app logs anywhere.
- Banner styling, within the app's existing notice style.
