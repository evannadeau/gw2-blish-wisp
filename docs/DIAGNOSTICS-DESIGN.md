# Diagnostics file (0.29.0)

One button that saves one text file for a bug report. Decided by the operator for 1.0.0 (`docs/ROADMAP.md`): the log, settings, versions
and which features are on; the player can look at it first; nothing is sent; names of characters are replaced.

**Save diagnostics file** is the last row of the Settings tab's General page. The file goes in `wisp/diagnostics` as
`wisp-diagnostics-<date>-<time>.txt`, plain text so Notepad shows all of it, and Explorer opens with it selected. The newest five are
kept. The button is off while it works, and the line under it says how it went.

## What's in the file

1. Two lines for the player: what it is, and to look through it before sharing. If a file with character names couldn't be read, a
   line says so.
2. Versions of Wisp, Blish, Windows and .NET; screen and interface size.
3. Pathing, BhudLens and NexusShim: installed, on, version.
4. Whether an API key reached Wisp, and which of the permissions Wisp asks for it has.
5. The settings that differ from the default, then all of them, hidden ones too.
6. Counts: tracked, for all characters, characters, Pathing profiles, marker packs.
7. Wisp's data files: name, size and age, newest 60. Not what's in them.
8. The log of this session, then of the one before: every line of Wisp's, and every warning and error of Blish and the other modules.

At most 200,000 characters of this session and 60,000 of the one before, newest kept; 40 lines or 4,000 characters of one entry. The file
says where something was cut.

## What's replaced

| What | With |
|---|---|
| Character names Wisp knows | `Character 1`, `Character 2`, ... the one being played first |
| Account names, with or without the four digits | `(account)` |
| Home folders, anyone's (a stack trace has the one a module was built in) | `(home folder)` |
| The company or school in a `OneDrive - ...` folder | nothing, `OneDrive` stays |
| The Windows user name and the computer's name elsewhere | `(Windows user)`, `(computer)` |
| API keys, tokens, ids in that style, 32 or more letters and digits in a row | `(key)` |
| E-mail addresses | `(email)` |
| An unknown name in a `/characters/` address of the game's API | `(character)` |

- **Where the names come from:** the character being played, Wisp's saved data, and the lines in both sessions' logs that are known to
  have them (Blish's "Associated API key ... with characters" and three like it, Wisp's "character changed" and "pruned"). They are all
  collected before anything is replaced, so a character first seen at the end of the log is replaced at the start of it too.
- **How:** whole words, upper or lower case, with or without accents, with spaces as they are in a URL or a file name. "Ash" doesn't
  touch "ashes". A name that is an ordinary word is replaced wherever that word stands on its own; a line that reads oddly is better than
  one that gives a name away.
- **Paths and names are found in every form they're written in:** with either slash, on a network drive, under `/mnt/c`, in a URL and in JSON.
  When nothing says where a name with spaces ends, a word too many goes rather than one too few.
- The text is gone through once, so a replacement is never replaced again. It happens before anything is shortened, so half a name can't
  stay behind.

## What's left out, and why

- **The text of other modules' warnings and errors.** A chat, squad or guild module can have anyone's name in there, and Wisp can't
  tell. The time, the module's part of the code, the kind of error and the stack trace stay, which is enough to see that something
  else broke and where. Blish, Pathing, BhudLens and NexusShim keep their text (told apart by whether the logger is a type in their
  assembly).
- **The text of a Blish, Pathing, BhudLens or NexusShim line that seems to be about someone:** it says character, player, guild, friend,
  squad, whisper or user name, or has an account Wisp doesn't know. Lines whose names are in a known place are kept, with the names replaced.
- **A last line that is still being written.** It could end in half a name.
- **Blish's and other modules' ordinary lines.** Mostly noise, and the line with the account and all its characters is one of them.
- **The key and the token**, the names of Pathing profiles, and what's in the data files.

What can still get through: a name Wisp has never seen, in Wisp's own lines or in a Blish line without one of those words. That's why the
file asks the player to look first.

## How it's built

- `DiagnosticsRedactor`, `DiagnosticsLog`, `DiagnosticsText` and `DiagnosticsFiles` have no Blish in them and are tested.
  `DiagnosticsService` reads what's in memory on the main thread and does everything with files on a pool thread. `DiagnosticsRow` is the
  button; the state is in the service, since a resize builds the row again.
- The log is opened so that Blish can go on writing, and move or delete it. Blish starts a file per run (`blishhud.<date>-<time>.log`)
  and moves one aside at 1 MB. This session's is the first one from when Blish's process started: a second Blish that finds the first
  one running leaves a newer file.
- Every repeat in the patterns has a limit, so a very long text without a space doesn't hold it up.
- The file is written under another name and then renamed, so a full disk leaves no half file. Only files with exactly the name Wisp gives
  them are deleted; a copy the player renamed stays.
- Blish doesn't keep a setting's default. `Module.DefineSettings` runs once over an empty collection first, and that one is compared with.
