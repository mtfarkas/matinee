# Static analysis: deferred items

**Open:** 1, 2, 3, 4, 5. Branch `claude/static-analyzers-warnings-e2975e`, which turned on `AnalysisMode=Recommended`,
`EnforceCodeStyleInBuild` and the dead-code IDE rules (`Directory.Build.props`, `.editorconfig`). The rules turned off,
and why, are written next to them in `.editorconfig`.

1. **The `All` analysis level wasn't adopted, but a few of its rules may find real leaks.** A trial build with
   `-p:AnalysisMode=All` raised about 1,440 warnings. Most are noise for a desktop app: CA2007 (`ConfigureAwait`, 1,038
   hits in the raw count), CA1515 (make public types internal), and CA1062 (null checks that nullable references already
   cover). Three rules could still find real bugs: CA2000 (an object created and never disposed, 186 raw hits), CA2213 (a
   disposable type that doesn't dispose a field it owns, 28), and CA1849 (a blocking call inside an async method, 98).
   The raw counts list each warning about twice. The user would notice a leak only as a handle or memory climb over a
   long session. Fix idea: build once with
   `dotnet_diagnostic.CA2000.severity = warning` (same for CA2213, CA1849), go through the hits, and keep any rule
   whose hits turn out to be real.

2. **Formatting isn't enforced.** IDE0055 (formatting) raised 144 warnings with the SDK's default formatting options,
   so it was left off. The user notices nothing. Fix idea: write the repo's formatting choices into `.editorconfig`, run
   `dotnet format` once in its own commit, then set IDE0055 to `warning`.

3. **CA1001 is off, so a forgotten Quick Connect timer wouldn't be flagged.** `LoginViewModel`
   (`src/Matinee.App/Features/Login/LoginViewModel.cs:24`) owns a `QuickConnectSession`, whose timer polls the server
   until it's disposed. Every way out of the login page today goes through `StopQuickConnect` (cancel, change server,
   sign-in), so nothing leaks. If a new way out skipped it, the app would keep polling the server in the background
   until it quit. Fix idea: none needed now. If the login page can ever be left another way, make `LoginViewModel`
   disposable and dispose it on navigation.

4. **A failed `SHCreateMemStream` now throws `InvalidOperationException`.** It used to throw `OutOfMemoryException`,
   which CA2201 reserves for the runtime (`src/Matinee.App/Platform/Windows/SystemMediaControls.cs:161`). Nothing
   catches either one. The user would see the same failure as before if Windows ever ran out of memory while showing
   cover art in the media flyout. Fix idea: if media-flyout errors should ever be survivable, catch around
   `SetDisplay` in the caller and show the flyout without artwork.

5. **Owner's manual check: the subtitle sliders' maximums.** The outline and shadow sliders in Settings now take their
   maximum straight from `SubtitleLimits` (`{x:Static}` in `src/Matinee.App/Features/Settings/SettingsView.axaml`),
   replacing two view-model properties the analyzer flagged. The build and tests pass, but no one has opened Settings
   since the change. The user would notice a slider that stops short of 6 (outline) or 4 (shadow). Fix idea: open
   Settings → Subtitles and drag both sliders to the end.
