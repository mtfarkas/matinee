# Public release prep — deferred items and owner checks

**Status:** in progress (plan `docs/superpowers/plans/2026-11-20-public-release-prep.md`, branch
`feat/public-release-prep`). Open: everything below unless marked done.

## For the owner: personal details in tracked files (Task 10)

A secrets scan (gitleaks, full history of 251 commits plus the working tree) found **no leaks**. The home-server
addresses (`pi.local`, `192.168.1.10`, `*.tailnet.ts.net`) and your first name as the test user (`"mate"`) were
replaced with neutral examples (`jellyfin.example.com`, `192.0.2.10`, `"alex"`), including the login box's placeholder
text. Git history keeps the old values (agreed: no history rewrite).

Still in tracked files, harmless as far as I can tell. They're your call; nothing was deleted:

1. **Your name**: `LICENSE:3` copyright line (needed), the GitHub handle `mtfarkas` in URLs (public anyway), and
   "Máté-PC" as a sample non-ASCII PC name in `src/Matinee.Jellyfin/JellyfinHttp.cs:60` and
   `tests/Matinee.Jellyfin.Tests/JellyfinAuthenticatorTests.cs:101`. Fix idea if you'd rather not: swap for another
   accented name.
2. **Your setup**: the server is a Raspberry Pi with trickplay off (`README.md:6`, `docs/superpowers/specs/2026-11-17-matinee-design.md:10,41`,
   `docs/superpowers/plans/2026-11-17-matinee-browsing.md:28`, several QoL/preview specs and notes).
3. **Your test titles**: "Let You Down" and "Sol Levante" in the QoL/preview plans and specs and in this round's
   playback matrix.

No machine paths (`D:\mt`, `C:\tmp\…`, `C:\Users\…`) or keys are tracked; the only `.pem` is
`build/release-signing.pub.pem` (public). `lib/` and `artifacts/` are untracked.

## For the owner: updater and preview triage (Task 11) — PROPOSED, waiting for approval

Criteria: **fix before public** when a stranger would run into it, or it's a security or data-loss concern; otherwise
**fine for public**. The approved "fix" items get their own plan and PR, on a branch from `main`.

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
- 45: a crafted setup exe can make setup allocate a lot of memory and fail; no worse than running any exe a
  stranger hands you.
- 50: a leftover unsigned setup exe could be uploaded; CI builds the release folder from scratch, so it can't happen there.
- 69: Authenticode signing would break setup; releases aren't signed (your decision).
- **15: two small checks left for you** (not code): run `Matinee.Updater.exe` with no arguments (expect a dialog
  saying `Run Matinee to update it.`), and in setup pick a non-empty folder with Change folder… (expect
  `Pick an empty folder.` and the page again).

### Seek-bar previews note (`2026-11-21-fixed-slot-previews-deferred.md`)

**Fix before public (proposed):**
- **6. Server trickplay tiles: hovering at a sheet edge decodes ~23 MB sheets back and forth.** Your server has
  trickplay off, but many strangers' servers have it on, and this path has never run against a real server.

**Fine for public (proposed):** 1 (a retry ignores the buffer gate; still at most 2 grabs), 2 (a resting pointer
waits for the next move), 3 (empty 0-byte folders), 4 and 5 (a rare unreadable or undecodable thumbnail), 7 (30–60 MB
held until the video ends).
