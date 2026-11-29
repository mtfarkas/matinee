# Renovate: deferred items

**Open:** 2, 3. Done: 1. Branch `claude/renovate-dependency-management-555929`, which added `renovate.json` (based on
the configs in mtfarkas/infra and mtfarkas/mtfarkas-dev) and a paragraph on it in `CONTRIBUTING.md`.

1. **Done (2026-11-29, the owner installed the app):** install the Renovate GitHub App on this repository. Until
   `renovate.json` is on `main`, Renovate may open its own "Configure Renovate" onboarding PR with a default config.
   Close that one; merging this branch puts the real config on `main`, and Renovate then works from it.

2. **The first weekend opens a wave of PRs, each running the Windows CI job.** A local dry run (`renovate
   --platform=local --dry-run=lookup`, 2026-11-29) found: a pin-digests PR for every action (it merges itself),
   patches for Microsoft.NET.Test.Sdk, TimeProvider.Testing, SharpCompress and the SDK (10.0.404, together with
   ProtectedData as "dotnet runtime"; these merge themselves), Avalonia 12.2.0 (a minor update, not merged
   automatically), and majors: xunit 4, Microsoft.NET.Test.Sdk 18, SkiaSharp 4, the .NET 11 SDK and ProtectedData 11,
   TimeProvider.Testing 11. The user notices about ten PRs and Windows CI runs that first weekend, then a few a month.
   Fix idea, if it's too much: close the majors you don't want (Renovate won't reopen a closed major), or add
   `"dependencyDashboardApproval": true` for `"matchUpdateTypes": ["major"]` so majors wait for a tick on the
   dashboard issue.

3. **The .NET 11 SDK PR moves `global.json` but not the target framework.** The app still targets `net10.0`, so the
   self-contained package keeps shipping the .NET 10 runtime; only the build tools change. The user notices nothing,
   but the PR's title oversells it. Fix idea: retarget to `net11.0` by hand in that PR, or close it until a deliberate
   move to .NET 11 (closing ignores that major until 12).

Not Renovate's: Inno Setup (`INNO_URL`/`INNO_SHA256` in `.github/workflows/release-please.yml`) and libmpv
(`build/deps.json`) stay manual on purpose. Renovate can't recompute either hash, and a bad Inno bump would pass CI
(Inno only runs in the release workflow) and break the next release.
