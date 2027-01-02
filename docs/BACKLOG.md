# Backlog

> **Reading this in the public repo?** `docs/DECISIONS.md` (the decision log) and `docs/COMPLETED.md`
> (the completed-phase archive) are cited throughout. They live in my private working repo, along with
> the other archive-only docs. The citations stay as they are: they point at a record that exists, just
> not here.

An idea dump. Anything goes in here, and nothing in here is scheduled or decided. When an item is picked
up, it becomes a phase in `docs/PLAN.md` and is deleted from this file; don't keep both. When an item is
rejected, it moves to Closed with a one-line reason so we don't argue it again. Keep entries short: what
and why, 1–3 lines, and the date it was added.

The product rule applies to everything here: **bounded sessions, not completeness**.

## Watching

- **All markers flash on at startup, then go off** (2026-12-23). Seen after Hide all; the operator couldn't reproduce it later
  the same day. Suspect, unproven: Hide all turns off some 33,000 categories one by one, and Pathing can evaluate its category
  states while it's still reloading that list. If it's confirmed: turn off far fewer categories, or report it to Pathing. Also seen
  once: some paths stayed on after Hide all while Pathing's list showed them off.

## First after 1.0.0

- **Click the guide heading to open the Inspector** (2027-01-01, operator). The heading at the top of the Target List doesn't react to
  clicks. A click should open its achievement in the Inspector, as a click on the name in the list does.

From the full review before 1.0.0 (2027-01-01), all rare:

- **Here stays empty after one failed map request**, until the player changes map. Waypoints and areas aren't asked for again either.
- **Two accounts:** switching with Blish open shows the old account's progress for up to five minutes, and Story pins are only kept for the
  account used last.
- **Two Blish instances** overwrite each other's ticks, hides and pins; the last one to save wins.
- **Turning Wisp off during the first progress request** can leave its five-minute check running until Blish closes.
- **A slow start on a bad connection:** the check for new wiki data has no short time limit.

## 2.0.x — first maintenance release (collecting)

*Opened 2026-09-20, right after 2.0.2 shipped and the in-game listing PR went in. Unlike the rest of this
file, this section is a staging area for one release. The items are intended, just not yet scheduled into
`docs/PLAN.md`. None is urgent enough to justify a release on its own. The first real bug report from the
in-game audience triggers the release, and these ride along. When that happens, items move to PLAN.md
under the same rule as the rest of the file. 2.0.3 (2026-09-21) was an unplanned manifest fix and shipped
without any of these. They're all still open, and the line numbers below were re-checked against the
source that day.*

### Observability: the Sentry pass — scheduled

Moved to PLAN.md as Batch I, Phase 58 (2026-09-23), triggered by the duplicate-ids bug (CHANGELOG 2.0.4). Two follow-ups
turned up while doing it. Neither is scheduled yet:

- **The player-achievements refresh catch is Warn for everything.** That's why the duplicate-ids bug never reached
  Sentry: a coding error (`ArgumentException` from `ToDictionary`) was logged at the same level as a
  flaky API. Split it the way Phase 58 split the data download: Gw2Sharp's `RequestException` family and
  cancellation stay Warn, and anything else goes to Error. It needs a once-per-session flag, because the
  poll retries every 5 minutes and would flood Sentry otherwise. Worth doing, since a silent
  every-refresh failure is exactly what we'd want to hear about.
- **A bad publish is invisible to anyone with a cached copy.** When a download never matches
  `version.json`'s md5, `DownloadFile` warns and the load carries on with the cache. Only a first run
  with no cache reaches Error. If we ever publish mismatched files, existing users would never report it.
  Consider Error once per session on the md5-mismatch path whatever the cache state.
