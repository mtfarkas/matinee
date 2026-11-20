# QoL follow-ups — design

Date: 2026-11-20. Status: draft for approval.

## Intent

The QoL pass (plan 9, mtfarkas/matinee#12) shipped and the owner used it against their real server. This release fixes
what that first use turned up (`docs/superpowers/notes/2026-11-20-qol-feedback.md`, five items) and closes all eleven
minors the final review deferred (`docs/superpowers/notes/2026-11-20-qol-deferred-minors.md`). It comes before the
in-app updater.

Success: the owner can see favorites at a glance, pick up new collections without restarting, read trickplay
thumbnails, move between an episode, its season and its show, and understand "Recently added" episode cards; and
both notes end with nothing open.

## Goals

1. **Favorite badge on cards.** Posters and landscape cards (shows, movies, seasons, episodes) show favorite state.
   Badges form one stack in the top-right corner, in the order **favorite, then watched**, so a later badge joins the
   same row. A card with only one state shows only that badge.
   ```
   ┌─────────────┐
   │       ♥ ✓  │
   │   poster    │
   └─────────────┘
   ```
2. **Refresh.** A rail button just above Settings, plus F5 anywhere in the shell. It reloads the current page, the
   rail's library list, and the collection index (closes minor 7).
3. **Opaque trickplay thumbnails.** The frame conversion forces the alpha byte to 255 (mpv's `bgr0` has 0 there).
   The server-tile path is checked and fixed the same way if it's affected.
4. **Links up from an episode and a season.**
   - Episode details page: the line under the title becomes `Dragon Ball › Season 2 · S2 E5`; the show name opens the
     show's page, "Season 2" opens the season's page.
   - Season page: the show name above the season title becomes a link to the show's page (owner's request).
   - `MediaItem` gains `SeasonId`, mapped from Jellyfin's `SeasonId`.
5. **"Recently added" episode cards.** When `Items/Latest` returns a lone episode, its poster card shows the show's
   name and poster, with `S2 E5 · Title` under it, and still opens the episode.
6. **All eleven deferred minors**, each fixed as the minors note describes:
   1. a superseded library load no longer clears the spinner, and each query's linked token source is disposed;
   2. grid cards built lazily apply watched/favorite changes made since their page was fetched (needed for goal 1 to
      be reliable);
   3. a null entry in `ui-state.json` is skipped, not a crash;
   4. saving a grid's sort/filter no longer writes synchronously on the UI thread;
   5. the hidden mpv drains all pending events per idle wake-up;
   6. `MpvFrameGrabber.Destroy()` is covered by the 5 s bound;
   7. the collection index is invalidated by goal 2's refresh (not by Retry, which also runs after every video);
   8. closing while minimized keeps "maximized" if the window was maximized before; the mixed-DPI drift is checked;
   9. the sort `ComboBox` stops using `ReflectionBinding`;
   10. hub unsubscription no longer depends on a page calling `base.OnClosed()` (sealed, with a separate hook);
   11. the README layout section lists `spikes/TrickplaySpike`.

## Non-goals

- Automatic refresh or polling (the owner asked for a button).
- Other badges beyond favorite and watched; the stack only makes room for them.
- The older leftovers outside these notes: plan 6's lost minors, the GPL source set, the notices contact, the manual
  overlay-activation check.

## Anti-goals

- A refresh that drops the user's place: it must keep the current page, its sort/filter, and the back stack.
- Badges that cover card art noticeably more than the watched check does today.

## Constraints

As the earlier plans: `TreatWarningsAsErrors` with 0 warnings; non-App projects stay `IsAotCompatible`; every fix gets
a test that fails first; existing tests keep passing; Windows CI only where needed.

## Approaches

- **A. One branch, one plan, one PR (picked).** One task per item, one final review. Several items share code (badge
  + minor 2, refresh + minor 7, minors 1 and 4 in the library toolbar), so doing them together avoids rework. Costs a
  larger review.
- **B. Feedback PR, then minors PR.** Visible fixes sooner, but minors 2 and 7 would have to move into the first PR
  anyway, leaving the second as nine scattered small fixes.
- **C. Three PRs by area.** Smaller reviews, three times the branch/review/merge overhead for mostly small work.

The owner picked A.

## Decided with the owner

- Scope: the five feedback items and all eleven minors.
- Badges: one stack on one side, favorite before watched.
- The season page links back to the show.
- Refresh placement, episode-page link line, "Recently added" card layout, and the alpha fix as proposed above.

## Left to the builder

- The heart badge's exact styling (match the watched badge's size and shape; my call: same 20-DIP circle).
- How minor 2's overlay is stored (per page or per item ID).
- Whether minor 4 uses fire-and-forget or a debounced save, as long as the last choice always reaches disk on close.
- Whether `SeasonId` needs adding to the request's `Fields` or comes by default.
- Task order in the plan.

Branch: `fix/qol-followups`.
