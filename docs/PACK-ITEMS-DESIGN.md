# Pack items: design

Status: built in 0.12.25 (2026-12-20). The open questions are decided; see the end of this doc.

## Why

Path packs are for when I'm stuck, not a spoiler layer I wear all the time. Today it's all or nothing:
Hunt mode on turns on every tracked achievement's routes, and Hunt mode off also takes away the one-off
"show me this one" click. I want everything off by default and a quick, obvious way to show one route
when I need it.

## Current behavior

- **The setting.** `HuntMode`, a bool, default off (`Module.cs:125`), listed under Hunt & Esc
  (`SettingGroups.cs:36`) and passed into `HuntService` (`DependencyInjectionContainer.cs:148`).
- **Tracked.** With Hunt mode on, tracking an achievement enables its route (`HuntService.cs:202-213`);
  untracking reverts it (`:215-221`); turning Hunt mode on applies every tracked id, turning it off
  reverts everything (`:223-241`). Records persist in `Storage.HuntEnabledNamespaces` (`Storage.cs:25`).
- **Peek.** `Peek` (`HuntService.cs:154-170`) enables a route under an in-memory record. It's reverted
  on the next map change (`:243-254`), and tracking the same id takes the record over (`:261-276`). It's
  offered on the Here card's Guided badge (`AchievementCard.cs:253-257`, `:279-282`), the Target List
  menu (`AchievementTrackWindow.cs:1105-1109`) and the Inspector (`InspectorWindow.cs:1700-1711`). All
  three are gated on `CanPeek`, which needs Hunt mode on (`HuntService.cs:50`). There's no way to hide
  a peek again, and the badge looks the same before and after the click.
- **Only what Wisp enabled.** `ApplyNamespaces` records a namespace only if Pathing reported it
  inactive and Wisp flipped it (`:297`). Anything the user already had on is never recorded, so it's
  never turned off. Reverts skip a namespace another record still needs (`:369-375`), and a failed
  revert stays in the record and is retried (`:317-367`).
