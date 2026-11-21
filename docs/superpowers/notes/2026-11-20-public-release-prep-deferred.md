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
