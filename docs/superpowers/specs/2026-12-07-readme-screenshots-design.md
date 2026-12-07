# README screenshots — design

Issue #38. A small change.

## Intent

The README's Screenshots section is empty. The owner wants professional-looking shots without exposing their real
server or library, and without AI-generated content. Real movie and show posters are fine; the video frame in the
player shot comes from *Sol Levante* (Netflix, CC BY 4.0), which the owner has on hand.

## Goals

- Five shots, as listed in #38: Home, a show's page, the player with its controls, a seek-bar preview, Settings.
- A library that looks like a real person's: well-known movies and shows with their real artwork, some watched,
  some in progress.
- Nothing personal in any shot: the server is `localhost`, the user is a neutral demo name.
- A refresh later (after a UI change) takes minutes, not an afternoon.

## Non-goals / anti-goals

- No AI-generated images or text anywhere in the shots.
- No demo mode in the product. The one app change is a developer setting (owner's decision, 2026-12-07):
  `MATINEE_DATA_DIR` moves Matinee's data folder, so the screenshots come from a throwaway instance with its own
  sign-in and settings, not the owner's everyday one. The lab keeps it in `<LabRoot>\app`; `-Remove` deletes it.
- No decorative framing (gradient backgrounds, device mock-ups): plain window captures. *(Claude's call.)*

## Approaches considered

- **Headless screenshot generator** (fake `IMediaServer`, Avalonia headless render): repeatable, but the most code,
  and the player shot is a composite. Rejected: screenshots are refreshed rarely.
- **Demo mode in the app** with a fake library: real windows, but ships a demo switch in the product. Rejected.
- **Throwaway Jellyfin in a container** (chosen): no app code; every feature (metadata, cast photos, episode stills,
  previews) is real because it is a real server.

## Design

One script, `build/screenshots/lab.ps1`, plus a title list `build/screenshots/titles.json`:

- `lab.ps1 -Source <video>` (the Sol Levante file, wherever it lives on the owner's machine; it is never copied
  into or committed to the repo — only the five PNGs are):
  1. Finds `podman` on PATH or in its default install folder; starts the Podman machine if it's stopped.
  2. Builds a library under `%LOCALAPPDATA%\matinee-screenshot-lab\media` (outside the repo) from `titles.json`:
     `Movies/<Title> (<Year>)/<Title> (<Year>).mkv` and `Shows/<Show> (<Year>)/Season NN/<Show> SNNENN.mkv`. Every
     file is a hard link to the source, so the library costs no extra space. Hard links need the same drive: if the
     source is on another drive, the script stops and says to pass `-LabRoot` on that drive (never copies the file
     dozens of times). *(Claude's call, made while planning.)*
  3. Runs a pinned `jellyfin/jellyfin` image on `localhost:8096` with config and cache in the same lab folder.
  4. Finishes Jellyfin's first-run wizard through its API: a demo user, a Movies and a Shows library, metadata in
     English; then starts a library scan, so Jellyfin fetches the real artwork and metadata from TMDB itself.
  5. Marks a few items watched and gives a few a resume point, so Home has Continue Watching and Next Up rows.
  6. Prints the address and the demo user's sign-in.
- `lab.ps1 -Remove` stops and deletes the container and the lab folder.
- `titles.json`: about 20 movies and 3–4 shows, picked for strong, varied posters; episode counts match TMDB so
  episode names and stills resolve. The owner can edit the list.

Taking the shots (manual, written as steps in a short `build/screenshots/README.md`): sign in to the lab from
Matinee, size the window to 1600×1000, capture each of the five screens with the window capture (Alt+PrtScn or
Snipping Tool's window mode), and save them as PNGs in `docs/screenshots/`.

README: the Screenshots section shows the five images, with a credit line: *Sol Levante* © Netflix, CC BY 4.0;
posters and artwork belong to their owners and come from TMDB through Jellyfin. Issue #38's "no copyrighted artwork"
line is edited to match this decision.

## Left to the builder

- The exact Jellyfin image tag, the title list, and which items get watched / resume states.
- How the seek-bar preview shot gets previews: Matinee makes them itself from keyframes when the server has none,
  so turning on Jellyfin's trickplay is optional.