- **Parents.** `WalkAncestors` (`:379-386`) yields the leaf, then each ancestor, and every inactive one
  is enabled. Since 0.14.1 (#105) the order is root first, then down to the leaf. Pathing's "enable all parents?" prompt
  lives in its own menu click handler; Wisp calls `CategoryStates.SetInactive` through reflection
  (`PathingBridge.cs:117-135`), so the prompt never fires. Enabling every ancestor is what keeps the
  leaf visible, since Pathing hides a category when any ancestor is off.

## Proposed setting

`PackItems`, an enum setting (same pattern as `HereGuidanceFilter`), labelled "Pack items", replacing
`HuntMode` in the Hunt & Esc group:

| Value | Wisp does |
|---|---|
| **Off** (the default until 0.20.2) | Nothing on its own. A reveal click shows one route; Wisp reverts it. |
| **Tracked** (default) | Today's Hunt mode, plus reveal for untracked items. |
| **Leave alone** | Never touches Pathing. No reveal controls. |

`CanPeek` becomes `mode != LeaveAlone && pathingBridge.IsAvailable`. The "only what Wisp enabled" rule
holds in every mode, so there's no separate toggle for fishing, hero points or other non-achievement
categories: Wisp never recorded them and never touches them.

Switching modes: to Off, revert the tracked records and keep reveals; to Tracked, apply every tracked
id; to Leave alone, revert everything Wisp holds, then stop. That last revert is Wisp cleaning up its
own changes, not touching the user's.

**Migration.** On load, if `HuntMode` is true, set `PackItems = Tracked` and write `HuntMode = false`.
That's idempotent with no marker. `HuntMode` stays defined for a release so Blish can still read it,
but it's dropped from `SettingGroups.HuntEsc` and filtered out of the page. Hunt mode off maps to Off:
nothing turns on without a click, so nothing changes for those users until they ask. Downgrading after
migrating loses Hunt mode; acceptable.

## Reveal UX

- **Where.** The Here card's Guided badge stays the main control. Its tooltip says "Click to show this
  route in Pathing"; once revealed, the badge reads "Showing" in a distinct color and the tooltip says
  "Click to hide". The Target List menu item and Inspector button toggle the same way ("Show route in
  Pathing" / "Hide route in Pathing").
- **API.** Add `IsRevealed(id)` and `Hide(id)` to `IHuntService`; `Peek` keeps its name and becomes
  idempotent.
- **Reverting.** Click again to hide; changing maps hides every reveal (today's rule); completing the
  achievement reverts it (`RevertForCompletion`, `Module.cs:643`).
- **Tracking.** In Tracked mode, tracking a revealed id takes over its record (today's takeover), so
  the route stays on and untracking reverts it. In Off mode, tracking doesn't touch the reveal; since
  0.19.10, untracking hides it.

## Points and paths, one switch each (0.20.1)

Decided by the operator on 2026-12-23, after trying 0.20.0 (one setting for every route, plus two ticks in the Inspector): a route
has two switches, so you can start with the points and turn on the path if you get stuck. They're icons on the cards, and words in
the Inspector and the Target List's menu. This replaces the reveal badge and button under Reveal UX. `RoutePartsService` owns it.

- **On and off:** the first switch on shows the route, the last one off hides it.
- **Tracked mode**, the default since 0.20.2: tracking starts from **Tracked routes show** (points by default, paths or both). The switches still work, and with both off
  the route stays Wisp's with nothing drawn. Untracking forgets the choice.
- **Why not categories:** of the operator's 565 routes with both kinds, only 76 keep them fully apart. Pathing gives every marker
  and trail its own switches (in the world, on the map, on the minimap), so Wisp sets those and puts them back.
- **When:** Pathing builds new markers and trails on every map change and reload, so Wisp looks ten times a second, and only while a
  shown route leaves a part out.
- **One kind only:** one switch. That goes by the whole route; the tooltip says when it has none on this map (54 of the 565).
- **Shared categories:** they draw what either shown route wants.
- **Limits:** a hidden point can still show its interact prompt. Pathing's list still shows the category as on. Pathing's "Always"
  map settings win over the switches.

## One pack per achievement, and finished maps unticked (0.35.0)

**Why.** Wisp turned on every category of every pack that has the achievement. With the four packs used for testing, 725 of 1,750 achievements
are in two or three packs; for 707 of those, one pack has every map and step. And since 0.34.0 a finished map's points and paths were hidden
one by one while its checkbox in Pathing stayed ticked, so Pathing showed something else than the screen did.

**What a route needs** is now a set of leaf categories, not all of them (`RoutePacks`, `PackChoice`, `RouteNeeds`):

1. *By kind.* Points and paths are chosen separately, and only for the kinds that are on (the achievement's own choice or the setting, or shown
   again on a finished map). With *Points only*, a category that only has paths stays off.
2. *By pack.* A pack is the first segment of a category's name. Per kind, each pack covers the maps it has objectives on and the steps (`Bit`
   0 and up) it labels. Take the pack that covers the most, then add packs only while they cover something the ones before don't. Equal:
   Lady Elyssa (`leag`, `legs`), Tekkit (`tw_guides`), others by name, ReActif (`reactif`) last. A category Pathing doesn't know (its pack
   isn't loaded) doesn't count; if Pathing's tree can't be read, all do. All of a chosen pack's categories with that kind are needed.
3. *By map.* A needed category goes when, on every map it has objectives on, nothing of it should show: the map is finished for this
   achievement and the player didn't ask for its points or paths there again. So a category for one map goes when that map is done; one for
   23 maps stays until all are, and its points are hidden one by one as in 0.34.0.

A category with both kinds from a pack that's only chosen for its paths has its points hidden one by one: another pack shows the same spots.

**Packs the player had switched off.** In 0.34.0 the way to see a path once was to untick the other pack. Choosing that pack and leaving it off
would show nothing. So at the first look after a start, a pack that would be chosen but is off as a whole is passed over if another pack of
the route is on (what Wisp itself turned off counts as on). That also keeps the pack that's on when a better one was added between two
sessions. Every route is checked before the first box is switched, since packs share parents. It's forgotten when the achievement is untracked
or hidden.

**Finished maps are remembered** (`Storage.DoneMaps`, by achievement), because what's done is only known for the map the player is on. Without
that, every start would tick them all again. A map is checked again each time the player is on it; once it isn't done any more (a daily, an
undone tick), it's forgotten and its category goes back on. While it can't be told yet (`DoneOnMapRule.Answer` is null: no progress or map
data), what was remembered stands for a minute, or every start would tick and untick. Untracking, hiding or finishing the achievement forgets
them. Target List per character keeps them with each character's list.

**Ticking and unticking** stays with `HuntService` (`Reconcile`, for one route), by its old rule: Wisp only turns off what it turned on. Once a
second, and right after a click, `RoutePartsService` has it look at every shown route. When what a route needs changes:

- what's no longer needed and in Wisp's record goes off (parents too, once nothing needs them), unless another shown route needs it;
- what's newly needed goes on and into the record. What was needed before and is off now was unticked by the player in Pathing: it stays off,
  also when it's needed again later. A click on Show turns on all that's newly needed;
- at the first look after a start, what's needed then counts as needed before. After an update from 0.34.0 that takes the extra packs off.
  Only when a pack Wisp had on is gone does the one that takes its place go on;
- nothing is written while Pathing is loading, or right after a map change, when it's about to. What fails is tried again each second.

**A box the player ticked** before Wisp needed it isn't Wisp's to untick: on a finished map its points and paths are hidden one by one. A box Wisp
unticked because its map was done, and the player ticked again in Pathing, shows: that's the player asking for it. It's the player's from then
on; a parent Wisp had unticked too goes back on for it. To tell the two apart, and what the player had unticked from what goes back on with its map, `Storage.UntickedAsDone` has by achievement
the categories that are off only because their maps are done. Not by map: a category's box is the same on all of them. What stays on for another route, such as the
pack's own box, isn't in it until Wisp turns that off too: unticked before then, it was the player. A Pathing profile swap
and a Restore start that list again: what's on then is the profile's or the player's.

**Shown with nothing on.** Most achievements have one map, so a tracked route can have every box off and still be Wisp's to show
(`IsShownByTracking`): when it's off because its maps are done, or because both parts are off or the route only has the other one.

The wisp, the arrows, cards and Here read the pack index, not Pathing, so they still use every pack.

**Limits.** A box of Wisp's that the player unticks and ticks again is still Wisp's (see Edge cases). Ticking a box for a part that's switched
off in Wisp shows nothing, as before. A parent Wisp turned on goes off with the last category that needs it, which hides what the player
ticked under it meanwhile.

## Edge cases

- **Pathing missing or not ready.** `CanPeek` is false, so the badge falls back to the "Pathing isn't
  available" hint (`AchievementCard.cs:248-252`). In Tracked mode, an id tracked before Pathing was ready
  is never applied today (`HuntService.cs:263`). Fix: the first time the bridge turns available, run
  one apply pass over the tracked ids. Only once, so a route the user turned off in Pathing isn't
  forced back on at every map change.
- **Pack not loaded or partly tagged.** A route only covers what the pack tags. Namespaces Pathing
  doesn't know read as active (`PathingBridge.cs:61-65`), so they're never flipped or recorded. The
  existing PackNotLoaded hint stays. Wiki-only items get no reveal control (`AchievementCard.cs:215`).
- **User toggles in Pathing while Wisp holds state.** Turning off something Wisp holds: the later
  revert is a no-op. Turning on something Wisp didn't record: never touched. Turning on something Wisp
  already holds: Wisp can't tell, so the revert turns it off. Known limit; documented, not fixed.
- **Restart.** Pathing persists category state, but reveals are in memory, so a reveal open at
  shutdown stays on forever today. Fix: persist reveals in a new `Storage.PackItemsRevealed` and revert
  them on the first map change after load with Pathing ready. `HuntRevertOnUnload` covers both records.
  Since 0.19.9 it reverts on a disable, and on the next start after Blish closed: Pathing only saves its state from its
  own update loop, so a change made while Blish closes is lost.

## Test plan

There are no `HuntService` tests or fakes today. The test project links only Blish-free files
(`Wisp.Tests.csproj:11-33`), and `HuntService` takes a Blish `SettingEntry` and `Logger`. Step one is a
seam: pass `Func<PackItemsMode>` plus a `ModeChanged(old, new)` call from the wiring, and an
`Action<string>` for logging. Then link `HuntService.cs`, its interfaces and `MarkerPackIndex.cs` into
the test project and add four fakes: a Pathing bridge (inactive map, known-category set, call log,
availability and failure switches), a pack index, a tracker and a map service.

1. Off: tracking enables nothing; Peek enables leaf plus inactive ancestors; Hide reverts exactly those.
2. Tracked: today's tracked/untracked/takeover behavior, one test each.
3. Leave alone: no `TrySetInactive` calls from track, Peek or map change; switching to it reverts all.
4. Already-active namespaces are never recorded or turned off, in every mode.
5. Parents: for each leaf, the call log holds a `false` set for every ancestor that was inactive, and
   none for an ancestor that was already active.
6. Migration: `HuntMode` true gives Tracked and clears the bool; false gives Off; a second run is a no-op.
7. Restart: a persisted reveal is reverted on the first map change with Pathing available.
8. Pathing unavailable: reverts stay pending and retry; the one-time apply pass runs when it returns.

## Decisions

The five open questions, decided by the operator on 2026-12-21 (Discord DM, "Yes to your picks"):

1. Hunt mode off migrates to **Off**, so reveal clicks appear. Hunt mode on migrates to Tracked.
2. A reveal **survives a map change** and stays until you hide it (or finish the achievement, or switch to Leave
   alone; since 0.19.10 also when you untrack it, operator 2026-12-23). This replaces "changing maps hides every reveal" under Reveal UX.
3. The badge reads **"Showing"** while a route is revealed. Since 0.15.1 it reads **"Tracked"** when the route
   is on because the achievement is tracked (Tracked mode). Since 0.20.1 the two switches replace the badge.
4. Switching to **Leave alone reverts** what Wisp turned on.
5. Switching **Tracked to Off hides tracked routes right away**. Reveals stay.

What changed in the build because of decision 2:

- **Restart.** Reveals are persisted in `Storage.PackItemsRevealed` as planned, but since a map change no longer
  ends a reveal, a reveal open at shutdown comes back as a reveal after a restart (the badge reads "Showing" and a
  click hides it) instead of being reverted on the first map change. Test 7 checks that.
- **Failed hide.** A hide that Pathing can't apply stays in the reveal record so it's retried on the next map change
  or mode change, but it no longer shows as revealed.

Also found while building: when two routes share an ancestor, the second finds it already on and doesn't record
it, so reverting the first used to hide the second. The ancestor is now handed to the record that still needs it
and turned off once nothing does.
