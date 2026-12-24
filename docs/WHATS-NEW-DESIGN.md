# What's new note (0.23.0)

Approved by the operator on 2026-12-24.

## Why

An update needs nothing from the player: saved data loads as it is and new options start off. But nothing tells them a new option
exists, or that a button moved.

## What it does

- After an update that has a note, the Wisp window shows it above the tab: up to three lines, a button to the Settings page it's
  about, and **Got it**. Either one puts it away for good.
- Not a pop-up, because that would land in the middle of play. Release notes alone (the third option) miss most players.
- A player who skips versions gets everything since the last note they put away, newest lines first.
- A new install gets none. A small fix has no note.

## How

- `WhatsNew.Notes` holds the notes, each with the version it came in. Add one only when the player has to know about something to
  find or use it. The file doesn't have to change for other releases.
- `NotesSeen` in `persistanceStorage.json` is the newest one dismissed. It's missing in files from before 0.23.0, which shows them
  all; no file at all is a new install.
- `WhatsNewView` puts the note above the tab's own view. Without a note the window doesn't use it.
