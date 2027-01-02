# The Profiles page, reworked: design

Status: approved by the operator for a first run on 2026-12-29, to be evaluated in game. Built as 0.24.0. Covers the Target List half of the page. The Pathing half
is 0.28.0 and has its own section at the end. Builds on `PER-CHARACTER-DESIGN.md`, and replaces what that says about a character Wisp
hasn't seen yet and about the page's order.

## Why

The operator tested 0.22.0 and found the page doesn't flow (2026-12-29). A first visit should show the two choices and the
three buttons, nothing else. The rest should appear when it's of use.

Per-character lists were also hard to see and to fill: nothing showed what another character tracks, or let you take it over.

**This has failed if** anyone loses a tracked list, or if turning the feature on takes more than one answer.

## What the player sees

First visit, everything off:

```
[ ] Target List per character
[ ] Each character keeps its own changes on top
[Hide all] [Hide story items] [Restore]
```

Turned on:

```
[x] Target List per character
    You track 12: [Keep on Aria] [For all characters]
    All characters   3  [View]
    Aria (you)       9  [View]
    Bram             4  [View] [Copy to Aria]
    [Untrack all]
[ ] Each character keeps its own changes on top
[Hide all] [Hide story items] [Restore]
```

Agreed with the operator, 2026-12-29:

- The two checkboxes come first, then **Hide all**, **Hide story items**, **Restore**, in that order.
- **All characters** is a list that's always shown along with the list of the character you're on. It's for account-wide things
  any character can work on, such as Dive Master, jumping puzzles and weeklies.
- Turning the feature on asks once what to do with what's tracked: keep it on this character, or put it in All characters.
- Right-click a tracked item: **Track for all characters**, or back to only this one.
- A character Wisp hasn't seen yet starts with an empty list of its own.
- In the Target List, All characters is its own section at the bottom. A click on its heading folds it, and it stays as you
  left it. Folded, it's one line: `All characters  3  (1 on this map)`, after an arrow.
- Folding only hides the rows. The wisp, the arrow and the closest-item heading still lead to a folded item when it's the
  nearest on the map, and its markers stay on.
- The page lists the characters with how many items they track. **View** shows them, **Copy** adds them to the current
  character and overwrites nothing.

## Calls made here, in the version the operator approved

- **No answer to the question** means "keep on this character", which is what's true until a button is pressed. The line goes
  away on an answer or a character switch. It isn't shown when nothing is tracked.
- **An achievement is in one place:** in All characters or on a character. Tracking for all takes it off this character; other
  characters that had it keep it, and it shows once. Copy skips what's already in either list, and what's finished.
- **Tracking from a card** adds to the character you're on, as now (0.25.0 adds an icon for All characters, below). Untracking takes it off whichever list it's in; for All
  characters that's everyone's, and the menu says so.
- **Untrack when completed and things that reset.** That setting is on by default, so a weekly in All characters would be gone
  after the first time. An achievement the game's API marks as daily or weekly stays in All characters when it's done.
- **Untrack all** empties the current character's list only. Each row in **View** has its own untrack or copy button.
- **Copy** tracks the items as if you'd clicked them: routes follow the settings, and the other character's points and paths
  choices aren't copied.
- **Turning the feature off** works as before: what's shown now becomes the one list. Which items were for all is remembered.
  Since 0.30.1 a line under the box says "All your characters now share this list. Their own lists are saved, and come back if you tick this
  again.", only while a character other than the one it was turned off on has a saved list with something in it (`OthersComeBack`).
- Only characters played with the feature on are listed. Copy to every character is left out; All characters does that job.
- The Pathing profile controls stay below the three buttons, unchanged, until their own rework.

- **No option to leave All characters out of the guiding.** The operator offered one. Guiding is the reason to have the list,
  so it's left out until someone misses it.
- **The section** shows only with the feature on and something in it.

## The limit of 15

It came with the original Achievement Tracker, warning included, and nobody measured it for Wisp. The operator chose to measure
and then drop it if it holds up (2026-12-29). The cost that matters is the rows: each is worked out again up to 4 times a
second while you move, and that only runs in the game. So the test build logs how long a refresh takes and for how many items,
and the operator tries 15, 50 and 100 with the limit turned off in the settings.

