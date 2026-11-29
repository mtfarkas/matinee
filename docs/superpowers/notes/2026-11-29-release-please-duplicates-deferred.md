# release-please duplicate changelog entries: deferred items

**Open:** 2. Done: 1. Fixed 2026-11-29 for future merges: the repository allows only squash merges (title = PR title, body
blank), and the `main` ruleset allows only squash.

**Cause.** With merge commits, GitHub's only settings combinations were: the default title with the PR title as the
body (what the repo had), the PR title with a blank body, or the PR title with the PR body. release-please parses every
conventional-looking line of a commit message, so it counted each PR once from the merge commit and again from the
PR's own commits. It shows in 0.11.1, 0.12.0 and 0.12.1 in `CHANGELOG.md` (entries with the same text, or a PR title
next to that PR's commits); hidden types (`build:`, `docs:` …) were doubled too, but out of sight.

1. **Done (2026-11-29): the owner removed the duplicates from #73 before merging;** v0.12.2's notes list each change
   once, and the release published with all its assets and became Latest. Was: **The 0.12.2 release PR (#73) still
   lists Avalonia 12.2.0 and the .NET runtime 11 twice.** The merge commits that
   cause it (`19fa276`, `65a032f`) are already on `main`, so release-please keeps generating the duplicates until 0.12.2
   is released. What the user notices: each change twice in the 0.12.2 release notes and `CHANGELOG.md`. Fix: right
   before merging #73, delete the duplicate lines (keep the merge commit's or the inner commit's, either) from
   `CHANGELOG.md` on the release branch and from the PR body; release-please rewrites both whenever another commit
   lands on `main`, so merge straight after. Or accept the duplicates for this one release. Releases after 0.12.2 are
   clean. The older entries in `CHANGELOG.md` can stay as they are (history) or be tidied by hand in any PR.

2. **The release job's CI dispatch (#79) hasn't started a run yet.** On #79's merge, `gh workflow run ci.yml` failed
   with HTTP 422 ("does not have 'workflow_dispatch' trigger"): a dispatch runs the branch's own `ci.yml`, and #73's
   branch predated #79. That release run (46250882397) was re-run and passed. #73 was unblocked by updating its branch
   from `main` (a push by the owner, so its CI ran without approval). The step's "already ran" path was seen working
   on the re-run; the path that actually starts a run hasn't been seen yet. What the owner would notice if it doesn't
   work: the next release PR blocked with no `ci` check, as #73 was. Check: on the next release PR, the release run
   logs "started ci on …" and the PR gets a `ci` check from a `workflow_dispatch` run. Fallback if it doesn't: update
   the release PR's branch from `main`, as was done for #73.
