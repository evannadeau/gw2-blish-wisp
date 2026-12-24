# Per character: design

Status: proposed 2026-12-24, not built. Read against 0.20.2 and Pathing's source.

## Why

Players use different characters for different things. A new character replaying the story wants story markers and few
targets; a main hunting achievements wants the opposite. Today the Story tab is the only part of Wisp that knows which
character you're on. The tracked list, the routes and Pathing's own on/off choices are shared by all of them.

**Goal:** log in to a character and find its list and its markers as you left them, with nothing to press.

**This has failed if** anyone loses a tracked list or their Pathing choices, or if players who never turn it on notice
anything at all.

## What the player sees

Two settings under Hunt & Esc, both **off** by default:

```
Per character
  [ ] Tracked list per character      Each character keeps its own Target List and routes.   [Untrack all]
  [ ] Pathing choices per character   Each character keeps its own markers on and off in Pathing.

Pathing snapshots                                                              [Save what's on now...]
  Story run        (new characters)   [Load] [Delete]
  Map completion                      [Load] [Delete]
```

- **Turning one on:** the character you're on keeps what's there now.
- **A character Wisp hasn't seen yet** starts with the snapshot marked "new characters" for its markers. With none marked,
  it starts with a copy of what's on when it first logs in. Its Target List always starts as a copy, so nobody meets an
  empty list and thinks it was lost.
- **Pathing snapshots** (operator's idea, 2026-12-24): save Pathing's on/off choices under a name and load them on any
  character. One can be marked for new characters. They work with both settings off too. Loading one replaces what's on
  now, so Wisp first keeps the current choices as "Before the last load", which can be loaded to go back.
- **Untrack all** (new, asks once first) empties the current list: the quick start for a fresh character. For markers,
  the Hide all button already does that.
- **Turning one off:** what's on now becomes the shared state again. The saved characters are kept. If it's turned back
  on later, the character you're on takes what's there now, and the others return to what they had.
- **Pack items on Leave alone:** Wisp never touches Pathing, so the second setting is greyed out and its tooltip says why.

## What is kept per character

| Data | Setting | Why |
|---|---|---|
| Tracked list, and its limit of 15 | Tracked list | The point of the feature. |
| Points/paths choice of each route | Tracked list | Belongs to the tracked route. |
| Routes switched on by hand | Tracked list | Same. |
| Pathing's category choices | Pathing choices | The point of the feature. |
| What Hide all / Hide story items turned off | Pathing choices | Restore on one character must not turn on another's markers. |
| Progress, hand ticks, picked-up pins | shared | Achievements are account-wide. |
| "Not interested" and "Not today" | shared | They're about an achievement, not a character. |
| Settings, window places | shared | One setup per player. |

Character names are unique in GW2, so characters on a second account get their own list as well. Hand ticks would still
be shared between two accounts; that's an existing gap and goes to the backlog.

## Approaches considered

1. **In Wisp, two settings (picked by the operator, 2026-12-24).** Uses the category read and write that Hide and Restore
   already have, and one owner for every change to Pathing.
2. **A separate module for Pathing's choices.** Helps people who don't use Wisp. But Wisp turns routes on and off in the same
   switches, so the module would save Wisp's routes as the player's choices, and each would undo the other. Could still be
   split out later.
3. **Named profiles assigned to characters.** More flexible, but every character would need one picked. Snapshots give most
   of it: a saved setup to start from, after which each character goes its own way.
4. **Swapping Pathing's `category_preferences.txt`.** Pathing reads it only when its packs load, and writes over it.

Snapshots hold Pathing's choices only: not the Target List, and not the routes Wisp has turned on.

## How a switch works

A new `CharacterSwitchService` (Blish-free, so the tests can link it) owns the order. It starts when Mumble gives a name
that differs from the last one. No name (character select, loading) changes nothing.

**Tracked list**, at once:

1. Save the old character's list, points/paths choices and hand-shown routes.
2. Turn off the old character's routes by the existing rule: only what Wisp turned on.
3. Put in the new character's list and choices, then turn on its routes.

**Pathing choices**, once Pathing has loaded its packs:

1. Turn off all of Wisp's routes.
2. Read every category's own state and write it to the old character's file. Categories Wisp still holds are saved as
   off. **If the file can't be written, stop: nothing in Pathing is changed.**
3. Change only the categories that differ for the new character, parents first.
4. Turn Wisp's routes back on for the list that's now current.

With both on, routes go off once, both parts are swapped, and routes come back once.

The log has timings for a pass of 33,000 categories, about the worst case: 175 to 277 ms, spread over 17 frames.

**Loading a snapshot** is the same Pathing pass, with the snapshot in place of the new character's file: routes off, write
"Before the last load" (stop if that fails), change what differs, routes back on. It also clears what Restore remembers,
since the snapshot is now what the player wants.

### Cases that need care

- **Untracking forgets a route's points/paths choice** (`RoutePartsService`), so a switch can't be a run of untracks and
  tracks. The tracker gets a `Replace` for the whole list, and the choices are saved before it and loaded after.
- **Closing on one character and starting on another.** Wisp records whose state is live, one name for the list and one for
  Pathing: they can differ while Pathing is off or loading. On start, the saved state is still the old character's, so it's
  a normal switch. Routes left from the last session are settled first (`SettleLastSession`).
- **A crash or exit halfway.** Before step 3 the target character is recorded as "being applied", and cleared once the pass
  is done and Pathing has had time to save (it saves every 5 seconds). If it's still there on the next start, Wisp applies
  that character again and doesn't save the half-changed state over anyone's.
- **Switching again during a switch.** The running pass finishes, then the latest name is applied. Names in between are skipped.
- **Hide, Restore and switch at once.** They share the hide service's one-at-a-time rule, so a switch waits.
- **Packs not loaded.** Their categories stay in the character's file and are applied when the pack is loaded at a switch.
  A category the file doesn't know (a new pack) is left as it is.
- **Renamed character.** Reads as a new one and starts with a copy. The old name's data stays. The same goes for a deleted
  character whose name is used again: it gets the old state. Rare enough to leave.

## Storage

- `persistanceStorage.json` gets `Characters` (name to list, choices, hand-shown routes) and the two live names.
  `TrackedAchievements` and the rest stay as the **current** character's, so an older Wisp and the outside-edit merge
  still work. Missing fields read as "off", so no migration.
- `wisp/characters/` gets one compressed file per character for Pathing. A full copy is 2.3 MB as text and 176 KB
  compressed, and these folders are often synced. Written to a temp file and moved into place, like the hide snapshot. The
  file name is a hash of the character's name, since names can hold letters Windows treats as equal; the name is inside.
- `wisp/snapshots/` holds the snapshots in the same format, about 176 KB each at most.
- An unreadable file is moved aside, never overwritten. That character then starts like a new one.

## Delivery

Two builds, so a problem in one is easy to place:

1. **0.21.0:** Tracked list per character, Untrack all.
2. **0.22.0:** Pathing choices per character, with what Restore remembers, and Pathing snapshots.

**Tests:** each case above, with fakes for Pathing and the clock: both settings alone and together, a failed write, a crash
at each step, a snapshot load and going back, a new character with and without a marked snapshot, a fast double switch, a start on another character, shared categories between two characters' routes.
**In game:** two characters with different lists; one with Hide all on; close on one, start on the other; Restore on each.

## Not in this

Snapshots of the Target List, assigning a snapshot to a character for good, per-character settings, separate hand ticks per account.