Measured in 0.24.0 on the operator's PC: 1.8 ms on average for 15 items, 5 ms for 50, and 19.7 ms for 100 with 51 of them
folded, which is more than a frame at 60 FPS. 0.25.0 made the refresh lighter (most of it went to items with nothing on the
current map) and dropped the limit: the setting, its warning, and the checks in Copy and the switch. The log line stays until
0.25.0 has been measured in game too.

## How tall the Target List gets (0.25.0)

Fitting the window to its content stops being nice with a lot of items: today it grows to 85% of the screen. The operator
picked this on 2026-12-29, over 15 rows fixed for everyone and over a "Maximum rows" setting:

- In **Fit to content** the window still shrinks and grows with the list, up to 15 rows. After that it scrolls.
- Dragging the bottom corner, which did nothing in this mode before, sets the player's own maximum. It's remembered.
- Folding All characters still makes the window shorter.

Calls made here, not yet seen by the operator:

- The maximum is kept as a number of rows, so it still fits after a change of text size. The 85% of the screen stays as the
  outer cap.
- Dragging taller than the list needs sets the maximum, and the window goes back to fitting when the mouse is let go.
- A double-click on the resize corner puts the maximum back to 15. The width stays (operator, 2026-12-30; Blish's own reset made it
  913 px).
- **Fixed** height works as before and keeps its own saved height.
- A drag of less than half a row sets nothing, so changing the width doesn't set a maximum by accident. The All characters
  heading comes on top of the rows, and the least is three rows.

Also in 0.25.0: Wisp's own **Hide the Wisp window in cutscenes** went. The operator found that Blish's own option covers it.

## Tracking for all characters from a card (0.25.0)

Approved by the operator on 2026-12-29. Until now it took tracking the item first and then its menu in the Target List.

- With Target List per character on, a card has two icons: the eye (tracked on this character) and two overlapping eyes (in All
  characters). At most one is lit. Clicking the unlit one tracks the item there, or moves it there. Clicking the lit one untracks
  it; for All characters that's off every character, and the tooltip says so.
- With the setting off there's one eye, as before. The second one comes and goes when the setting changes.
- Story rows and the Inspector's child list keep their one eye. A right-click there offers **Track for all characters** and
  **Track only on this character**, whichever apply.
- Clicking the rest of a card does what it did: it tracks on this character, or untracks from wherever the item is.
- The decisions are `CharacterSwitchService.Where`, `ClickEye` and `Track`, with tests; the controls only draw.

## Approaches

1. **The shown list stays one list, and Wisp remembers which items are for all (picked by wiz).** The tracker, routes, guide and
   windows keep working on one list and don't change. Only `CharacterSwitchService` knows the difference: it leaves the "for
   all" items out when it saves a character's list, and adds them when it puts one in.
2. **Two trackers, one per list.** Cleaner to describe, but everything that reads the tracked list has to join them.
3. **Copy each shared item to every character.** No new data, but the copies drift apart, and a new character has none.

## How it's stored

- `Storage` gets `ForAll`: the achievement ids in All characters. Their points and paths choices and hand-shown routes stay in
  the live fields and aren't saved per character.
- `TrackedAchievements` stays what's shown now, both lists together, so an older Wisp and the outside-edit merge still work.
- Whether the section is folded is a window setting, the same for every character.
- The closest-item heading takes its answer from the rows today, so it has to work for folded items without one.
- Files from 0.21.0 to 0.23.0 load as they are, with `ForAll` empty. Those were test builds, so no player has lists that relied
  on starting with a copy.

## Tests

- A switch keeps the "for all" items, their choices and their routes in place, with none turned off and on again.
- A new character gets only the "for all" items. An item in both lists shows once, and leaving "for all" doesn't lose it on a
  character that had its own.
- Copy: adds only, skips duplicates and finished ones.
- A weekly stays after it's done; a normal achievement goes.
- Folded: the guide and the heading still pick a folded item when it's the nearest; the count on this map is right.
- Off and on again; a save and load in the middle; a file from 0.23.0.
- In game: first visit, both answers, View and Copy between two characters, a restart on the other character.

## Not in this

Copy to all or to another character, Wizard's Vault (its objectives aren't achievements), removing a deleted character's row,
and the Pathing half (0.28.0, below).

## Build order

One PR, 0.24.0, a commit per step, each with its tests first:

1. **Data.** `ForAll` in `Storage` and `CharacterSwitchService`: save, load, switch, off and on, an outside edit of the file. New
   characters start with only the "for all" items. Moving an item between the two lists, and the question's two answers.
