# Per character: design

Status: agreed with the operator 2026-12-24. Built: the Target List part in 0.21.0, profiles in 0.22.0. Read against 0.20.2 and Pathing's source.
`PROFILES-PAGE-DESIGN.md` (0.24.0) adds the All characters list, and replaces what this says about the page's order and about how a
new character's Target List starts. Since 0.28.0 it also has the Pathing part of the page, and what happens when either box is turned
off and on again.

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
  Inspector      |   [ ] Target List per character      [Untrack all]  12 tracked now
  General        |
  Hunt & Esc     | Pathing profile
> Profiles       |   Loaded  [ Story run        v ]              [Copy] [Rename] [Delete]
                 |   [ ] Each character keeps its own changes on top
                 |       12 changes on this character   [Add to the profile] [Drop]
                 |       New characters use  [ the loaded one  v ]
```

0.21.0 brings the page with its Target List part; the Pathing part joins it in 0.22.0. **Hide all**, **Hide story
items** and **Restore** move here with it, under the loaded profile (operator, 2026-12-24): hiding everything and turning on
what you want is how a base gets made. Pack items and Tracked routes show stay on Hunt & Esc.

**Target List per character**

- **Turning it on:** the character you're on keeps what's there now. A character Wisp hasn't seen yet starts with an
  empty list (0.24.0; it was a copy before).
- **Untrack all** (new, asks once first) empties the current list: the quick start for a fresh character.
- **Turning it off:** what's on now becomes the shared list again. The saved lists are kept. If it's turned back on later,
  the character you're on takes what's there now, and the others return to what they had. (0.28.0: with its own list added, when it
  was turned off on another character.)

**Pathing profiles** (operator's idea, 2026-12-24)

- A profile is a named set of Pathing's on/off choices. There's one to begin with, **Main**: whatever is on now.
- **Load** by picking one in the dropdown. **Copy** makes a new profile from what's on now and switches to it, so it's also
  "save as". **Rename** and **Delete** do what they say; Delete asks once and loads the first of the others, for every
  character that used it. The last one can't be deleted.
- **With the checkbox off,** the loaded profile is on for every character, and what you turn on or off in Pathing is saved
  into it. There's no undo: the tooltip on Copy says to copy first when trying things out.
- **With it on,** the profile is a base that characters share, and each character has a layer on top: only the markers it
  has different, on or off.
  - Each character comes back to the profile it last used, with its layer. One Wisp hasn't seen yet gets the profile
    picked under "New characters use", with an empty layer.
  - What you turn on or off in Pathing goes in the layer of the character you're on. The base doesn't change by itself.
  - **Add to the profile** moves the layer into the base: every character on it gets the changes, except where its own
    layer says otherwise. **Drop** empties the layer, back to the base. Both ask once.
  - Loading another profile starts an empty layer on it; the layer on the old one is kept for when you come back.
- **Turning the checkbox on:** what's on now stays, as the loaded profile with an empty layer. **Off:** what's on now, layer
  included, stays on. If the layer isn't empty Wisp asks first, since it becomes part of the profile. Other characters'
  layers are kept, in case it's turned on again. (0.28.0: that goes for the character it's turned on again on, too.)
- 0.28.0 renamed the controls: the checkbox is **Pathing per character**, Copy is **New profile**, Add to the profile and Drop are
  **Add to** and **Back to** with the profile's name.
- **Pack items on Leave alone:** Wisp never touches Pathing, so profiles are greyed out and the tooltip says why.

## What is kept where

| Data | Kept by | Why |
|---|---|---|
| Tracked list | character | The point of the feature. |
| Points/paths choice of each route | character | Belongs to the tracked route. |
| Routes switched on by hand | character | Same. |
| Pathing's category choices | profile, plus the character's layer | The point of the feature. |
| What Hide all / Hide story items turned off | the same place as the hide itself | Restore must not turn on another character's or profile's markers. |
| Progress, hand ticks, picked-up pins | shared | Achievements are account-wide. |
| "Not interested" and "Not today" | shared | They're about an achievement, not a character. |
| Settings, window places | shared | One setup per player. |

Character names are unique in GW2, so characters on a second account get their own list as well. Hand ticks would still
be shared between two accounts; that's an existing gap and goes to the backlog.

## Approaches considered

1. **Named Pathing profiles in Wisp, with a layer per character (the operator's idea, 2026-12-24).** Characters share a base
   and keep only their differences, so a change to the base reaches all of them. Uses the category read and write that
   Hide and Restore already have, and one owner for every change to Pathing.
2. **A full copy of Pathing's choices per character.** Simpler inside, but characters that should match drift apart, and a
   change for everyone has to be made on each.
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

1. Read every category's own state; one Wisp turned on counts as off. Layer = what differs from the profile. Write
   it to the character's layer, or with the checkbox off write the state to the profile. **If the file can't be written,
   stop: nothing in Pathing is changed.**
2. Record the new profile as live and "being applied", and put its Restore memory in place.
3. Work out the new state, the new profile with the new layer over it, forget what Wisp had turned on, and change only the
   categories that differ from what's on, parents first. A route that's still shown isn't turned off for it (0.24.0). Until it's done Wisp turns no route on; one tracked or shown
   meanwhile waits.
4. Turn Wisp's routes back on for the list that's now current.

Pathing itself saves the choices that are on, so nothing needs saving as you play: files are written on a switch, Copy, Add
to the profile or Drop.

If a character change swaps both, the list goes first, so the profile pass ends with the new character's routes.

The log has timings for a pass of 33,000 categories, about the worst case: 175 to 277 ms, spread over 17 frames.

### Cases that need care

- **Untracking forgets a route's points/paths choice** (`RoutePartsService`), so a switch can't be a run of untracks and
  tracks. The tracker gets a `Replace` for the whole list, and the choices are saved before it and loaded after.
- **Closing on one character and starting on another.** Wisp records whose state is live, one character for the list and
  one profile for Pathing. On start, what's on is still the old one's, so it's a normal switch. Routes left from the last
  session are settled first (`SettleLastSession`).
- **A crash or exit halfway.** "Being applied" is cleared 10 seconds after the pass, when Pathing and Wisp have had time to
  save (every 5 seconds). If it's still there on the next start, Wisp applies that profile again and doesn't save the
  half-changed state over any other. A change made in Pathing in those 10 seconds is lost if Blish closes in them too.
- **Pathing loads packs during the pass.** It rereads its choices from disk then, so the pass is done again after it.
- **Leave alone, and another character.** Wisp doesn't switch then. What's changed in Pathing meanwhile counts for the
  character whose layer was on. A switch that was cut off isn't finished on Leave alone either: what's on then stays,
  and counts as the new profile's.
- **Switching again during a switch.** The running pass finishes, then the latest name is applied. Names in between are skipped.
- **Hide, Restore and switch at once.** They share the hide service's one-at-a-time rule, so a switch waits.
- **A layer entry that matches the base** (after the base changed) is dropped the next time the layer is saved.
- **Packs not loaded.** Their categories stay in the profile's file and are applied when the pack is loaded at a switch.
  A category the profile doesn't know (a new pack) is left as
  it is and added to the profile, not to the layer.
- **Renamed character.** Reads as a new one and starts with an empty list. The old name's data stays. The same goes for a deleted
  character whose name is used again: it gets the old list and profile. Rare enough to leave.

## Storage

- `persistanceStorage.json` gets `Characters` (name to list, choices, hand-shown routes) and the live character.
  `TrackedAchievements` and the rest stay as the **current** character's, so an older Wisp and the outside-edit merge
  still work. A save by an older Wisp drops the other characters' lists, though: it doesn't know the field. Missing fields read as "off", so no migration.
- `TurnedOffOn` (0.28.0) is the character Target List per character was turned off on.
- `HandShown` says which routes are shown by hand. The records of what Wisp turned on lag behind it while Pathing is away or
  loading, so a close at that moment neither loses a route nor moves it to another character.
- `wisp/profiles/index.json` has the profiles' names, which one is live, the live character, each character's last profile,
  the one for new characters and "being applied". Its own file, so it's written at the switch itself, and an older Wisp doesn't
  drop it.
- `wisp/profiles/` gets one compressed file per Pathing profile and a small one per character's layer on it, each with what
  Restore remembers. A full copy is 2.3 MB as text and 176 KB
  compressed, and these folders are often synced. Written to a temp file and moved into place, like the hide snapshot. The
  file name is an id, so any name works and a rename moves nothing.
- Nothing is written there until a second profile is made, the first is renamed, or the checkbox is turned on.
- An unreadable file is moved aside, never overwritten. That profile then takes what's on now, and says so. A lost
  `index.json` is put together again from the other files, with what's on now as a profile of its own. A file that's only
  locked decides nothing: the switch is tried again later.

## Delivery

Two builds, so a problem in one is easy to place:

1. **0.21.0:** Tracked list per character, Untrack all.
2. **0.22.0:** Pathing profiles and the layer per character.

**Tests:** each case above, with fakes for Pathing and the clock: lists and profiles alone and together, a failed write, a crash
at each step, copy, rename and delete, a new character with and without a picked profile, two characters on one profile with different layers, Add to the profile and Drop, a fast double switch, a start on another character, shared categories between two characters' routes.
**In game:** two characters with different lists and profiles; one profile with Hide all on; close on one, start on the other; Restore on each.

## Not in this

Profiles for the Target List, sharing profiles between players, per-character settings, separate hand ticks per account.
