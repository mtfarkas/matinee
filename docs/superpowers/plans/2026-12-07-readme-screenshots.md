# README Screenshots Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A throwaway Jellyfin "screenshot lab" in Podman, filled with a realistic library, so the owner can take the
five README screenshots of issue #38 without their real server.

**Architecture:** One PowerShell script (`build/screenshots/lab.ps1`) builds a hard-linked fake library from a title
list, runs a pinned Jellyfin container, finishes Jellyfin's first-run wizard and library setup through its HTTP API,
and seeds watched / resume states. The owner signs in from Matinee and captures the shots by hand. A build test keeps
the title list well-formed and the README's screenshot links valid.

**Tech Stack:** PowerShell 7 (`pwsh`), Podman (Windows, WSL machine), Jellyfin server image, xUnit (`Matinee.Build.Tests`).

**Spec:** `docs/superpowers/specs/2026-12-07-readme-screenshots-design.md`

## Global Constraints

- The source video (Sol Levante) is never copied into, or committed to, the repo; only the script, `titles.json`,
  `build/screenshots/README.md` and the five PNGs under `docs/screenshots/` are.
- The lab lives outside the repo: default `%LOCALAPPDATA%\matinee-screenshot-lab` (`-LabRoot` overrides).
- Library files are hard links to the source; on a cross-drive source the script stops with a message naming
  `-LabRoot`. It never falls back to copying.
- Jellyfin image pinned to an exact tag (latest stable 10.11.x at build time), never `latest`.
- Server `http://localhost:8096`; demo user name `demo`. No personal data (machine name, Windows user name, email)
  anywhere in the lab, the script output, or the shots.
- No app code changes, no demo mode, no AI-generated content.
- Screenshot files: `docs/screenshots/home.png`, `series.png`, `player.png`, `seek-preview.png`, `settings.png`.
- README credit line, exact: `Video frame from *Sol Levante* © Netflix, CC BY 4.0. Posters and artwork belong to
  their owners and come from TMDB through Jellyfin.`
- Text files: UTF-8 without BOM, CRLF kept where the repo's files use it (match neighbours).

## Review Focus

- Source on a different drive than the lab root → clear stop naming `-LabRoot`, nothing half-built — checked by hand
  in Task 2 Step 6.
- Running `lab.ps1` twice (lab already up) → it reuses the container and library and doesn't duplicate libraries or
  fail on the finished wizard — checked by hand in Task 2 Step 6.
- `podman` not on PATH (true in a session started before Podman was installed) → found in
  `%LOCALAPPDATA%\Programs\Podman`; a stopped Podman machine is started — checked by hand in Task 2 Step 5.
- A title whose name contains a character invalid in Windows paths (`:` as in "Mission: Impossible") → rejected by
  the `titles.json` test, not a broken folder — pinned in Task 1.
- Scan still running when the script seeds watched/resume states → items not found yet; the script waits for the
  scan to finish first — checked by hand in Task 2 Step 5.

---

### Task 1: Title list and its test

**Files:**
- Create: `build/screenshots/titles.json`
- Create: `tests/Matinee.Build.Tests/ScreenshotLabTests.cs`

**Interfaces:**
- Produces: `titles.json` shape, consumed by Task 2:
  ```json
  {
    "movies": [ { "title": "Dune", "year": 2021, "state": "watched" } ],
    "shows":  [ { "title": "Severance", "year": 2022, "seasons": [9, 10],
                  "watchedThrough": "S01E09", "resume": "S01E10" } ]
  }
  ```
  `state` is optional: `"watched"` or `"resume"`. `seasons[i]` = episode count of season `i+1`, matching TMDB.
  `watchedThrough` / `resume` optional, `SxxEyy` form.