2. **Completion.** Dailies and weeklies in All characters aren't untracked when done.
3. **The page.** Checkboxes, the question, the rows with View and Copy, Untrack all, the three buttons in their new order. The
   decisions (which rows, counts, what Copy takes) in a Blish-free class with tests; the controls only draw.
4. **The Target List.** The folding section, its count on this map, the menu items, and guiding for folded items.
5. **The timer.** At Info level, at most once a minute while the Target List is open: how many items, and the average and
   longest refresh in milliseconds. It goes, or drops to Debug, once the limit is decided.
6. **The note after an update.** Nobody outside the test has had 0.21.0 to 0.23.0, so the 0.22.0 note is replaced by one for
   0.24.0 that covers the page as it is now. Coming from 0.20.2 must show it.

**Upgrade path to prove:** a `persistanceStorage.json` written by 0.20.2 loads with nothing lost and nothing turned on.

# The Pathing half (0.28.0)

Status: the four choices below are the operator's (2026-12-30). Not run in game yet.

## Why

The logic of 0.22.0 stays. The page was crowded on a first visit, its checkbox didn't mention Pathing, and Copy and Drop meant something
else than in the Target List half. It didn't show who shares the profile you're about to change.

## What the player sees

First visit:

```
[ ] Target List per character
[ ] Pathing per character
[Hide all] [Hide story items] [Restore]
[New profile]
```

In use, with two profiles:

```
[x] Target List per character
    (as above)
[x] Pathing per character
    Ann (you)    Main, 12 changes  [Add to Main] [Back to Main]
    Bo           Story run
    New characters start with [The loaded one v]
[Hide all] [Hide story items] [Restore]
Pathing profile [Main v]
[New profile] [Rename] [Delete]
(one line, when there's something to say)
```

Chosen by the operator:

- **New profile** shows from the first visit on, or nobody would find that there are profiles.
- The checkbox is called **Pathing per character**, like the first one.
- **Off on one character and on again on another:** that one gets its own things back, on top of what's there.
- The rows of other characters have the name and the profile. A count would take reading a file for each.

How it works:

- The character rows show with the checkbox on. The dropdown, Rename and Delete show with two or more profiles, also with the checkbox
  off. **New characters start with** needs both.
- **New profile** is what Copy was, and then opens the box for the name. Cancel keeps "Main copy".
- **Add to Main** and **Back to Main** ask "Sure?" and are grey without changes.
- Turning it on asks nothing. Turning it off with changes asks `Your 12 changes become part of Main, for everyone:` with **Turn off**
  and **Keep it on**. The question stays until it's answered, the character or the profile changes, or the page closes. No answer means
  it stays on.
- On Leave alone Wisp doesn't switch, so "(you)" can be another character than the one whose changes are on. The count then isn't shown.
- Without Pathing, while it loads, and on Leave alone everything is grey, with the reason in the one line at the bottom.
- Long names are trimmed, with the whole name in the tooltip. `PathingProfilePage.Columns` fits a row in the smallest window
  (`PathingProfilePageTests.ARowFitsAtEveryWindowWidth`).

## Turning a box off and on again

Ann and Bo each have their own things. The box is turned off while playing Ann. What's on then is everyone's. Bo's stays in the file.
For Pathing, Ann's changes become part of the profile, which is what the question says.

Tests are in `AllCharactersTests` (Target List) and `PathingProfileServiceTests` (Pathing).

