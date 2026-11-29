# Public release prep — deferred items and owner checks

**Status (2026-11-29):** public; see the checklist's progress line at the end. **Status (2026-11-21):** open: the five approved "fix before public" items (own plan and PR, below), and item 15's two
checks for the owner (both are steps of the go-public checklist at the end of this note). The final review ran on
2026-11-21; its fixes and deferred minors are below. Done: repo hygiene, relicense to
GPL-3.0-or-later, README/CONTRIBUTING/SECURITY/issue forms, the libmpv capability check. Dropped (owner's decision):
building libmpv ourselves, see below.

## Decision: ship shinchiro's libmpv, no build of our own (2026-11-21)

The own-build work (plan Tasks 2–8) was reverted after a day of fixing upstream packages before a single stock build
finished; the owner judged it overkill for a hobby project. Matinee keeps shipping shinchiro's prebuilt 20261111 DLL,
like the other Windows players surveyed (`2026-11-21-libmpv-packaging-survey.md`). What was learned, in case it's ever
picked up again: the recipe needs its unpinnable fetches removed (rustup/subrandr, cppwinrt's Windows.winmd, mpv-release),
its `force_rebuild_git` taught about commit checkouts, `GIT_REMOTE_NAME`/`GIT_RESET` stripped from pinned targets, GNU
tarballs moved off ftp.gnu.org, and branches pinned as of the recipe's build date, not today; the commits are in the
history of `feat/public-release-prep` (`66e1feb`..`5a0f664`, reverted).

- **Accepted risk (open by choice):** `THIRD-PARTY-NOTICES.md` (libmpv → Source code) points to mpv's and FFmpeg's exact
  commits and keeps copies of mpv's source and the recipe in the deps release, but says plainly that the other bundled
  libraries' exact revisions aren't recorded. Strict GPL compliance would need them. Nothing a user notices. Fix idea,
  if it ever matters: a Windows build that records its revisions, or the own-build path above.
- **The capability check stays** (`LibmpvCapabilityTests`, `build/libmpv/baseline.json`): it's the gate for any future
  libmpv bump.
- **Old releases need not be deleted** any more (that was only because of this DLL).
- **WSL Ubuntu** on the owner's PC was set up for the build (build packages, .NET SDK, gitleaks, `/bin/sh` → bash).
  The build's work dir (8.1 GB) was deleted; the distro stays. The owner can keep it or remove it with
  `wsl --unregister Ubuntu-24.04`.

## For the owner: personal details in tracked files (Task 10)

A secrets scan (gitleaks, full history of 251 commits plus the working tree) found **no leaks**. The home-server
addresses (`pi.local`, `192.168.1.10`, `*.tailnet.ts.net`) and your first name as the test user (`"mate"`) were
replaced with neutral examples (`jellyfin.example.com`, `192.0.2.10`, `"alex"`), including the login box's placeholder
text. Git history keeps the old values (agreed: no history rewrite).

Still in tracked files, harmless as far as I can tell. They're your call; nothing was deleted:

1. **Your name**: the copyright line in the README's License section (needed), the GitHub handle `mtfarkas` in URLs
   (public anyway), and "Máté-PC" / "Mate-PC" as a sample non-ASCII PC name in
   `src/Matinee.Jellyfin/JellyfinHttp.cs:60`–`:61` and `tests/Matinee.Jellyfin.Tests/JellyfinAuthenticatorTests.cs:101`, `:106`. Fix idea if you'd rather not: swap for another
   accented name.
2. **Your setup**: the server is a Raspberry Pi with trickplay off (`README.md:6`, `docs/superpowers/specs/2026-11-17-matinee-design.md:10,41`,
   `docs/superpowers/plans/2026-11-17-matinee-browsing.md:28`, several QoL/preview specs and notes).
3. **Your test titles**: "Let You Down" and "Sol Levante" in the QoL/preview plans and specs and in this round's
   playback matrix.

No machine paths (`D:\mt`, `C:\tmp\…`, `C:\Users\…`) or keys are tracked; the only `.pem` is
`build/release-signing.pub.pem` (public). `lib/` and `artifacts/` are untracked.

## Updater and preview triage (Task 11) — APPROVED by the owner on 2026-11-21, as proposed

Criteria: **fix before public** when a stranger would run into it, or it's a security or data-loss concern; otherwise
**fine for public**. The approved "fix" items get their own plan and PR, on a branch from `main` (not done in this
round; open until that PR merges). **Fixed on `fix/pre-public-updater-preview`** (plan
`docs/superpowers/plans/2026-11-21-pre-public-fixes.md`); its manual Windows checks are in
`2026-11-21-pre-public-fixes-deferred.md`.

### Self-updater note (`2026-11-20-self-updater-deferred.md`)

**Fix before public (proposed):**
- **8. Package time-of-check/time-of-use gap**: the elevated helper hashes the user-writable zip, then opens it
  again to extract. Another program running as the same user could swap the zip in between and get files of its choice
  installed with admin rights into Program Files. Security.
- **14. Same gap in the elevated `remove-files` step** (uninstall): a same-user program could redirect a delete through
  a swapped subfolder. Security.
- **19. `runas` without `SEE_MASK_NOZONECHECKS`**: every stranger downloads the setup exe from the internet, so
  installing into Program Files may show a security warning *and then* UAC. Two prompts on first contact.
- **53. The update banner covers the top of the page** (a title or the search box) until "Later". Every stranger
  sees it at each update.

**Fine for public (proposed), with reasons:**
- 1, 60: build-machine concerns (ILCompiler pin, C++ workload); users never see them.
- 4, 6, 9, 22, 24–27, 29, 30, 33, 37, 38, 43, 44, 46, 49, 51, 52, 57, 58, 71: code quality and test gaps; nothing a
  user notices.
- 7, 34, 35, 36, 47, 48, 56: rare failure paths (an unreadable result file, a failed second move, a registry error, a
  flush exception); each has a recovery (the `.old-*` folder stays, running it again works) and none loses data.
- 11, 40, 42: leftovers of a few MB to a few hundred MB on disk; harmless.
- 12, 41: setup's update path doesn't watch the new version start; matters only for a broken release, and the
  banner's update path (what most people use) does.
- 13, 17, 20, 21, 54: wording and dialog details (no "uninstalled" message, Esc on the error dialog, the banner on
  the sign-in page); harmless.
- 16, 18: dialog focus with no owner window, and waiting on an elevated Matinee (Matinee never runs elevated); your
  run didn't hit either.
- 28, 31, 39: developer-only override, short temp paths, a user folder named exactly like a leftover *and* holding
  `matinee-files.txt`; theoretical.
- 32: a junction inside the install folder; uninstall already refuses to delete through links.
- 45 (**Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`).) a crafted setup exe can make setup allocate a lot of memory and fail; no worse than running any exe a
  stranger hands you.
- 50: a leftover unsigned setup exe could be uploaded; CI builds the release folder from scratch, so it can't happen there.
- 69 (**Removed** by the Inno installer plan (`docs/superpowers/plans/2026-11-27-inno-installer.md`).) Authenticode signing would break setup; releases aren't signed (your decision).
- **15: two small checks left for you** (**Removed** by the Inno installer plan, `docs/superpowers/plans/2026-11-27-inno-installer.md`) (not code): run `Matinee.Updater.exe` with no arguments (expect a dialog
  saying `Run Matinee to update it.`), and in setup pick a non-empty folder with Change folder… (expect
  `Pick an empty folder.` and the page again).

### Seek-bar previews note (`2026-11-21-fixed-slot-previews-deferred.md`)

**Fix before public (proposed):**
- **6. Server trickplay tiles: hovering at a sheet edge decodes ~23 MB sheets back and forth.** Your server has
  trickplay off, but many strangers' servers have it on, and this path has never run against a real server.

**Fine for public (proposed):** 1 (a retry ignores the buffer gate; still at most 2 grabs), 2 (a resting pointer
waits for the next move), 3 (empty 0-byte folders), 4 and 5 (a rare unreadable or undecodable thumbnail), 7 (30–60 MB
held until the video ends).

## Final review (2026-11-21, fresh reviewer on the whole branch): "ready with fixes"

Fixed on this branch:
- The release-body note (`build/Matinee.Build/ReleaseNotes.cs`) said "its source is in the deps release"; it now says
  that release holds mpv's source and the recipe, and points to THIRD-PARTY-NOTICES.md (test
  `ReleaseNotesTests.NoteClaimsOnlyWhatTheDepsReleaseHolds`).
- A libmpv bump had no check for subtitle decoders (mpv doesn't report them): CONTRIBUTING's bump steps and
  `build/libmpv/README.md` now say to play each subtitle format by hand; the test comments point there.
- The README said the updater checks `SHA256SUMS.txt`'s signature; it checks `release.json`'s and the package hash in it.
- Wrong line references and file names in this note's personal-details list.

Deferred (open):
1. **`GetMapList` gives up on the whole list when any value isn't a string.** `src/Matinee.Mpv/Native/MpvHandle.cs`
   (the `value.Format != MpvFormat.String` return). What you'd notice: if a future mpv adds a non-string field to
   `decoder-list`, the capability test fails with "decoder-list unreadable" instead of a real difference. Fix: skip
   non-string values.
2. **`GetMapList`'s test covers one null case** (a flag), not an array of strings. `tests/Matinee.Mpv.Tests/MpvHandleTests.cs`
   (`GetMapListReadsDecoderList`). Nothing a user notices. Fix: also assert `GetMapList("demuxer-lavf-list")` is null.
3. **The "or later" grant is stated in the README and the notices only**; `LICENSE` is the bare GPL-3.0 text (no
   SPDX headers, a ruled choice). Legally fine, since the README ships in the package. Fix idea: a one-line
   "Copyright … GPL-3.0-or-later" at the top of THIRD-PARTY-NOTICES.md or a `COPYRIGHT` file.
4. **The bodies of the existing releases** (v0.4.1, v0.5.0, v0.6.0) still carry the old "its source is in the
   deps-libmpv-20261111 release" line, since they're no longer being deleted. What a visitor would notice: that claim
   on old release pages. Fix: edit those three bodies on GitHub to the new wording, or delete the old releases after all.

## Go-public checklist (for the owner, in order)

**Progress (2026-11-29):** the repository is **public**. Done: 1 (PRs #17, #18), 2 (installer checks, PR #55), 4
(v0.12.1 has every asset), 5, 6, 7 (still on), 8 (v0.12.1 is Latest; the anonymous `releases/latest` API and
`release.json` download both answer 200). 9 in part: a ruleset named `main` (id 28330761) requires a PR and the `ci` check, and blocks force pushes
and deletion; no bypass, not "up to date with main" (so Renovate PRs don't rebase each other). 9's auto-merge half followed
the same day: the repo allows auto-merge, and Renovate's patches use it (`platformAutomerge`). Open: 3 (screenshots,
issue #38; the README's Screenshots heading is empty until then), 10. Secret scanning and push protection were turned on the same day. Also open: SignPath signing (`2026-11-27-inno-installer-deferred.md` item 27), which needed the repo public first.

1. **Merge this branch** (`feat/public-release-prep`) and the follow-up PR with the five approved fixes.
2. **Run item 15's two checks** (**Removed** by the Inno installer plan, `docs/superpowers/plans/2026-11-27-inno-installer.md`; now see `2026-11-27-inno-installer-deferred.md` items 18 and 20) (self-updater note) on a published `Matinee.Updater.exe`: no arguments → "Run Matinee
   to update it."; setup → Change folder… → a non-empty folder → "Pick an empty folder." and the page again.
3. **Take the screenshots** listed in the README's Screenshots comment (Home, a show's page, the player with its
   controls, a seek-bar preview, Settings), put them in `docs/screenshots/` and link them from the README.
4. **Let release-please cut the first public release** (merge its release PR) and check the release has the zip, the
   setup exe, `release.json`, `SHA256SUMS.txt` and their `.sig` files.
5. **Make the repository public**: Settings → General → Danger Zone → Change visibility.
6. **Turn on private vulnerability reporting** (Settings → Code security), which `SECURITY.md` points to.
7. **Check** Settings → Actions → General → "Allow GitHub Actions to create and approve pull requests" is still on.
8. **Mark the release Latest** if it isn't, so the in-app updater finds it.
9. **Optional, now that it's free on a public repo:** branch protection on `main` requiring the `ci` check, and
   auto-merge; and revisit the "Windows runners only where needed" rule (Actions minutes are free for public repos).
10. **Optional, outward-facing:** a name check, getting listed (Jellyfin's clients page, awesome-jellyfin), an
    announcement.
