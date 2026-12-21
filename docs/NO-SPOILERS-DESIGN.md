# No Spoilers: design

Status: proposed for 0.13.0 (2026-12-21). Refs #97, #99. Builds on `docs/PACK-ITEMS-DESIGN.md`.

## Why

A new player's Pathing shows every category. Pack items Off never turns anything off. The tester wants to hide every
pack item (packs stay loaded so Wisp can still show one route) with a snapshot to restore, or hide story items only.

## What the tester's install looks like (read only)

| Pack | Categories | Carry an achievement id | Default off |
|---|---|---|---|
| LadyElyssa.taco (`legs`) | 9,466 | 0 | 4 |
| LadyElyssaAP.taco (`leag`) | 6,064 | 947 | 0 |
| tw_ALL_IN_ONE.taco (`tw_guides`) | 14,628 | 938 | 0 |

30,158 categories, no namespace shared. `markers/data/states/category_preferences.txt` is empty (every category at
its pack default: "everything on"). The older `data.bak` copy has 265 explicit offs (`-legs.gathering`,
`-tw_guides.tw_fishing`, ...), a good restore fixture.

## How Pathing stores the state (Pathing source, `State/CategoryStates.cs` at 9808b0d)

- One dictionary of explicit overrides, namespace to on/off. No entry means the pack's `DefaultToggle`. Setting a
  category to its default removes the entry, which is what keeps the file small.
- `SetInactive` writes the dictionary, raises `CategoryInactiveChanged` and sets two dirty flags. The file is saved at
  most every 5 s and the inherited "is it hidden" array is rebuilt at most every 100 ms. So one call is cheap, and
  a burst of calls costs one save and one rebuild.
- A category is hidden when it or any ancestor is off. The only change listener is Pathing's open category tree, a
  linear search of its visible nodes per change (`UI/Controls/NodeTree/TreeView.cs:316`).

Wisp reaches this through `PathingBridge` (`src/Wisp/Services/PathingBridge.cs:117-135` for set, `:39-59` for get),
which calls the string overload. That does a `RootCategory.Find` per call. `GetNamespaceInactive` reads the rebuilt
array, so it can be up to 100 ms stale.

### Turning off only the top folders doesn't work

Three writes (`legs`, `leag`, `tw_guides`) would hide everything, but a reveal turns on every inactive ancestor
(`HuntService.cs:422-455`, `WalkAncestors` at `:580-587`), and turning `tw_guides` back on brings back every sibling
without an override: all of them. So every category in scope gets its own explicit off.

### Is one pass of 30,000 writes safe?

Yes, with three rules. (1) Enumerate the tree once from `RootCategory` (a `PathingCategory` is an enumerable of its
children) and call the `SetInactive(PathingCategory, bool)` overload, so there's no `Find` per write. (2) Run the pass
on Blish's main thread (`GameService.Overlay.QueueMainThreadUpdate`, already used at `Module.cs:559`), in chunks of
about 2,000 per frame, because the tree listener touches UI controls. (3) After the pass, never decide from
`GetNamespaceInactive` until the next rebuild; anything that re-enables routes right after uses the raw state. Not
measured in game: Phase 1 logs the pass time. The file grows to about 30,000 lines (about 2 MB), written once.

## Proposed setting

A second dropdown under Pack items in the Hunt & Esc group (`SettingGroups.cs:41-43`): **Hide in Pathing**, values
**Nothing** (default), **Story items**, **Everything**. Pack items says what Wisp turns on; this says what starts off.
It's disabled while Pack items is Leave alone, since that mode promises Wisp never touches Pathing.

## Snapshot and restore

The snapshot is the record of what Wisp turned off, the mirror of today's rule that Wisp only reverts what it turned on.

- **Stored** in `wisp/pathing_snapshot.json` next to `persistanceStorage.json`, not in `Storage`
  (`Models/Persistence/Storage.cs`), because it can hold 30,000 namespaces. Shape: scope, `wasOn` list, `wasOff` list.
  The union is the "known" set.
- **Hiding** (a sweep): for each category in scope that isn't known, record its raw state (explicit or default; not
  the inherited one), then set it off. A namespace held by a Wisp record (`HuntEnabledNamespaces`,
  `PackItemsRevealed`) is recorded as `wasOff`, since it was on only because of Wisp. Afterwards, tracked routes (in
  Tracked mode) and open reveals are re-applied, so they stay visible.
- **Restoring** turns on every `wasOn` namespace that is still off, and turns nothing off. Anything the player turned
  on meanwhile stays on. A namespace whose pack isn't loaded is skipped and kept, because the string overload would
  write a permanent override. Then any namespace in a Wisp record that the snapshot says was on is dropped from that
  record, so a later Hide doesn't turn off something the player had on.
- **Scope changes**: Story to Everything sweeps the rest. Everything to Story restores the non-story part. Nothing
  restores all and deletes the file.

## What counts as a story category

Rule (checkable, applied to the topmost match, which hides its whole subtree):

- **A. Story folder:** the last namespace segment is `story` or ends in `_story`, or the display name is exactly
  "Story" or "Story Achievements".
- **B. Story achievement:** the category's own `achievementId` is in the API's Story Journal group
  (`/v2/achievements/groups`), shipped as a new `story_journal_achievements.json` in `gw2-blish-wisp-data` (1,912 ids).
  Wisp's existing `story_achievements.json` covers only 1,547 of them (and adds 265 that aren't Story Journal).