- **Map id 0 logs a Warn with a full stack trace** (added 2026-09-23, seen in the 2.0.4 Windows
  load). Mumble reports map 0 at character select or before the game is in a map, and
  `CurrentMapService.UpdateMap` asks `/v2/maps/0`, which 404s. Skip the lookup for `mapId <= 0`.
  Harmless (Warn doesn't reach Sentry), just noise.

### Verified clean; don't re-check

A catch-block sweep on 2026-09-20 found no silent-failure gaps. Eighteen catch blocks take no logging
action. Fourteen are `OperationCanceledException` during shutdown, which is correct to swallow. The rest
are intended: `PathingBridge` routes through `LogShapeMismatchOnce`; `CurrentMapService:163` accumulates
into `lastException` and warns once after all floors are tried; and `AchievementService.TryDeleteQuietly`
swallows a best-effort temp-file delete, with a comment saying so. No `TEMP`/`HACK`/`FIXME` markers remain
in shipped code either.

## Visual

- **Review the dormant Inspector pin code (pin label removed in 0.12.12) and decide whether to delete it.** `TogglePin`, `NotifyPinned`, pinned-window handling in `InspectorWindowManager` and `InspectorSelection`'s pin logic still compile and are tested; only the label is gone (`InspectorWindow.PinLabelEnabled = false`). Added 2026-12-20.

*Visual items leave this section when they become phases. The ones that shipped (UI arc Phases 18–22,
Batch F, Batch E) are in COMPLETED.md.*

- **Match the game's own padlock for locked achievements (2026-12-17).** Locked rows and cards show asset
  733265 (a padlock from another Blish module) and fall back to our drawn `ref/lock.png`. Neither matches the
  padlock the game draws in the achievement panel. The id is a single switch point,
  `AchievementLock.GameAssetId`. A search.gw2dat.com screenshot match found nothing (the crop included the
  tile behind the lock), and the game may draw it from a larger sheet with no single id. Retry later with a
  padlock-only crop; matching is the operator's preference over a cut-out.

- **Ship our own font once Blish releases TTF loading (2026-09-12).** `ContentsManager.
  GetBitmapFont(ttfPath, size, ranges, lineHeight, textureSize)` exists on Blish's dev branch. It
  rasterises a bundled `.ttf` at any size at runtime. In 1.2.0 and 1.3.0 the method throws
  `NotImplementedException`. When a release carries it, revisit `UiStyle`'s font roles. A face rasterised
  at the effective size (nominal × `UIScaleMultiplier`) would avoid the downscale blur that UI-DESIGN §1.1
  says we can only soften today. Watch the Blish releases page; nothing to do before then.

- **Bearing arrow: the risk is vector precision (2026-09-14, revised from 09-13).** Phase 43's arrow needs
  a player→objective direction, not just a distance. Distance tolerates a sloppy coordinate conversion:
  the number is just a bit off. A bearing snapped to eight directions doesn't. A small error at an octant
  boundary flips the answer. Pack-sourced objectives are native Mumble-space and should be precise.
  Wiki-sourced ones go through `TryContinentToWorld` from continent/map-pixel coordinates, and some are
  `HeightUnknown` (2-D only). Nobody has measured that conversion's accuracy for this purpose. As I recall,
  that's why the arrow didn't get built last time. It was a call made at build time and never run in Blish.
  - Before promising it, measure `TryContinentToWorld` against a few known points, and check whether
    Blish's or GW2's own continent↔world conversion is the canonical one to use. Checking that
    `Gw2Mumble.PlayerCharacter.Forward` exists (it appears to) isn't enough.
  - ~~Snap to eight directions either way.~~ Reversed in 0.9.1: the operator preferred the free-rotating arrow (redrawn every frame, as in #8).
  - **Status (0.9.0):** the arrow shipped in the Target List (rows and the Nearest strip): `DirectionMath`
    (tested), `RemainingObjective.Position` and `Precision`, camera facing, no arrow for area objectives, wiki
    positions dimmed. Still to do: the in-game checks (stand on a known objective and compare Mumble position
    with the objective's; turn in place to confirm the camera convention and the eight octants; walk a
    square), the wiki-versus-pack gap (logged once per bit as "Wisp wiki-vs-pack" in the Blish log; if it is
    typically over about 10 m, drop the arrow for wiki positions), and the Inspector's Next line and the
    cards, which show the shared distance text but no arrow yet.
  - **Status (0.10.0):** the Nearest strip and the Here-card arrow are gone; arrows stay on tracked items
    (Target List rows, the Inspector's Next line). A row's wisp icon, or the setting "Wisp guides to nearest
    tracked objective", makes an in-world wisp lead to the objective (`src/Wisp/Guide`). 0.11.1: the wisp is pinned rigidly to the player's position
    with a fixed offset (see "Wisp that follows the player: dropped" below). Still to check in game: smoothness,
    height and lead on mounts and big characters, the hover blend. Later: an animated wavy tail on the wisp.

- **Auto-size the Wisp window to its content (deferred out of Phase 42, 2026-09-13).** The brief asked
  for `CardGrid.ContentHeight`-driven sizing, so a short Here list opens without a dead band below it.
  What landed instead: `CanResize`, a persisted size and Fill-sized `CardGrid`s, so drag-resize reflows
  columns. That's useful, but it doesn't cover "no dead band on open". Doing that properly needs a hook for
  "the active tab's View finished building", so the window can measure that tab's `ContentHeight` and
  resize before the frame paints. `TabbedWindow2`'s tabs are lazy factories (`() => new HereView(...)`),
  and nobody traced how to catch a View's `Built` event from outside it in one sitting. Do this once, as
  its own piece of work, rather than bolting it onto an already-large phase.

- **Inspector images: let the window grow to near-native wiki size (2026-09-14).** Load-testing showed that
  the click-to-expand image (Phase 47/48 load-test fixes) can only get as big as the Inspector's fixed
  320 px width allows. `Image`/`ImageSpinner` doesn't stretch past its parent, and the window never
  resizes. For now I've kept the fixed-width, aspect-correct expand that already shipped. The bigger
  version grows the window itself on click, in both directions, reflows chips, notes and buttons to the
  new width, and shrinks back on the next click. That's feature work in the same territory as the resize
  investigation in `COMPLETED.md`, and it deserves its own phase rather than a same-session extension of
  the load-test fix.

- **The flat window body reads as blank, not as GW2 (2026-09-14, Batch E load-test).** Phase 41
  (`docs/UI-DESIGN.md` §4) dropped the stretched `background.png` for a flat `WindowBody` fill, a 1 px
  border, a `fade-down-46` gradient under the title bar, and (on the Wisp window only) the `605025`
  left-side accent. At the time that was what my own BACKLOG note asked for. It wasn't a 9-slice GW2
  texture, because the asset ids were never verified. After living with it through Batch F and Batch E, it
  reads as empty sections rather than a GW2 panel (see the 2026-09-14 Target List/Wisp screenshot). I've
  left it as-is for now, to decide later with a proper look at the options instead of rushing it
  mid-batch. The options: lighten or texture the flat fill without a new asset, or verify Blish's
  window-edge and background texture ids and bring back a textured, possibly 9-sliced, body. Both windows
  already paint through `WindowBodyPainter` (`UserInterface/WindowBodyPainter.cs`), so either direction
  lands in one file.
- **The wisp pops out when combat starts and back in when it ends** (2026-12-23, operator). **Hide the guide wisp in
  combat** already knows when a fight starts and ends, but today the wisp just disappears. Needs a guard so quick
  in-and-out fights don't make it flicker.

## Features

*Features leave this section when they become phases. RC2's multi-map work and Batch D (Phases 31–34) are
in COMPLETED.md.*

- **API-only achievements: show what the wiki data doesn't have (2026-09-24; measured).** 268 live
  achievements are in `/v2/achievements` but not in our April data, including all of Eternity's Garden and
  Leyspring Hollows. The All tab, Here and `PersistenceService` all key off the wiki data, so they're
  invisible and can't be tracked. Build the missing entries from the API (name, description, bits, tiers,
  category) with guidance tier *None*. ROADMAP 2.1 data item 1; `docs/analysis/data_staleness.py` re-measures.

- **Wiki row names → floor POIs, not just sectors (deferred out of Phase 29, 2026-09-11; measure
  first).** Phase 29 resolves an area-named row against the current map's sectors. The same
  `/v2/continents/:c/floors/:f/regions/:r/maps/:m` fetch also returns `PointsOfInterest`: landmarks and
  vistas with names and coordinates. Matching a row name against those too is nearly free now that Phase
  29 has landed. A landmark is a better target than a sector centroid, because it's a point rather than
  an area. It was kept out of Phase 29 for three reasons. It was never measured. The Explorer cohort Phase
  29 targets is sector-named by definition, so it would gain nothing there. And adding an unmeasured
  second matcher to a tier that has already been reshaped once would make the tier harder to trust. Do the
  measurement first: how many rows that miss on sectors hit exactly on a POI name, and how many of those
  hits are the right place. Then decide. Exact matching only, whatever the answer.

- **Gated / sequential steps, the step-level half (2026-09-09; measured).** The achievement-level half
  shipped in Phase 25. Here excludes `RequiresUnlock` achievements you haven't unlocked and anything whose
  `prerequisites` aren't done, and `IgnoreNearlyComplete` too; the All tab's Nearest-to-done sort demotes
  the last. What's left is per-step gating, which isn't in the API at all. Measured over the 1,112 table
  achievements: there's no `Progression` flag, and `bits` carry no ordering or prerequisite data. The best
  available is a runtime heuristic. If the account's completed bits are always a contiguous prefix, treat
  the achievement as sequential and offer "show next step only". That's confounded, since people do
  collections in order anyway, so make it a per-achievement toggle and let the heuristic only choose the
  default. A lead worth checking first: subpages carry `Preceded by` (1,097) and `Followed by` (1,008)
  keys. Check whether those ever appear on collection item pages, or only on story and event pages.

- **Item-collection achievements and the trading post (2026-09-09; measured).** The useful version is
  narrower than it sounds. Bit types across the table set: Item 5,952, Skin 3,801, Text 3,537, Minipet
  315. So "acquire a thing" is the dominant collection step. But in a sample of 800 unique item bits (605
  resolved), only 26 (4 %) are tradeable on the TP; 86 % are `AccountBound` / `AccountBindOnUse` /
  `NoSell`. So this isn't a "buy vs find vs craft" classifier. It's a shortcut finder over a small set,
  which is still worth having, because each hit saves an errand.
  - It's cheap: one `/v2/commerce/prices?ids=` batch over the item bits we're showing, cached. Show the
    price on the remaining-item line and mark it buyable.
  - Limit one: a price is a warning as often as a shortcut. Sampled hits include Sunrise at ~1,630 g and
    Pendant of Arah at ~434 g, where "buyable" means "no".
  - Limit two: Skin and Minipet bits can't be priced without a skin→item index, which would mean scanning
    the whole item catalogue. Don't claim buyability for those; leave them unmarked.
  - Wallet-aware "can you afford it" needs the `wallet` scope. Skip it unless it's ever worth asking for.

- **Here shows a pack-indexed achievement on a map where nothing is left to do (2026-09-24; confirmed in
  code).** `HereService` adds every id `MarkerPackIndexService.AchievementsOnMap` returns, and that set
  doesn't look at completion. A multi-map achievement whose steps here are all done still shows, with
  no badge (or `~ Route` if an untagged trail is on the map). Small runtime fix: an index-only candidate
  (not reached via the category link) needs a remaining tagged bit or a route on this map. The full fix
  is ROADMAP 2.1 item 4 (per-row maps).

- **Core Tyria: three sources plus a manual one, and an honest gap for the rest (2026-09-09).** What makes
  it tractable is that Here only needs achievement → map. Coordinates are only needed for the Next line.
  The sources, in order:
  1. The pack index, which already covers Dive Master and festival JPs.
  2. A wiki subpage coordinate implies its map for free, by reverse-looking-up the continent coordinate
     against `continent_rect`. So the 3,487 coordinate-bearing pages give map membership as a by-product.
  3. `Zone`/`Area` keys give map membership with no coordinate.
  4. Coverage will still be partial, so the pin-your-own-location item (ROADMAP, 2.2, was RC4) is the fix for the
     tail. The guidance badge makes the gap visible instead of hiding it.

  Not the plan: a hand-maintained core-Tyria map table.

*The ★ personal-marker-pack idea, "pin a location while you play", "route mode" and the
`FileSystemWatcher` auto-reload idea have been tracked privately since 2026-09-14. ROADMAP's 2.2 section (was RC4)
summarises the first three. The older "Core Tyria, second attempt" and "personal marker pack" entries that
sat here duplicated the Core Tyria entry above and the marker-pack idea, and were removed 2026-09-21.*

### After 1.0.0: the wisp follows a path (added 2026-12-30, operator)

An option to have the wisp lead along a trail from a marker pack in Pathing, not only straight to the point. Straight lines fail
where walls, height or a maze lie between. To design: which trail belongs to the objective, where to join it, which way it runs, and
what happens when the player leaves it or the pack has no trail.

### After 1.0.0: guiding to story objectives (added 2026-12-30, operator)

To discuss first: how Wisp could lead to the next story step, not only to achievements and what's in marker packs. It came from a
low-vision player who can't always see the game's own markers. Known so far: Wisp has the quests, their order and which
achievements belong to which instance, but no positions. The three quests looked up in the official API have none either, and the
marker packs cover only a few story instances. The game marks the instance on its map; whether Blish can read that marker is
unchecked.

### Show that a Target List row has a right-click menu (added 2026-12-23, operator)

Nothing on screen says it's there, and a left click opens the Inspector. Either a line in the row's hover text ("Click for details,
right-click for points, paths and drop"), or the points and paths icons on each row, which makes the list busier.

### An order of marker packs set by the player (added 2026-12-23, operator)

Since 0.35.0 Wisp shows an achievement from the pack that covers the most, and goes by a fixed order when packs cover the same
(PACK-ITEMS-DESIGN.md). What's left is letting the player set that order.

### Waypoint link for a target (added 2026-12-17)

"Go to the nearest waypoint" for a targeted achievement, in the spirit of Bytex's WaypointPaste and
TyriaSearch Blish modules (their READMEs: a hotkey whispers a waypoint chat link to yourself; an optional
auto-click then clicks it once per keypress). Start with the low-risk step: copy the link to the clipboard.
Any click automation waits until the operator has checked ArenaNet's rules on automated input, and stays one
action per keypress, never a loop. Fold into the Pathing integration discussion.

### Later: in-world wisp and Target List anchor (added 2026-12-20)

- **Nexus addon spike with gw2-good-render.** `github.com/HasKha/gw2-good-render` (MIT) is a native Nexus
  addon with a depth-tested `world_billboard` / `world_quad` draw and the game-frame camera, which would give a
  truly in-world wisp drawn by the game rather than by Blish's overlay. Needs Nexus and GoodRender installed,
  a small native C++ addon, and a shared-memory feed from the Blish module (target position, style). Spike only;
  no commitment.
- **The wisp's swing can lurch in one rare case** (found in the PR 121 review, by simulation): the new target is only a few metres
  away and the player runs almost exactly over it during the swing. Several metres in one frame at worst (3.7 m in the largest sweep).
- **Mipmaps for the flame's picture** if the wisp shimmers at small sizes: it has none, and a 20% wisp shrinks it a lot.
- **The Inspector can close for good after a very quick map open and close** (from the source, not seen in game).
  `InspectorWindowManager.Update` calls `Show()` while the window may still be fading out, which Blish ignores. `WindowHold` handles
  this for the Target List since 0.25.0; use the same idea here.
- **Try Raidcore RTAPI per-frame camera and character data** to feed the existing 3D wisp. Done in 0.17.5:
  it removes the jitter, and Wisp gets the data through BhudLens (see `NEXUS-ADDON-DESIGN.md`).
- **Optional "Anchor" setting for the Target List** (top-left, top-centre, top-right and so on, with an edge
  offset), so it stays put across resolution changes by design rather than by a remembered fraction.
- ArenaNet's rules on hooks and injected rendering have not been checked; check before building the first two.
- Screen wisp: look up/down behaviours and animation techniques so the 2D wisp feels fixed in the world (operator, 2026-12-20; later, small adjustments).

### Wisp that follows the player: dropped (2026-12-17)

Three approaches were built, tested in game by the operator and rejected: a follower (0.10.0, exponential
smoothing), raw-position extrapolation (0.10.1) and a fixed world anchor hopping 40 m ahead (0.11.0). The
follow versions were jittery; the anchor "did not work very well". A survey of other Blish modules
(PlayerMarker, DistanceRings) found the pattern that is smooth in game: the world entity reads
`PlayerCharacter.Position` directly each frame (Blish's own smoothing) and draws with the camera's view and
projection, so it is pinned rigidly to the player. 0.11.1 does that, with a fixed offset toward the target
(5 m ahead, 3 m up; 7 m and 4 m mounted; how far is a setting since 0.26.0). Not planned: any follower, prediction or anchor again. Open: scaling
the offset with character size (no easy Mumble API for it; mounts are covered by `CurrentMount`).
Deferred: a wavy tail for the wisp.

0.11.3: the operator found GameRaw closest in the 0.11.2 test and added camera-relative smoothing
(`CameraRelativeSmoother`, default 35 ms). 0.12.3 removed both test settings and hard-coded BlishSmoothed with 35 ms;
`PositionSourceResolver`, `PlayerMotion` and the other two modes are still in the code (and tested) and can go later.

0.11.2 was a diagnostic experiment (setting removed in 0.12.3): "Guide wisp position source (test)" (BlishSmoothed, GameRaw,
RawPlusPrediction) lets the operator A/B the position the wisp pins to in game. Once the steadiest is picked,
remove the other modes, the setting, `PositionSourceResolver` and (if unused) `PlayerMotion`. Built in 0.11.3 as a filter
on top of any source: camera-relative smoothing. Not built: a
"camera-relative" mode (no clean definition) and a "screen-locked" 2D control mode (needs a new Control
beside the 3D entity; revisit only if none of the three is steady).

## Performance / robustness

- **Disk-persisted API cache, a follow-up from the Phase 23 session cache** (done; see
  `docs/COMPLETED.md`). Its AP tie-break half shipped in Phase 25: "Nearest to done" breaks ties on points
  from `BitAlignmentService`'s cache. Still open: persisting processed API results to disk, as the Blish
  API guide advises (responses are header-cached in memory, but that's lost on restart; the account's
  own progress is saved since 0.27.0, `SavedProgressStore`, the achievement records aren't), and the 300
  req/min limit Blish shares across modules.

*Contingency hooks and the log-level audit, and retry/backoff on API batch failures, have been tracked
privately since 2026-09-14. The contingency-hooks half shipped in Batch H Phase 56.*

- **Scrape cadence and a lean payload: how data ownership should work (2026-09-09; sizes measured).** Two
  questions, both answerable now. *Phase 48 (2026-09-13) already shipped the lean-payload half, as a
  build-time generator (`DerivedSubpageGenerator`) rather than a hosted pipeline. What's below is the
  still-unscheduled cadence and hosting question for the source files it reads.*
  - How often: tie it to releases, not the calendar. Achievements change with releases (roughly
    quarterly) and festivals, not continuously. A monthly scheduled run plus an on-demand run after each
    release is plenty. The hosted files are `last-modified 2026-04-22`, which is what months of drift looks
    like. Add a `generated` timestamp to `version.json` so staleness is visible instead of guessed at.
  - How: a scheduled GitHub Action runs `Gw2WikiDownloader` and commits the output to
    `evannadeau/gw2-blish-wisp-data`, which the module already downloads from. There's no server to run,
    and access is in place. The only blocker is that the scraper can't yet produce what the module
    verifies against (see the next point).
  - What the plan still has to solve, found 2026-09-13 by reading the scraper (review §4.4). It scrapes
    rendered HTML, not `api.php`. `Program.cs:21-29` requires a `cookies.txt` at startup, unguarded. The
    achievement-data and tables paths are commented out at `Program.cs:117-123`, so a run as committed
    writes only `subPages.json` and reads an existing `achievement_data.json`. And it produces no
    `version.json` and computes no md5s: whatever generates the three hashes `AchievementService` verifies
    against isn't in this repo. None of it is fatal, and none of it is budgeted.

- **Unit tests for the pure bits.** *Phase 20 extracts the progress/remaining-items helper
  (`AchievementProgress`), the first candidate for a test.* `specialSnowflakeCompletedHandling`, the
  bit-order fix for achievements where the wiki and the API disagree, isn't to be changed without a test
  case. That's still why this matters: those test cases would live here.

## Housekeeping
- **Blish HUD is moving modules to .NET 10 (noted 2026-12-17).** The open Module-Template PR
  (`blish-hud/Module-Template#7`) converts the template to SDK-style `net10.0-windows`, references
  `BlishHUD` 1.4.0 and sets the manifest dependency to `bh.blishhud >=1.4.0`. As of today 1.4.0 is not
  released (latest release v1.3.2, NuGet stops at 1.3.0). An experimental build exists, though: Blish HUD
  v1.4.0 on .NET 10 from the `dlamkins/Blish-HUD` fork (`v1.4.0-fsnet10`; announced in
  `blish-hud/Blish-HUD` discussion 1095, which says most modules load as they are). Wisp is `net4.7.2`
  on `BlishHUD` 1.0.0, and nothing in it uses the APIs that thread lists as broken. First test, no code
  change: extract the beta into its own folder and load the current Wisp build. Then try: retarget `Wisp.csproj` (and `Wisp.WikiData`, `Wisp.Tests`), bump
  the package and manifest dependency, then recheck `Flurl.Http` 2.4.2, `TmfLib` 3.0.0-preview.1,
  `System.ComponentModel.Composition`, the Pathing reflection in `PathingBridge.cs` (private members of
  another module) and anything drawing with System.Drawing or MonoGame. A net10 build won't load on older
  Blish, so decide whether to keep a net472 line alongside. Watch the Blish releases page and that PR.


*Batch H (Phases 49–56) took the README, the rename, `Persistence` and the `data/` purge. The release
build and CHANGELOG shipped with 2.0.0. The four NuGet warnings are tracked privately.*

## Known quirks / bugs

- **An achievement the API doesn't know is asked for again every 5 minutes (seen 2026-12-24).** `BitAlignmentService` logs a Warn with
  a stack trace each time ("all ids provided are invalid"). Harmless; a NotFound should be remembered for the session and logged once.
- **Pathing profiles: rare cases left from the review of #134 (2026-12-24, by reading).**
  - Hide all pressed while a cut-off switch waits to be finished is undone, and its Restore memory is replaced.
  - After three passes with failed categories in a row, the next save can put the half-changed state in the profile.
  - A profile file that's locked while a lost `index.json` is put together again is left out of the list.
  - Blish closing during a Hide all pass: a tracked route that was on before you tracked it isn't turned on at the next start.
  - A route you turned off in Pathing does come back at a start where Wisp turns off its last routes before the packs are indexed.
- **Restore can turn on what a character turned off itself (0.28.0):** when the profile hid it too and the character's changes were saved again since; see "What Restore goes by" in `PROFILES-PAGE-DESIGN.md`.
- **The refresh timer (0.24.0) is temporary.** `RefreshTimer` goes, or drops to Debug, once 0.25.0's refresh has been measured in
  game with a long list.
- **Steps of a daily or weekly ticked by hand can outlive the reset (2026-12-29, from the code).** A hand tick goes away when the API
  reports the step or the achievement as done. One the API never reports stays ticked the next day or week, until it's unticked.
- **Hand ticks are shared between two GW2 accounts on one PC (2026-12-24, from the code).** `ManualCompletedAchievements`
  has no account in its key, so a step ticked by hand on one account shows as done on the other. Progress from the API is
  right. The Target List is covered by Target List per character (0.21.0), since character names are unique.
*Filed bugs live in this repo's GitHub issues. Two carried over from before Wisp and not refiled yet: the
Target List position resetting on restart, and partially-tagged-pack suppression. Below are quirks and
known issues that aren't filed.*

- **Rare cases in turning routes off** (2026-12-23, from the review of 0.19.10, PR 128; none seen in game).
  - Hide or untrack while Pathing loads, then close Blish before it's done: the route is back, and reads as shown.
  - If Pathing's category tree never becomes readable while last session's routes are owed, no route goes off that session.
  - Hiding one of two routes that share a category before Wisp has read the packs turns the shared category off.
- **A path can still show under "points only"** (2026-12-23, from the review of PR 131; not seen in game). Turning on a route also
  shows subcategories that are on by default. If the pack didn't tag one with the achievement, the points and paths switches don't
  know it, so its path or points always show.
- **A pack's category-level `achievementId` can put an achievement on maps it doesn't cover (2026-09-24).**
  Lady Elyssa's AP pack tags its parent `goggles` category with Dive Master (335), so every diving goggle
  inherits it and Dive Master shows in Here on Dragon's End, Verdant Brink and the rest. Being reported to the
  pack. A Wisp guard ("ignore inherited ids") would also drop her real core markers; the clean check
  is 2.1's per-row maps: distrust an untagged pack objective on a map where none of the achievement's
  rows are. `StepPlaces` (0.33.2) reads those maps, so far only to skip maps whose steps are done. Players can hide the card meanwhile.
- **Noted by the Phase 54 review but outside its lens; all core-path and rare (2026-09-14).**
  - `PersistenceService.Reload`, when triggered from `Save()` on the autosave/debounce thread, calls
    `AchievementTrackerService.TrackAchievement`, and so mutates the unsynchronised tracked list
    off-thread.
  - `AchievementService.LoadPlayerAchievements` can overlap between `SubtokenUpdated` and the 5-minute
    poll.
  - `BitAlignmentService.GetAchievementsAsync` logs `OperationCanceledException` as a Warn on unload.
  - `Reload`'s "merged N" count increments even when `TrackAchievement` returns false at the 15-cap, and
    `AchievementTrackerService.Load` bypasses the cap.

  None is user-visible today. Fix the first two if the external-edit reload ever gets real use.

- **The BlishHUD build targets never remove a deleted `ref/` asset from the `.bhm` (found Phase 50,
  2026-09-14).** `BlishHUD.targets` copies `ref\**` into `$(OutDir)ref`, zips the whole output folder,
  then `RemoveDir`s that copy. The folder survives on this machine, though, so the next build copies over
  it without deleting what's gone, and the zip still carries every asset ever built. Five deleted PNGs
  showed up in a fresh `.bhm` until `bin/` and `obj/` were wiped. **After removing anything from `ref/`,
  delete `src/Wisp/bin` before trusting the `.bhm`.** Every Release build should start from a clean tree
  for the same reason.

- **A Blish HUD engine bug (found 2026-09-15, the cold-install crash).** It's filed as a note here.
  `Label { WrapText = true, HorizontalAlignment != Left }` overflows the stack every time Blish draws it.
  `SpriteBatchExtensions.DrawStringOnCtrl`'s per-line recursive call (Blish HUD source, commit `8aa65ba1`)
  passes `wrap` and the alignment through unchanged, against a rectangle that never shrinks, so it never
  terminates. Wisp's fix, in `AchievementTrackWindow`'s empty-state label, hard-wraps the text with a
  literal `\n` and sets `WrapText = false`. It's worth reporting against `blish-hud/Blish-HUD` at
  some point, since any module hits it the same way.

- **The guidance badge hides a wiki tier whenever any bit on the same achievement is pack-tagged (found
  testing Phase 29, 2026-09-11).** `GetGuidance` returns `Tagged` as soon as `remainingTagged > 0` on the
  map, before it asks whether other, unrelated bits are covered by a wiki coordinate or sector match. So an
  achievement that's mostly pack-tagged but has one wiki-only step shows `* Guided`, with no hint that
  anything is wiki-derived. That's working as designed. The badge answers "how well can we tell you what's
  left", and Tagged is the best evidence available for some of what's left. But it made Phase 29 hard to
  check by eye. My best test case (Spiritual Childcare) is also pack-tagged by one of my installed packs,
  so the badge alone couldn't confirm the new tiers fired. The per-bit answer is still visible in the
  Target List's "Next:" line and its tooltip. Those are computed per bit via
  `RemainingOnMap`/`FormatNearestText`, and show the sector-centroid tooltip wording whenever the nearest
  remaining objective is a wiki one, whatever the badge says. Still open: a second, quieter marker saying
  "some remaining steps are wiki-only" even when the headline tier is Tagged. No user has asked for it yet.
  (A related fix, showing the badge in the Target List at all, shipped 2026-09-11.)

- **The pack index reads the shared `markers` folder directly, with no dependency on Pathing's runtime
  state (Phase 15 design, re-surfaced 2026-09-11).** `MarkerPackIndexService` opens every `.taco`/`.zip`
  in `Documents\Guild Wars 2\addons\blishhud\markers\` itself, via TmfLib. It doesn't ask Pathing what's
  loaded or enabled. So turning off a pack's categories in Pathing's UI, or even disabling or uninstalling
  the Pathing module, changes nothing about what Wisp sees. The files are still in the shared folder, so
  the next load (cache-keyed on file name, length and mtime) finds them again. I hit this while trying to
  get a pack-free test for Phase 29. Restarting Blish didn't help, because the packs were only toggled off
  in Pathing, never removed from disk. To exclude a pack from our index, move its file out of that folder
  (disabling isn't enough), then restart Blish. The cache-miss path handles a changed file count correctly
  (confirmed by reading `PacksMatch`). There's no in-module setting to ignore marker packs; add one if this
  need comes up again.

## Risks

- **Wiki data hosting: the serving half is closed.** `AchievementService` downloads from our own public
  data repo, `evannadeau/gw2-blish-wisp-data`, so fresh installs get data whatever happens upstream.
  - What remains is staleness, and it's the only part of this risk left. The files started as
    byte-for-byte copies of the build dated `last-modified: Wed, 22 Apr 2026`, with `version.json` still at v9. That's five
    months of drift so far, and measured 2026-09-24: 268 live achievements are missing (ROADMAP 2.1). We
    serve the files but can't regenerate them: `Gw2WikiDownloader` as
    committed can't rebuild them (the cadence entry under Performance / robustness says what it can't
    do). Nothing is broken today, and it will stay the same until someone writes the generation half.
  - The vendored-snapshot fallback is still worth having and isn't affected by this change. It covers
    offline and AV-blocked first runs, which our own hosting does nothing for. Still unscheduled.
  - A smaller loose end: `DerivedSubpageGenerator` takes `subPages.json` (70 MB) as a local file, because
    no host we control serves it. It's build-time only. Keep an archived copy.

  *(Original entry 2026-09-06; updated 2026-09-08, 2026-09-09 and 2026-09-20.)*

## Closed

- **Card grid at one column (2026-09-12, revised 09-13).** Phase 40 sets `MinCardWidth` 380 for two
  columns, and the grid would drop to one column under ~770 px usable. It can't: `AchievementOverviewWindow`
  enforces a 900×680 minimum (`MinWindowSize`). Closed 2026-09-22.
- **Meta-event timers and Wizard's Vault objectives.** The API ties neither to a map, so both would mean
  more hand-maintained tables. Not going on the list.
- **Distance on Here cards: measure the first paint before making it the default (2026-09-13).** The place
  row shipped anyway in Batch F (Phase 40), and four load-test rounds reported no slowness. The
  measurement itself was never taken. Closed 2026-09-21 as overtaken by events. Reopen if anyone reports a
  slow Here paint.

## Explicitly out of scope

Pathing-style markers of our own, anything WvW/PvP,
and regenerating wiki data as a user-facing feature. Keeping our own hosted files fresh is a different
thing, and is in scope: see the scrape-cadence entry under Performance / robustness and the Risks section.
"Hosting our own data files" left this list on 2026-09-20. It was done, and cost far less than this line
assumed (ROADMAP gate item 6).
