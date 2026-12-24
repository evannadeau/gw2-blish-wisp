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

A new page in the Settings menu, **Profiles**, last on the left (operator, 2026-12-24). Everything on it is **off** or unused
by default:

```
Settings         | Profiles
  Guide wisp     |
  Target List    | Target List
  Inspector      |   [ ] Each character keeps its own Target List                    [Untrack all]
  General        |
  Hunt & Esc     | Pathing profile
> Profiles       |   Loaded  [ Story run        v ]              [Copy] [Rename] [Delete]
                 |   [ ] Remember the profile per character
                 |       New characters use  [ the loaded one  v ]
```

0.21.0 brings the page with its Target List part; the Pathing part joins it in 0.22.0. Pack items, Tracked routes show and the
Hide and Restore buttons stay on Hunt & Esc.

**Target List per character**

- **Turning it on:** the character you're on keeps what's there now. A character Wisp hasn't seen yet starts with a copy,
  so nobody meets an empty list and thinks it was lost.
- **Untrack all** (new, asks once first) empties the current list: the quick start for a fresh character.
- **Turning it off:** what's on now becomes the shared list again. The saved lists are kept. If it's turned back on later,
  the character you're on takes what's there now, and the others return to what they had.

**Pathing profiles** (operator's idea, 2026-12-24)

- A profile is a named set of Pathing's on/off choices. There's one to begin with, **Main**: whatever is on now.
- **Changes save themselves.** Turn markers on or off in Pathing as usual; they belong to the profile that's on.
- **Load** by picking one in the dropdown. **Copy** makes a new profile from the one that's on and switches to it, so it's
  also "save as". **Rename** and **Delete** do what they say; Delete asks
  once and loads the first of the others, for every character that used it. The last one can't be deleted.
- Changes save themselves, so there's no undo: the tooltip on Copy says to copy first when trying things out.
- **Remember the profile per character:** each character comes back to the profile it last used. Two can share one, and
  then a change on either shows on both. A character Wisp hasn't seen yet uses the one picked under "New characters use".
- With that off, the profile that's on stays on for every character.
- **Pack items on Leave alone:** Wisp never touches Pathing, so profiles are greyed out and the tooltip says why.

## What is kept where

| Data | Kept by | Why |
|---|---|---|
| Tracked list, and its limit of 15 | character | The point of the feature. |
| Points/paths choice of each route | character | Belongs to the tracked route. |
| Routes switched on by hand | character | Same. |
| Pathing's category choices | profile | The point of the feature. |
| What Hide all / Hide story items turned off | profile | Restore in one profile must not turn on another's markers. |
| Progress, hand ticks, picked-up pins | shared | Achievements are account-wide. |
| "Not interested" and "Not today" | shared | They're about an achievement, not a character. |
| Settings, window places | shared | One setup per player. |

Character names are unique in GW2, so characters on a second account get their own list as well. Hand ticks would still
be shared between two accounts; that's an existing gap and goes to the backlog.

## Approaches considered

1. **Named Pathing profiles in Wisp, remembered per character (the operator's direction, 2026-12-24).** One profile can serve
   several characters, and it's useful with one character too. Uses the category read and write that Hide and Restore
   already have, and one owner for every change to Pathing.
2. **A hidden copy of Pathing's choices per character, plus snapshots.** Nothing to name, but two ideas to learn, and
   characters that should match drift apart.
3. **A separate module.** Helps people who don't use Wisp. But Wisp turns routes on and off in the same switches, so the
   module would save Wisp's routes as the player's choices, and each would undo the other. Could be split out later.
4. **Swapping Pathing's `category_preferences.txt`.** Pathing reads it only when its packs load, and writes over it.

Profiles hold Pathing's choices only: not the Target List, and not the routes Wisp has turned on.

## How a switch works

A new `CharacterSwitchService` (Blish-free, so the tests can link it) owns the order. It starts when Mumble gives a name
that differs from the last one. No name (character select, loading) changes nothing.

**Tracked list**, at once:

1. Save the old character's list, points/paths choices and hand-shown routes.
2. Turn off the old character's routes by the existing rule: only what Wisp turned on.
3. Put in the new character's list and choices, then turn on its routes.

**Pathing profile**, once Pathing has loaded its packs, on a character change or a pick in the dropdown:

1. Turn off all of Wisp's routes.
2. Read every category's own state and write it to the old profile's file. Categories Wisp still holds are saved as
   off. **If the file can't be written, stop: nothing in Pathing is changed.**
3. Change only the categories that differ in the new profile, parents first.
4. Turn Wisp's routes back on for the list that's now current.

Pathing itself saves the choices that are on, so the profile that's on needs no saving as you play: its file is written
when you leave it, copy it, or change characters.

If a character change swaps both, routes go off once, both are swapped, and routes come back once.

The log has timings for a pass of 33,000 categories, about the worst case: 175 to 277 ms, spread over 17 frames.

### Cases that need care

- **Untracking forgets a route's points/paths choice** (`RoutePartsService`), so a switch can't be a run of untracks and
  tracks. The tracker gets a `Replace` for the whole list, and the choices are saved before it and loaded after.
- **Closing on one character and starting on another.** Wisp records whose state is live, one character for the list and
  one profile for Pathing. On start, what's on is still the old one's, so it's a normal switch. Routes left from the last
  session are settled first (`SettleLastSession`).
- **A crash or exit halfway.** Before step 3 the target profile is recorded as "being applied", and cleared once the pass
  is done and Pathing has had time to save (it saves every 5 seconds). If it's still there on the next start, Wisp applies
  that profile again and doesn't save the half-changed state over any other.
- **Switching again during a switch.** The running pass finishes, then the latest name is applied. Names in between are skipped.
- **Hide, Restore and switch at once.** They share the hide service's one-at-a-time rule, so a switch waits.
- **Packs not loaded.** Their categories stay in the profile's file and are applied when the pack is loaded at a switch.
  A category the file doesn't know (a new pack) is left as it is.
- **Renamed character.** Reads as a new one and starts with a copy. The old name's data stays. The same goes for a deleted
  character whose name is used again: it gets the old list and profile. Rare enough to leave.

## Storage

- `persistanceStorage.json` gets `Characters` (name to list, choices, hand-shown routes, profile), the live character, the
  live profile and the profile for new characters.
  `TrackedAchievements` and the rest stay as the **current** character's, so an older Wisp and the outside-edit merge
  still work. Missing fields read as "off", so no migration.
- `wisp/profiles/` gets one compressed file per Pathing profile, with what Restore remembers for it. A full copy is 2.3 MB as text and 176 KB
  compressed, and these folders are often synced. Written to a temp file and moved into place, like the hide snapshot. The
  file name is an id and the profile's name is inside, so any name works and a rename moves nothing.
- Nothing is written there until a second profile is made.
- An unreadable file is moved aside, never overwritten. That profile then takes what's on now, and says so.

## Delivery

Two builds, so a problem in one is easy to place:

1. **0.21.0:** Tracked list per character, Untrack all.
2. **0.22.0:** Pathing profiles, and remembering them per character.

**Tests:** each case above, with fakes for Pathing and the clock: lists and profiles alone and together, a failed write, a crash
at each step, copy, rename and delete, a new character with and without a picked profile, two characters on one profile, a fast double switch, a start on another character, shared categories between two characters' routes.
**In game:** two characters with different lists and profiles; one profile with Hide all on; close on one, start on the other; Restore on each.

## Not in this

Profiles for the Target List, sharing profiles between players, per-character settings, separate hand ticks per account.