- [ ] **Step 1: Write the failing tests** in `ScreenshotLabTests` (parse with `System.Text.Json`):
  - `TitlesFileParses`: file exists; `movies` has 15–25 entries, `shows` has 3–4.
  - `TitleNamesAreValidFolderNames`: every `title` has none of `<>:"/\|?*`, no trailing dot or space.
  - `TitlesAreUnique`: no two entries share `title` + `year`.
  - `ShowsHaveSeasons`: every show has ≥1 season, every count 1–30; `watchedThrough` / `resume` (when present)
    match `^S\d{2}E\d{2}$` and fall inside the season list.
  - `MovieStatesAreKnown`: `state` absent, `"watched"` or `"resume"`; at least 2 of each across the list.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.Build.Tests --filter ScreenshotLabTests` — expect FAIL (file missing).
- [ ] **Step 3: Write `titles.json`**: ~20 well-known movies with strong, varied posters (mix of genres, decades,
  animation), 3–4 shows with episode counts taken from TMDB (keep to 1–2 seasons each). Avoid colons in titles
  (Jellyfin matches "Mission Impossible - Fallout" fine). Mark 3–4 movies watched, 2–3 resume; each show gets a
  `watchedThrough` so Next Up fills, and one show a `resume`.
- [ ] **Step 4: Run** the same filter — expect PASS.
- [ ] **Step 5: Commit** `feat(build): screenshot lab title list` (spec + plan go in this commit too).

### Task 2: `lab.ps1` and its README

**Files:**
- Create: `build/screenshots/lab.ps1`
- Create: `build/screenshots/README.md`

**Interfaces:**
- Consumes: `titles.json` (Task 1).
- Produces: `lab.ps1 -Source <path> [-LabRoot <dir>] [-Port 8096]` and `lab.ps1 -Remove [-LabRoot <dir>]`
  (two parameter sets). Container name `matinee-screenshot-lab`. Demo password: generated on first run, saved to
  `<LabRoot>\demo-password.txt`, printed with the address at the end.

Verify every endpoint below against the pinned image's `/api-docs/openapi.json` before relying on it; names have
moved between Jellyfin versions.

- [ ] **Step 1: Podman + container.** Find `podman` (PATH, else `$env:LOCALAPPDATA\Programs\Podman\podman.exe`);
  if `podman machine inspect` says not running, `podman machine start`. If the container exists, start it; else
  `podman run -d --name matinee-screenshot-lab -p <Port>:8096 -v <LabRoot>\config:/config -v <LabRoot>\cache:/cache
  -v <LabRoot>\media:/media:ro jellyfin/jellyfin:<tag>`. Poll `GET /System/Info/Public` until 200 (timeout 120 s).
- [ ] **Step 2: Library.** Check `-Source` exists; check `Split-Path -Qualifier` of source and LabRoot match, else
  throw the `-LabRoot` message before creating anything. For each movie `media\Movies\<T> (<Y>)\<T> (<Y>).mkv`; each
  episode `media\Shows\<T> (<Y>)\Season <NN>\<T> S<NN>E<NN>.mkv`; `New-Item -ItemType HardLink`, skipping files that
  exist. Use `.mkv` only if the source is MKV, else keep the source's extension.
- [ ] **Step 3: First-run wizard (only when `StartupWizardCompleted` is false in `/System/Info/Public`).**
  `POST /Startup/Configuration` (`UICulture en-US`, `MetadataCountryCode US`, `PreferredMetadataLanguage en`);
  `GET /Startup/User` then `POST /Startup/User` (`demo` + password); `POST /Startup/RemoteAccess`
  (`EnableRemoteAccess true`, `EnableAutomaticPortMapping false`); `POST /Startup/Complete`.
- [ ] **Step 4: Sign in, libraries, scan, states.** `POST /Users/AuthenticateByName` with header
  `Authorization: MediaBrowser Client="Matinee screenshot lab", Device="lab", DeviceId="matinee-screenshot-lab",
  Version="1"`; then use `Token="…"` in that header. If `GET /Library/VirtualFolders` lacks them, add `Movies`
  (`collectionType=movies`, `/media/Movies`) and `Shows` (`tvshows`, `/media/Shows`). `POST /Library/Refresh`; poll
  `GET /ScheduledTasks` until the "Scan Media Library" task's `State` is `Idle` again (timeout 15 min, progress
  printed). Then look items up by name + year (`GET /Items?searchTerm=…&IncludeItemTypes=…&Recursive=true`) and set:
  watched → `POST /UserPlayedItems/{id}`; resume → user data `PlaybackPositionTicks` at 40 % of `RunTimeTicks`;
  show `watchedThrough` → every episode up to it watched; show `resume` → that episode at 40 %. Warn (don't fail)
  for a title Jellyfin didn't find.
- [ ] **Step 5: Run it for real** with the owner's Sol Levante path:
  `pwsh build/screenshots/lab.ps1 -Source <path>`. Expected: ends printing `http://localhost:8096`, `demo` and the
  password file path; the Jellyfin web UI at that address shows both libraries with real posters; Home has Continue
  Watching and Next Up. Sign in from Matinee (`dotnet run --project src/Matinee.App`) and check the same.
- [ ] **Step 6: Edge checks.** Run it a second time: no errors, still exactly two libraries, no duplicate states.
  Run with `-LabRoot` on a drive other than the source's: stops with the `-LabRoot` message, nothing created.
  `-Remove` (`podman rm -f` the container, then delete LabRoot — hard links only, the source file survives): after
  it, `podman ps -a` has no `matinee-screenshot-lab`, LabRoot is gone, and the source file still exists. Run the full
  lab again afterwards for Step 5's owner hand-off if `-Remove` was tested on the real lab.
- [ ] **Step 7: `build/screenshots/README.md`**: what the lab is; prerequisites (Podman, the Sol Levante file);
  the run command; capture steps (sign in to `http://localhost:8096` as `demo`, window 1600×1000, Alt+PrtScn or
  Snipping Tool window mode; the five shots and their file names from Global Constraints; for `player.png` pause on a
  colourful frame with controls showing; for `seek-preview.png` hover the seek bar); `-Remove` when done.
- [ ] **Step 8: Commit** `feat(build): screenshot lab script`.

### Task 3: Screenshots in the README

The five PNGs are captured by the owner (Task 2's README steps). This task starts when they are in `docs/screenshots/`.

**Files:**
- Modify: `README.md` (the `## Screenshots` section and its placeholder comment)
- Modify: `tests/Matinee.Build.Tests/ScreenshotLabTests.cs`

- [ ] **Step 1: Write the failing test** `ReadmeScreenshotsExist`: every `docs/screenshots/*.png` path linked in
  `README.md` exists, and all five names from Global Constraints are linked.
- [ ] **Step 2: Run** `dotnet test tests/Matinee.Build.Tests --filter ScreenshotLabTests` — expect FAIL.
- [ ] **Step 3: Replace the placeholder** with Home as a full-width lead image, then series / player /
  seek-preview / settings (each with short alt text), then the exact credit line from Global Constraints.
- [ ] **Step 4: Run** the filter — expect PASS. Check each PNG has no personal data (server address is localhost,
  user `demo`) before committing.
- [ ] **Step 5: Commit** `docs: add screenshots to the README` (closes #38).
- [ ] **Step 6: Edit issue #38** (confirm with the owner first): replace "Use a library with public-domain or
  self-made content, so there's no copyrighted artwork" with a line saying real posters via TMDB are fine and the
  player frame is Sol Levante (CC BY 4.0), keeping "nothing personal (server address, user name)".
