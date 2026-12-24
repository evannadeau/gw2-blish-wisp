# No Spoilers: design

Status: built in 0.13.0 (2026-12-21) as three buttons; see "Decisions" at the end. Refs #97, #99. Builds on
`docs/PACK-ITEMS-DESIGN.md`.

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
on Blish's main thread, in chunks of about 2,000 per frame (stepped from `Module.Update`; see "How it's built"),
because the tree listener touches UI controls. (3) After the pass, never decide from
`GetNamespaceInactive` until the next rebuild; anything that re-enables routes right after uses the raw state. Not
measured in game yet: each pass logs its time and frame count. The file grows to about 30,000 lines (about 2 MB), written once.

## The buttons

Three one-shot action buttons at the top of the Hunt & Esc page, above the Pack items dropdown (`PathingHideRow`, added
through `SettingEntriesView`'s row-before hook; under the dropdown until 0.20.2), and the same three in the Target List's window menu:

- **Hide all**: every category in Pathing's tree gets an explicit off.
- **Restore**: turns back on what the snapshot says was on and is still off. Never turns anything off.
- **Hide story items**: the same as Hide all, scoped to story categories (below).

Pack items (Off / Tracked / Leave alone) is unchanged: it says what Wisp turns on; the buttons turn things off when
pressed. Nothing happens until a button is pressed, so installing or updating Wisp changes nothing in Pathing.
The buttons are greyed out (with the reason in the tooltip) while Pathing isn't installed or is loading its packs,
while Pack items is Leave alone (that mode promises Wisp never touches Pathing), and while a pass runs. Restore is
also greyed out when there's nothing to restore. Under the buttons, a short line gives the last result ("Hid 2,638
items", "Restored 2,638 items"); the menu shows it as a notification. The log gets the pass time and frame count.

## Snapshot and restore

The snapshot is the record of what Wisp turned off, the mirror of today's rule that Wisp only reverts what it turned on.

- **Stored** in `wisp/pathing_snapshot.json` next to `persistanceStorage.json`, not in `Storage`
  (`Models/Persistence/Storage.cs`), because it can hold 30,000 namespaces. Shape: `{"version":1,"wasOn":[...],
  "wasOff":[...]}`, written to a temp file and moved into place. The union is the "known" set. Logic in
  `PathingSnapshot` (pure, unit tested), file in `PathingSnapshotStore`.
- **Hiding** (Hide all or Hide story items): for each category in scope, record its raw state (explicit or default;
  not the inherited one), write the snapshot, and only then set every in-scope category that's on to off. If the
  snapshot can't be written, nothing is hidden. A category on now that Wisp doesn't hold is recorded as `wasOn`, even
  if an earlier press saw it off (the player turned it on since). A namespace held by a Wisp record
  (`HuntEnabledNamespaces`, `PackItemsRevealed`) keeps what an earlier press saw, else is recorded as `wasOff`, since
  it was on only because of Wisp. A category off now keeps what an earlier press saw, else is `wasOff`. Afterwards,
  tracked routes (in Tracked mode) and open reveals are re-applied (`HuntService.ReapplyAfterHide`), so they stay
  visible. Hide story items snapshots the same way, so Restore undoes it.
- **Restoring** turns on every `wasOn` namespace that is still off, and turns nothing off. Anything the player turned
  on meanwhile stays on. A namespace whose pack isn't loaded is skipped and kept, because the string overload would
  write a permanent override. Then any namespace in a Wisp record that the snapshot says was on is dropped from that
  record (`HuntService.DropFromRecords`), so a later route hide doesn't turn off something the player had on. Every
  loaded namespace is then forgotten (except a failed write); the file is deleted once it's empty.
- **Pressing again**: Hide story items then Hide all hides the rest; the first press's record stands for what it saw.
  There is no "un-hide just the non-story part": Restore restores everything Wisp hid.

## What counts as a story category

Rule (checkable, applied to the topmost match, which hides its whole subtree):

- **A. Story folder:** the last namespace segment is `story` or ends in `_story`, or the display name is exactly
  "Story" or "Story Achievements".
- **B. Story achievement:** the category's own `achievementId` is in the API's Story Journal group
  (`/v2/achievements/groups`), shipped as a new `story_journal_achievements.json` in `gw2-blish-wisp-data` (1,912 ids).
  Wisp's existing `story_achievements.json` covers only 1,547 of them (and adds 265 that aren't Story Journal).
