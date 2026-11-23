# CI review (speed, caching): findings

**Status 2026-11-23 (later):** items 1–5 fixed on branch `claude/codebase-review-quality-tests-488c0b` (see "Fixes"
at the end). Open: **A**, none of it has run on GitHub yet; **B**, compare the first CI run after merge (a cold NuGet
restore: the new key format matches nothing, and there's no fallback) with the next one (a cache hit). If the cold
restore isn't clearly slower, drop the NuGet cache.

**Status 2026-11-23:** open: items 1–5. Not fixed yet; read-only review of `.github/workflows/ci.yml` (as changed on
branch `claude/codebase-review-quality-tests-488c0b`), `release-please.yml` and `.github/actions/setup`.

Evidence: the repo's cache list and usage (`gh api .../actions/caches`), and per-step timings and cache logs of the last
6 `ci.yml` runs and the 0.10.0 release run (45023013744). The test-suite changes from
`2026-11-23-codebase-review-deferred.md` (one `dotnet test` per job, no `apt-get install libmpv2`) are assumed; they
aren't repeated here.

**Summary.** The NuGet cache costs more than it saves. Its key changes on every release, so most runs miss it and then
upload a new 800–860 MB copy. The repo holds 11.4 GB of caches, over GitHub's 10 GB limit, so GitHub is evicting
entries. On Windows, `fetch-deps` spends 20 s on every run even when its cache hit. Nothing else in the workflows is
wasteful: concurrency, the aggregate `ci` job, upload-on-failure and the dependency cache's key are all sound.

## Caching

1. **The NuGet cache key changes on every release, so the cache mostly misses and re-uploads.** Where:
   `.github/actions/setup/action.yml` (key `nuget-<os>-<scope>-hashFiles('**/*.csproj', 'Directory.Build.props',
   'global.json')`). release-please bumps the version inside `src/Matinee.App/Matinee.App.csproj` with every release,
   and any other csproj edit changes the hash too. In 4 of the last 6 CI runs both jobs missed the exact key. They
   restored an older copy through `restore-keys`, then uploaded a new full copy at the end (9–13 s on Linux, 35–54 s on
   Windows). A PR whose csproj differs from main's also saves its own 800 MB copy, which only that PR can read. Even a
   hit takes 14–27 s to restore. The archive is big because of upstream native assets the app never uses on Windows
   (`SkiaSharp.NativeAssets.WebAssembly` 270 MB, `.Linux` 208 MB, HarfBuzz's, all pulled in by `Avalonia.Skia`), so
   it can't be trimmed from our side. What the owner notices: up to ~55 s extra per Windows job and ~13 s per Linux job
   on most runs, and the eviction in item 2. Fix idea: key on what actually decides the packages. Either move package
   versions into a `Directory.Packages.props` (Central Package Management; it also removes the duplicated
   Avalonia/TimeProvider.Testing versions) and key on that plus `global.json` and the installed SDK version
   (`dotnet --version`, because the SDK picks the ILCompiler and runtime-pack versions), or turn on NuGet lock files
   and key on `**/packages.lock.json`. Then a release bump doesn't touch the key, and PRs hit main's cache exactly. Also
   worth one measurement: a run with the cache removed, to see whether a plain restore from nuget.org (unmeasured) is
   any slower than the 14–27 s cache restore. If it isn't, drop the NuGet cache altogether.

2. **11.4 GB of caches, over GitHub's 10 GB limit.** Where: the repo's Actions caches (16 entries: eight 793–861 MB
   NuGet copies for `portable`/`native-win-x64`, two 821 MB `package-win-x64` copies, PR-scoped copies for PRs #26, #29
   and #30, the 88 MB libmpv cache and two 15 MB `release` copies). Over the limit, GitHub evicts the least recently
   used entries. What the owner notices: nothing visible yet. But eviction can take the libmpv cache, and then a run
   re-downloads the ~150 MB dependency release. Fix idea: item 1 removes most of the churn; until then, delete the
   stale entries (`gh cache delete`) once after the change lands.

3. **The release workflow's caches are written but never read.** Where: `release-please.yml`, the `package` job
   (`scope: package-${{ matrix.rid }}`) and the `release` job (`scope: release`). Each release builds the commit that
   carries the new version, so its key never matches an existing entry. Each release restores a stale copy and saves
   an 821 MB one (plus 15 MB) that is evicted before the next release. What the owner notices: ~17 s extra on the
   package job per release, and more storage churn. Fix idea: give `setup` a `save: false` input that uses
   `actions/cache/restore` (restore only) and set it in both release jobs. With item 1's stable key, the package job
   can restore the CI job's `native-win-x64` cache instead of a scope of its own.

4. **`fetch-deps` runs for 20 s on every Windows job, even on an exact cache hit.** Where:
   `.github/actions/setup/action.yml` ("Fetch dependencies"). On a hit it compiles `build/Matinee.Build` (in Debug;
   the solution build then compiles it again in Release) and re-hashes the 116 MB DLL and the source archives, only to
   find them already in place. What the owner notices: 20 s on every Windows CI run and every release. Fix idea: give
   the cache step an `id` and skip fetch-deps when `cache-hit == 'true'`. The key is the pin itself
   (`build/deps.json`), and the build re-checks the DLL's hash anyway (`CheckLibMpv` in `Matinee.Mpv.csproj`), so a
   bad cache can't slip through.

## Robustness

5. **No job timeouts in `ci.yml`.** Where: `.github/workflows/ci.yml` (`portable`, `native`; `release-please.yml`'s
   `package` has none either). A hung test (the mpv tests run real native threads) would hold a runner for GitHub's
   default 6 hours. What the owner notices: a PR stuck "in progress" for hours, and on a private repo, billed minutes
   (Windows at twice the rate). Fix idea: `timeout-minutes: 15` on each job, and `--blame-hang-timeout 5m` on both
   `dotnet test` calls, so a hang fails fast with a dump in the uploaded `TestResults`.

## Looked at, nothing to change

- **Path filters** (skip CI for docs-only changes): none of the last 40 commits on `main` were docs-only, so a filter
  would save nothing. It would also need care, because the release job waits for a CI run on the release commit.
- **Concurrency**: superseded PR runs are cancelled, and runs on main are kept on purpose. Fine.
- **The libmpv cache** (88 MB, key = `hashFiles('build/deps.json')`): exact hits every run, never re-saved. Fine.
- **SDK setup**: the runner image already has a matching SDK (10.0.404, `rollForward: latestFeature`), so
  `setup-dotnet` takes ~3 s. Fine.
- **The `release` job's wait for CI** (~64 s in 0.10.0): it waits for the run on the same commit, which started at the
  same time. Expected.

**Expected effect of 1, 3 and 4:** Windows CI job ~175–200 s → ~110–130 s on a typical run (no 35–54 s save, no 20 s
fetch-deps); Linux ~10 s less on runs that used to miss; cache storage down to roughly 2 GB.

## Fixes (2026-11-23, branch `claude/codebase-review-quality-tests-488c0b`)

Checked locally: the solution builds; all tests pass on Windows (with `--blame-hang-timeout`), and the Linux job's
command passes in WSL; `publish --platform win-x64` still makes the package. Not checked: actionlint (it runs in the
PR's `workflows` job) and anything only GitHub can show (cache hits, timings).

1. **Done.** All package versions are in `Directory.Packages.props` (Central Package Management). The NuGet key in
   `.github/actions/setup/action.yml` is now `nuget-<os>-<scope>-sdk<dotnet --version>-<hash of
   Directory.Packages.props>`, so a version bump or any other csproj edit leaves it alone. `restore-keys` is gone: a
   changed package set restores cold once and saves a clean cache, instead of dragging old versions along. That also
   makes the first run after merge the cold-restore measurement (open item B).
2. **Done, by item 1.** PRs that don't change packages now hit main's cache and save nothing. The old-format entries
   are never read again, so GitHub drops them after 7 days unused. `gh cache delete` frees the space sooner if wanted.
3. **Done, more simply than planned.** No restore-only mode was needed: with the stable key, the package and release
   jobs' own caches (`package-win-x64`, `release`) hit on the next release, as long as that comes within GitHub's
   7-day eviction window. They keep their own scopes because publish needs runtime packs that CI's cache doesn't have.
4. **Done.** The libmpv cache step has `id: deps`, and fetch-deps runs only when it's not an exact hit.
5. **Done.** `timeout-minutes`: workflows 5, Linux tests 15, Windows tests 20, package 30 (release already had 60).
   Both `dotnet test` calls pass `--blame-hang-timeout 5m`, so a hang fails with a dump in `TestResults`, which the
   failure upload picks up. The hang path itself wasn't exercised (no hanging test to try it on).

