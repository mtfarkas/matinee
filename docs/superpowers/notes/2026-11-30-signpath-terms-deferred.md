# SignPath Foundation terms: compliance check (deferred)

**Open:** 1–5 (gaps to fix before applying); 6 (SignPath setting, once signing is set up); 7–9 (owner's checks);
10–12 (grey areas to settle with SignPath). **On hold (2026-11-30):** the apply form needs reputation (evidence of
use), and Matinee went public on 2026-11-29 with one user, so applying now would likely be refused. Revisit once other
people use it; until then releases stay unsigned (README already explains the SmartScreen warning).

Checked 2026-11-30 against <https://signpath.org/terms> ("SignPath Foundation conditions for Open Source projects",
still marked Draft). Related: SignPath signing follow-up in `2026-11-27-inno-installer-deferred.md` item 27.

## Already met

- **No malware / PUPs, no hacking tools.** A media player; nothing scans or exploits.
- **OSI licence, no proprietary parts.** Matinee is GPL-3.0-or-later; every bundled component in
  `THIRD-PARTY-NOTICES.md` is GPL/MIT/BSD. No dual licensing.
- **Maintained and released.** 0.12.3 is out on GitHub Releases in the form that would be signed (setup exe + zip).
- **Documented.** `README.md` (shown on the repo page the releases link from) describes what it does.
- **Own project, own binaries.** One owner (`mtfarkas`) owns the repo and all source and build scripts. The planned
  signing steps in `.github/workflows/release-please.yml:113` sign only `Matinee.exe` and `Matinee*.dll`, not
  libmpv or the .NET runtime, which is what the terms ask (upstream binaries go in the package unsigned).
- **Built from source in CI.** Releases come from the `release-please.yml` workflow, so SignPath's origin check can work.
- **Announced system changes and uninstall.** The setup shows its folder, privilege choice and shortcuts; it registers
  an uninstaller (Settings → Apps); `README.md` "Uninstall" covers both setup and zip copies. No file associations,
  services or startup entries. Keeping Windows awake only lasts while a video plays.
- **Privacy.** Matinee contacts only the user's Jellyfin server and, for the automatic update check, GitHub. README
  "Privacy" says so; the setup's tasks page shows the same notice with a "Check for updates automatically" box, and
  Settings → About can turn the check off. That covers the terms' privacy policy, shown during install, with an
  install option to disable it.
- **Product metadata.** Every shipped `Matinee*.dll` and `Matinee.exe` says product Matinee at the release version
  (`Directory.Build.props`); `publish` fails otherwise (`build/Matinee.Build/ProductMetadata.cs`).
- **Reviewers.** `CONTRIBUTING.md` already says outside PRs are agreed in an issue and merged by the owner, and `main`
  is protected (`2026-11-20-public-release-prep-deferred.md`).

## Gaps

1. **No "Code signing policy" on the home page.** `README.md` has no such section. Users would see nothing about who
   signs. Fix: add a `## Code signing policy` section (or a link to `docs/code-signing-policy.md`) to `README.md`,
   containing items 2–4.
2. **No SignPath attribution.** Required wording: "Free code signing provided by [SignPath.io](https://about.signpath.io),
   certificate by [SignPath Foundation](https://signpath.org)". Fix: put it in the item 1 section.
3. **No team roles listed.** Fix: in the policy, list Committers and reviewers: `mtfarkas`; Approvers: `mtfarkas`
   (linking to the GitHub profile is enough for a user-owned repo; there's no org with Members/Owners teams).
4. **Privacy link in the policy.** `README.md` "Privacy" already exists and is accurate. Fix: the policy links to it
   (`#privacy`). Don't use SignPath's stock "will not transfer any information … unless specifically requested"
   sentence: the automatic update check is on by default, which makes it untrue. The terms also want third-party
   services users are affected by covered: add a line that the Jellyfin server is the user's own (its privacy is its
   operator's) and that the update check goes to GitHub (link GitHub's privacy statement); the Trailer button opens
   YouTube in the browser only on a click.
5. **"Code signing policy" missing from release pages.** The terms want the term on download/release pages too. The
   release body (e.g. v0.12.3) ends with the libmpv source line, added by the release workflow. Fix: have the same step
   append a "Code signing policy" link to the README section to every release body.
6. **SignPath's metadata restrictions aren't configured (only once signing is set up).** The terms require
   restrictions on every signed file: product name = project name, product version the same across a build. The
   files already carry both (see "Already met"); the SignPath artifact configuration must enforce them. A user
   wouldn't notice; SignPath would flag the project. Fix: in the artifact configuration, set `product-name` Matinee
   and `product-version` to the release version for every signed file.

**Timing (from the apply form at <https://signpath.org/apply>, read 2026-11-30):** the form's "Download URL" field
says that page must mention the project uses SignPath Foundation for code signing. So items 1–5 (with the attribution,
or at least a line saying signing will come from SignPath Foundation) go on the README / releases page **before**
applying, not after approval. The form also asks for a required "Reputation" field: links or evidence that the project
is widely used or trusted (media coverage, blog posts, download statistics, GitHub insights, community discussions).
Matinee is young; gather what there is (release download counts, stars, any Jellyfin community mentions) before
applying. Other fields: project name, repository URL, homepage URL, optional privacy policy URL (needed if the
software collects user data), tagline, category, description, maintainer type, build system (GitHub Actions), contact
name and email, and a tick box accepting the Code of Conduct.

## Owner's checks

7. **MFA on GitHub (and SignPath once the account exists).** Required for every team member. `gh api user` couldn't
   read `two_factor_authentication` with the current token's scopes. Check: github.com → Settings → Password and
   authentication shows two-factor on.
8. **Release body / README wording after signing goes live.** `README.md` "Windows protected your PC" says Matinee isn't
   code-signed; update it when the first signed release ships (and the AppPublisher line, item 11).
9. **Run the setup's "Check for updates automatically" box once.** The setup compiles cleanly with Inno Setup 7 and the
   script/app agreement is unit-tested, but the setup wasn't run: it shares the AppGuid with your real install. What
   you'd notice if it's wrong: the box missing or unticked by default, the tasks page text cut off, or Settings → About
   showing the wrong state. Check (with a build newer than your installed one, or in a VM): the tasks page shows the
   privacy text and the box ticked; untick it, finish, open Settings → About → the switch is off and
   `HKCU\Software\Matinee\AutomaticUpdateChecks` is 0 (HKLM for all users); an update over it keeps the box unticked;
   flipping the Settings switch on works and sticks; uninstall removes `Software\Matinee`.

## Grey areas to settle with SignPath

10. **Inno Setup's uninstaller stub and setup stub.** The setup exe and `unins000.exe` are Inno's prebuilt stubs
    wrapping our files (`SignedUninstaller` in `Matinee.iss:55`). Signing installers is the normal SignPath use, but the
    "sign only your own binaries" rule is strict. Ask SignPath when applying whether signing the Inno setup and
    uninstaller is fine (it's common among SignPath Foundation projects).
11. **Publisher name.** With a Foundation certificate the publisher Windows shows is "SignPath Foundation", while
    `Matinee.iss:22` says `AppPublisher=Matinee`. Not a requirement; consider making the two consistent or explaining
    it in the policy.
12. **Matinee's own release-signing key.** `release.json` and `SHA256SUMS.txt` are signed with the project's key
    (`build/release-signing.pub.pem`). Not covered by the terms and not a conflict; mention it in the policy so the two
    kinds of signature aren't confused.