- **Excluded:** categories whose display name contains "Insight" (mastery insights), with everything under them. Since
  0.14.1 (#103) this holds inside a matched story folder too: the Insight and the folders above it up to the match stay
  on (an off ancestor would hide it), and their other children are turned off one by one.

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

- **Settings:** the three buttons above with one-line tooltips (#99 asks for short ones) and a result line. Since 0.22.0 on
  the Profiles page, and Restore goes by the loaded profile (docs/PER-CHARACTER-DESIGN.md).
- **Target List:** the window menu gets "Hide all pack items in Pathing", "Restore Pathing" and "Hide story items in
  Pathing", enabled by the same rules when the menu opens.
- **Reveal badge:** no change. After Hide all, every route reads "Click to show". After Hide story items, a non-story
  route may already be on; a reveal then records nothing and reads "Showing", as today.

## Interaction with Pack items modes

- **Off:** reveals work as today; hidden categories make reveal the normal way to see a route.
- **Tracked:** the sweep re-applies tracked routes, so tracking still shows them.
- **Leave alone:** switching to it reverts Wisp's routes (as today), then restores the snapshot (Wisp undoing its own
  change), and the buttons grey out. If Pathing isn't ready at that moment, the restore runs once it is.
- `HuntRevertOnUnload` does not restore. Hidden is the state the player chose and Pathing keeps it across restarts.

## Edge cases

- **Pathing not ready, or its tree not built yet:** the buttons are greyed out (`PathingBridge.IsTreeReady`: Pathing
  up, root has categories, `PackInitiator.IsLoading` false). An empty tree is never read as "nothing to hide".
- **Pack added or updated later:** nothing happens on its own (the buttons are one-shot). Pressing Hide all again
  hides the new categories and records them.
- **Renamed namespaces:** the old ones sit unused in the snapshot (restore skips them as not loaded).
- **Snapshot file missing or unreadable:** Restore says "Nothing to restore" and the log says why. A "turn every
  category back to its pack default" fallback is not built.

## How it's built

- **Bridge** (`PathingBridge`, still the only reflection): `IsTreeReady`, `TryGetCategories` (namespace, display
  name, own `achievementid` attribute, raw inactive via `GetCategoryInactive(Category)`, and the category object as a
  handle), `TryGetRawInactive`, and `SetInactiveManyAsync`, which writes through `SetInactive(Category, bool)` in
  chunks of 2,000, one chunk per frame from `Module.Update` (`ChunkedPass`). Blish's `QueueMainThreadUpdate` can't
  spread the chunks: it drains its queue in a loop, so a re-queued call runs in the same frame.
- **Raw state:** `HuntService.EnableRoute` now reads each category's own state (`TryGetRawInactive`) instead of
  Pathing's evaluated view, which lags a hide pass by up to 100 ms. It walks every ancestor anyway, so this still makes
  the leaf visible, and it no longer records (and later turns off) a leaf the player had on under an unticked parent.
- **Hide service** (`PathingHideService`, Blish-free, linked into `Wisp.Tests`): the three buttons, the snapshot, the
  Leave alone restore. Each operation hops to the main thread first; one runs at a time.
- **Story list:** `StoryJournalSource` fetches `story_journal_achievements.json` (a JSON array of the 1,912 Story
  Journal achievement ids, from the wisp-data repo) on the first Hide story items press and caches it for a week. If
  it can't be had, Hide story items uses story folders only and the result line says so.

Tests (`PathingHideServiceTests`, `PathingSnapshotTests`, `StoryCategoryRuleTests`, `ChunkedPassTests`): explicit offs
on every category and the start state recorded; snapshot written before any write, and nothing hidden if it fails;
a reveal after Hide all turns on the leaf and its ancestors only; tracked routes and open reveals stay visible, even
with a stale evaluated view; Wisp-held namespaces snapshot as `wasOff`; Restore never turns anything off, keeps what
the player turned on, skips unloaded packs and keeps them, and drops was-on namespaces from Wisp's records; the story
rule on a fixture tree (folders and Story Journal ids hit, "history" and "Insight" don't, topmost takes its subtree);
folders-only fallback; nothing recorded while Pathing isn't ready; Leave alone greys the buttons and restores, now or
once Pathing is ready.

## Decisions

The tester's answers to the five questions (2026-12-21):

1. **Shape:** not a dropdown. Three one-shot action buttons, Hide all, Restore and Hide story items, with Pack items
   in Settings and in the Target List window menu. Pack items keeps Off / Tracked / Leave alone.
2. **Story means** story folders plus Story Journal achievement ids, without mastery insights.
3. **LW map achievements** count as story.
4. **Switching to Leave alone restores Pathing**, as it reverts Wisp's routes.
5. **No new default behavior:** nothing happens until a button is pressed.

After the first in-game test (2026-12-22), 0.15.2 labelled Hide all "(No Spoilers)" on the button and in the Target
List's menu. 0.15.3 took the label off again the same day: the Story tab lists chapters ahead of the player, so Wisp
doesn't promise "spoiler-free" anywhere. This page keeps its old name.