| Case | Target List | Pathing |
|---|---|---|
| Off on Ann, on again on Bo | What's tracked now, plus Bo's own list. A points/paths choice made since wins. Ann goes back to the list she had. `OffOnOneAndOnAgainOnAnother_ItsListIsAdded` | The loaded profile stays, with Bo's changes on it back on top. Ann has the profile, which has hers. `OffOnOneAndOnAgainOnAnother_ItsChangesComeBack` |
| Off on Ann, on again on Ann | What's tracked now is Ann's list. `OffAndOnAgainOnTheSameOne_WhatsTrackedNowIsItsList` | What's on now stays, without changes of her own. `OffAndOnAgainOnTheSameOne_WhatsOnNowStays` |
| Something untracked, or turned back, meanwhile | On again on Ann it stays gone (same test). On again on Bo, what Bo had on his own list comes back: only Ann's copy was untracked. `UntrackedWhileOff_ACharacterThatHadItToo_StillHasIt` | The same: it stays as it is for Ann, and Bo has his own changes. `OffAndOnAgainOnTheSameOne_WhatsOnNowStays` |
| A restart in between | The same; the tests above run with and without one | The same; the tests above run with and without one |
| The field is missing (a file from before 0.28.0) | The lists are added together on either character, so something untracked meanwhile can come back, and nothing is lost. `OffAndOnAgainOnTheSameOne_WithAnOlderFileTheListsAreAdded` | Needs no field: Ann's changes aren't in a file of their own any more |
| On again on a character Wisp hasn't seen | It takes what's there. `OnAgainOnACharacterWispHasntSeen_ItTakesWhatsThere` | The same |
| On again at character select | The character played next is the one it's turned on on. `OnAgainAtCharacterSelect_WaitsForTheCharacter` | The same, and what's changed before that is its own too. `OnAgainAtCharacterSelect_WhatChangedSinceStaysToo` |
| Another profile loaded meanwhile | - | The changes the character has on that profile come back, Ann's too. `OffAndOnAgainWithAnotherProfileLoaded_TheChangesOnThatOneComeBack` |
| Bo has a Hide of his own, and something else is hidden while it's off | - | Restore on Bo brings both back: on again on Bo, at character select, after a restart, or on Ann and then to Bo. `HiddenWhileOff_RestoreBringsItBackToo`, and `HiddenWhileOffOnAnotherProfile_RestoreBringsItBackToo` with another profile loaded |
| Bo used Restore for himself, and something is hidden while it's off | - | Restore brings that back too. `HiddenWhileOff_AfterARestoreOfHisOwn_RestoreBringsItBack` |
| Bo turned something off himself, and it's hidden for everyone while it's off | - | Restore leaves it off for him, but only until his changes are saved again. After a switch away and back, Restore turns it on: a known gap, see below. `HiddenWhileOff_RestoreLeavesWhatHeTurnedOffHimself`, `KnownGap_AfterASecondSave_RestoreTurnsOnWhatHeTurnedOffHimself` |
| Blish stops halfway | The setting and the list are in two files; either can be the older one. `ACrashBetweenTheTwoFilesLosesNothing` | Finished at the next start. `OnAgain_CutOffHalfway_IsFinishedAtTheNextStart`, `Off_StoppedHalfway_IsStillOn` |
| The character changes during it | The list switches in one go, so it can't | The first is finished, then the switch follows. `OnAgain_TheCharacterChangesDuringIt` |
| A file is locked | - | It's tried again; nothing is taken for empty. `OnAgain_ChangesThatCantBeReadNow_ArentLost` |

**Stored:** `persistanceStorage.json` gets `TurnedOffOn`, the character Target List per character was turned off on. It's null while
it's on. An older Wisp ignores it, and its next save drops it, which is the missing-field case. The profile files don't change.

## What Restore goes by

A character's own record goes on top of the profile's, also on an ordinary switch (`PathingChoices.HiddenOf`). Before 0.28.0 it
replaced it, so what was hidden in the profile since stayed off and Restore didn't know it. What the character has a choice of its own
about isn't added.

**Known gap:** that last rule holds only until the character's changes are saved again. A save keeps only what differs from the
profile. Something the character turned off itself, and that a Hide turned off in the profile since, no longer differs, so its own choice
isn't in the file any more. After a switch away and back, Restore turns it on. The other way round, something could stay off that
Restore can't bring back, which is worse. Closing the gap needs a change to the profile files.
`KnownGap_AfterASecondSave_RestoreTurnsOnWhatHeTurnedOffHimself` shows it.

A category from a new pack can be hidden before a profile has seen it. The Hide belongs to the character or profile it was made on, so
in the others the category is on. `ANewCategoryHiddenOnOneCharacter_IsOnlyHiddenThere`, `ANewCategoryHiddenOnOneProfile_IsOnInTheOther`,
`HiddenJustBeforeARestart_NothingStaysOffForGood`.

## A hand-shown route left on

A swap of profiles keeps a route that's still shown on, and files it under the tracked routes until it's done. A character change in that
moment forgot the hand-shown route without turning it off. `HuntService.ReplaceReveals` now turns it off, as `Hide` does.
`AHandShownRouteGoesOffWhenTheCharacterChangesDuringTheSwap`.
