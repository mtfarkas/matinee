# Renovate: deferred items

**Open:** 5 (waiting on Avalonia). Done: 1, 2, 3, 4, 6. Branch `claude/renovate-dependency-management-555929`, which added `renovate.json` (based on
the configs in mtfarkas/infra and mtfarkas/mtfarkas-dev) and a paragraph on it in `CONTRIBUTING.md`.

1. **Done (2026-11-29, the owner installed the app):** install the Renovate GitHub App on this repository. Until
   `renovate.json` is on `main`, Renovate may open its own "Configure Renovate" onboarding PR with a default config.
   Close that one; merging this branch puts the real config on `main`, and Renovate then works from it.

2. **Done (2026-11-29): the first wave is through.** Merged: the action digest pins (#59), TimeProvider.Testing
   10.11.1 and 11 (#60, #65), SharpCompress (#62), Microsoft.NET.Test.Sdk 18 (#66), the .NET 11 SDK with ProtectedData 11
   (#69), and Avalonia 12.2.0 (#64, after the owner ran it locally and CI re-ran on top of #66 and #69). Renovate closed
   #61 and #63 as superseded; SkiaSharp 4 and xunit 4 were closed (items 4, 5). Was: **The first weekend opens a wave of
   PRs, each running the Windows CI job.** A local dry run (`renovate
   --platform=local --dry-run=lookup`, 2026-11-29) found: a pin-digests PR for every action (it merges itself),
   patches for Microsoft.NET.Test.Sdk, TimeProvider.Testing, SharpCompress and the SDK (10.0.404, together with
   ProtectedData as "dotnet runtime"; these merge themselves), Avalonia 12.2.0 (a minor update, not merged
   automatically), and majors: xunit 4, Microsoft.NET.Test.Sdk 18, SkiaSharp 4, the .NET 11 SDK and ProtectedData 11,
   TimeProvider.Testing 11. The user notices about ten PRs and Windows CI runs that first weekend, then a few a month.
   Fix idea, if it's too much: close the majors you don't want (Renovate won't reopen a closed major), or add
   `"dependencyDashboardApproval": true` for `"matchUpdateTypes": ["major"]` so majors wait for a tick on the
   dashboard issue.

3. **Done (2026-11-29): the owner merged #69 as it was.** The build now uses the .NET 11 SDK while the app still
   targets and ships `net10.0`; moving to `net11.0` is a separate, deliberate change. Was: **The .NET 11 SDK PR moves
   `global.json` but not the target framework.** The app still targets `net10.0`, so the
   self-contained package keeps shipping the .NET 10 runtime; only the build tools change. The user notices nothing,
   but the PR's title oversells it. Fix idea: retarget to `net11.0` by hand in that PR, or close it until a deliberate
   move to .NET 11 (closing ignores that major until 12).

4. **Done (2026-11-29): PR #68 closed and `renovate.json` keeps SkiaSharp below 4.** Lift the rule when an Avalonia
   release moves to SkiaSharp 4. Was: **SkiaSharp 4 (PR #68) fails the App tests.** `PreviewJpegTests` (`tests/Matinee.App.Tests/PreviewJpegTests.cs`)
   throws `TypeInitializationException` from `SkiaSharp.SKImageInfo` on the Linux job. Likely cause: Avalonia 12.x is
   built against SkiaSharp 3 and its native assets, so a direct SkiaSharp 4 reference splits the managed and native
   versions. The user would notice seek-bar previews failing to decode (or worse) if it merged. Fix idea: close the PR
   and add `"allowedVersions": "<4"` for SkiaSharp in `renovate.json` until an Avalonia release moves to SkiaSharp 4.

5. **Waiting on Avalonia (2026-11-29): PR #67 closed and `renovate.json` keeps xunit below 4.** The blocker:
   `Avalonia.Headless.XUnit` (12.1.6 and 12.2.0, the newest) is built on `xunit.v3.extensibility.core` 3.2.2, and xunit
   4 changes the extensibility APIs its runner uses, so the headless UI tests would very likely break even after the
   runner switch below. When an `Avalonia.Headless.XUnit` release depends on xunit 4, lift the rule and do the
   migration in one PR. xunit 4 itself adds little Matinee uses (AOT test projects, finer parallel opt-outs, more
   orderers and fixture hooks); the reason to move is staying on the maintained line (the 4.0 notes don't say whether
   3.x keeps getting fixes). Was: **xunit 4 (PR #67) doesn't run under the current `dotnet test`.** Every test project fails with "Testing with VSTest
   target is no longer supported by Microsoft.Testing.Platform on .NET 10 SDK and later" (see
   https://aka.ms/dotnet-test-mtp-error). Nothing a user notices; CI is red. Fix idea: a small PR that opts into the new
   `dotnet test` (Microsoft.Testing.Platform mode, a `test` section in `global.json`), adjusts `ci.yml`'s `--filter`,
   `--blame-hang-timeout` and `--logger trx` arguments to their MTP equivalents, and drops
   `xunit.runner.visualstudio` and `Microsoft.NET.Test.Sdk`; or close the PR and stay on xunit 3.

6. **Done (2026-11-29): the owner installed SDK 11.0.100;** the solution builds (0 warnings) and all 1,471 tests
   pass locally on it. Was: **Owner: install the .NET 11 SDK on the dev machine.** Since #69, `global.json` asks for SDK 11.0.100
   (`rollForward: latestFeature` doesn't cross a major version), and the dev PC has only 10.0.401 and 10.0.404, so
   `dotnet build` / `dotnet test` / the VS Code tasks fail locally with no project built (CI installs the SDK itself, so
   it's green). What the owner notices: any local build of `main` fails at once. Fix: install the .NET 11 SDK
   (for example `winget install Microsoft.DotNet.SDK.11`); the app keeps targeting `net10.0`, so nothing else changes.
   Until then, a local build can pin `"version": "10.0.404"` in `global.json` without committing it.

Not Renovate's: Inno Setup (`INNO_URL`/`INNO_SHA256` in `.github/workflows/release-please.yml`) and libmpv
(`build/deps.json`) stay manual on purpose. Renovate can't recompute either hash, and a bad Inno bump would pass CI
(Inno only runs in the release workflow) and break the next release.