- **Excluded:** categories whose display name contains "Insight" (mastery insights).

How reliable it is on these packs:

| | LadyElyssa | LadyElyssaAP | Tekkit |
|---|---|---|---|
| A: folders, categories under them | 0 | 13 / 777 | 5 / 393 |
| A precision (under a folder, has an id, id is Story Journal) | n/a | 592 of 594 | 359 of 367 |
| A recall (Story Journal achievements inside folders) | n/a | 275 of 537 | 92 of 266 |
| A or B, categories hidden | 0 of 9,466 | 2,638 of 6,064 | 1,351 of 14,628 |

A is precise but finds a third to a half. B fills in the rest and is where it fails: the API's episode categories
also hold that episode's map achievements and mastery insights, so B flags "Rock Collector" and 74 "... Insight"
nodes under Tekkit's Mastery Points (hence the exclusion). A plain substring "story" matches "history" ("A History
Most Violent"), so A is anchored. Tekkit has no story folder for HoT, PoF or LW2 to LW5. LadyElyssa has no ids and no
story folder, so nothing in it is hidden (right for gathering, hero points, fishing), but its 54 "Story Choice" nodes
under Key Farm are missed. Other packs are only as good as their naming and tagging. Verdict: usable with a visible
count ("Hid 2,638 story categories"), not reliable enough to promise.

## UI

- **Settings:** the dropdown above with a one-line tooltip (#99 asks for short ones). Nothing is the restore.
- **Target List:** the window menu (`AchievementTrackWindow.cs:1995-2007`) gets "Hide story items in Pathing", "Hide
  all pack items in Pathing" and "Restore Pathing", checked to match the setting.
- **Reveal badge:** no change. Under Everything, every route reads "Click to show". Under Story items, a non-story
  route may already be on; a reveal then records nothing and reads "Showing", as today (`HuntService.cs:217-218`).

## Interaction with Pack items modes

- **Off:** reveals work as today; hidden categories make reveal the normal way to see a route.
- **Tracked:** the sweep re-applies tracked routes, so tracking still shows them.
- **Leave alone:** switching to it restores the snapshot first (Wisp undoing its own change), then locks the dropdown.
- `HuntRevertOnUnload` does not restore. Hidden is the state the player chose and Pathing keeps it across restarts.

## Edge cases

- **Pathing not ready, or its tree not built yet:** the setting is the desired state and the sweep waits, like
  `EnsureInitialApply` (`HuntService.cs:362-380`). An empty tree must never be read as "nothing to hide".
- **Pack added or updated later:** new namespaces aren't known, so the next sweep hides them. Sweeps run on Pathing's
  `PackInitiator.LoadMapFromEachPackFinished` (public, noted in `docs/PATHING-PR.md`), added to `PathingBridge` so it
  stays the only reflection, with Wisp's map change as a fallback. New categories can show for a moment until then.
- **Renamed namespaces:** the old ones sit unused in the snapshot (restore skips them); the new ones are swept.
- **Snapshot file missing or unreadable:** restore can't know the old state. It offers "Turn every category back to
  its pack default" behind a confirm, and logs why.

## Phased plan

1. **Bridge:** `TryGetCategories` (namespace, display name, achievement id, raw inactive, loaded) and a chunked
   main-thread `TrySetInactiveMany`, with a timing log. Fake bridge gains a parent-inheritance model and a 100 ms
   stale evaluated view.
2. **Hide service** (`PathingHideService`, Blish-free, linked into `Wisp.Tests` like `HuntService`): sweep, snapshot,
   restore, scope changes, plus a `HuntService.ReapplyAfterHide` hook under its lock.
3. **Story rule:** `StoryCategoryRule` (pure) and the data file.
4. **UI and setting**, CHANGELOG 0.13.0.

Tests:

1. Everything sets an explicit off on every category; `wasOn`/`wasOff` match the start state. A reveal then turns on
   the leaf and its ancestors only; siblings stay off. Tracked routes stay visible, even with a stale evaluated view.
2. Restore from the `data.bak` 265 offs: those stay off, the rest comes back. It never turns anything off, and a
   category the player turned on stays on. Wisp-held namespaces snapshot as `wasOff`; records lose any that were on.
3. A new category after a sweep is hidden and recorded; a known one the player turned on is left alone.
4. Pathing unavailable or tree empty: nothing recorded; sweep and restore run once it's ready.
5. Story rule on a fixture tree: folders and Story Journal ids hit, "history" and "Insight" don't, topmost only.
6. Scope changes Story, Everything, Story, Nothing, and Leave alone restoring then locking.

## Decisions needed from the tester

1. **Shape:** a separate "Hide in Pathing" dropdown (recommended, it works with Off and Tracked) or new Pack items values.
2. **Story means** folders plus Story Journal achievements, without mastery insights (recommended), or folders only
   (precise, misses half), or also insights.
3. **LW map achievements** (for example "Rock Collector") count as story? Recommend yes: the game files them under
   the episode.
4. **Switching to Leave alone restores Pathing?** Recommend yes, same as it reverts Wisp's routes today.
5. **Default** for new installs: Nothing (recommended), so installing Wisp changes nothing until asked.
