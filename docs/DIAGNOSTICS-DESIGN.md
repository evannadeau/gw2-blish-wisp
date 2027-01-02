# Problem reports and the diagnostics file (0.30.0)

A form on the Settings tab, under **Support**, that sends a problem report with everything needed to look into it. The file it sends is from 0.29.0, when a
button on the Settings tab only saved it; the operator decided on 2026-12-31 that the form replaces that button. In 0.30.0 and 0.30.1 it was on a tab of its own.

```
REPORT A PROBLEM
What happened?             [                ]
What were you doing?       [                ]
How can I reach you?       [ optional       ]
Sent with your report: Wisp's log, settings and versions.
No character or account names are sent.
[Submit report]
Sent. Your report number is 123.
```

- **Submit report** saves the diagnostics file with the answers in it, then sends the same text. There's no step to look through it first,
  and no folder opens. Nothing is sent without the click.
- The file goes in `wisp/diagnostics` as `wisp-diagnostics-<date>-<time>.txt`, plain text so Notepad shows all of it. The newest five are
  kept. It has nothing the server doesn't get, and the other way round.
- The button is off until "What happened?" has text, and while a report is being sent. The boxes are off then too.
- **When it can't be sent** the file stays, the form keeps its text, and a sentence says why and that they can try again. If the file can't
  be saved, nothing is sent.
- Once it's sent, the form is empty and the report number shows.
- What's written stays when the window closes or another page or tab opens, until Blish closes or Wisp is turned off. A report on its way is
  given up then.
- The usage stats are above the form since 0.31.0 (`docs/USAGE-STATS.md`). Their ID is never in a report, the file or the log.

## What's sent

`POST https://wisp.evannadeau.ca/v1/diagnostics` (`SupportSender.Address`), as JSON:

`{"format":1,"wisp":"0.30.0","what":"...","doing":"...","contact":"...","file":"<the whole diagnostics file>"}`

| Limit | |
|---|---|
| What happened, what were you doing | 2,000 characters each; the second may be empty |
| How can I reach you | 100 characters, may be empty |
| The whole request | 300 KB (307,200 bytes) of finished JSON, where a line break, a quote or a backslash takes two bytes |

Over 300 KB the oldest log entries go, first those of the session before, and the file says how many.

| Answer | What the player reads |
|---|---|
| 200 with `{"number":123}` | the report number |
| 400 or 415 | the server didn't accept it; change the text |
| 413 | it's too large; shorten the text |
| 429 with `{"error":"dailyLimit"}` | too many reports today; try again after 00:00 UTC |
| any other 429 (a burst, stopped before the server) | the server is busy; try again in a minute |
| 410 | this version can't send reports any more; update Wisp. The button stays off until Blish starts again |
| 503 and the other 5xx | the server can't take reports right now; try again later |
| nothing in 60 seconds, or no connection | that, and that they can try again |
| anything else | Wisp didn't understand the answer; try again |

The answer isn't trusted: at most 1,024 bytes are read, only a whole number over 0 counts, no other text of it is ever shown, and
redirects aren't followed. Trying again after a 503 or no answer can file a report twice, which does no harm.

## What's in the file

1. Two lines on what it is. If one of Wisp's files with character names is damaged or in use, a line says so.
2. The player's answers, set in from the edge so they can't look like a heading of the file.
3. Versions of Wisp, Blish, Windows and .NET; screen and interface size.
4. Pathing, BhudLens and NexusShim: installed, on, version.
5. Whether an API key reached Wisp, and which of the permissions Wisp asks for it has. Since 1.0.1 also which expansions the game's API
   lists for the account (it leaves out Visions of Eternity for everybody); before, that was only in the log.
6. The settings that differ from the default, then all of them, hidden ones too.
7. Counts: tracked, for all characters, characters, Pathing profiles, marker packs.
8. Wisp's data files: name, size and age, newest 60. Not what's in them.
9. The log of this session, then of the one before: every line of Wisp's, and every warning and error of Blish and the other modules.

At most 200,000 characters of this session and 60,000 of the one before, newest kept; 40 lines or 4,000 characters of one entry. The file
says where something was cut.

## What's replaced

| What | With |
|---|---|
| Character names Wisp knows | `Character 1`, `Character 2`, ... the one being played first |
| Account names, with or without the four digits | `(account)` |
| Home folders, anyone's (a stack trace has the one a module was built in), also on a network | `(home folder)` |
| The name or address of a computer in a network path | `(computer)` |
| The company or school in a `OneDrive - ...` folder, right after a slash | nothing, `OneDrive` stays |
| The Windows user name and the computer's name elsewhere | `(Windows user)`, `(computer)` |
| API keys, tokens, ids in that style, 32 or more letters and digits in a row | `(key)` |
| E-mail addresses | `(email)` |
| An unknown name in a `/characters/` address of the game's API | `(character)` |

- **What the player wrote** gets the same, except "How can I reach you?": that's given on purpose. It isn't logged either.
- **Where the names come from:** the character being played, the account's characters and name from the game's API, Wisp's saved data (a
  damaged file still gives the names left in it), and the lines in both sessions' logs that are known to
  have them (Blish's "Associated API key ... with characters" and three like it, Wisp's "character changed" and "pruned"). They are all
  collected before anything is replaced, so a character first seen at the end of the log is replaced at the start of it too.
- **How:** whole words, upper or lower case, with or without accents, with spaces as they are in a URL or a file name, or without them, or with one dot, comma or slash
  instead ("Zara.Moonfall"; not "Zara. Moonfall", which can be the end of a sentence). A dash can have spaces around it, so with a
  Dark Night "it was dark - night fell" loses three words. "Ash" doesn't
  touch "ashes". A name that is an ordinary word is replaced wherever that word stands on its own; a line that reads oddly is better than
  one that gives a name away.
- **Paths and names are found in every form they're written in:** with either slash, on a network drive, under `/mnt/c`, in a URL and in JSON.
  When nothing says where a name with spaces ends, a word too many goes rather than one too few. That can cost a line a few harmless
  words after a path.
- **Names that overlap** are both replaced: with a Mara Zara and a Zara Moonfall, "Mara Zara Moonfall" is both.
- **Names written together without a space** are replaced only if they have two words or more, and only where a capital comes after a small
  letter: "Mara ZaraZara Moonfall".
- **A name is never cut at a length.** What's left of it would stay in the file. A box of the form can stop in the middle of one, so when an
  answer is as long as the box takes, its last 100 characters go, back to a space, or 300 in a long word without one. That happens after the
  names in it are replaced. If nothing is left (it was one long token), the answer is "(left out)".
- **If replacing goes wrong**, nothing is saved or sent, and the player reads that Wisp couldn't put the report together (`ReportSteps`).
- The text is gone through once, so a replacement is never replaced again. It happens before anything is shortened, so half a name can't
  stay behind.

## What's left out, and why

- **The text of other modules' warnings and errors.** A chat, squad or guild module can have anyone's name in there, and Wisp can't
  tell. The time, the module's part of the code, the kind of error and the stack trace stay, which is enough to see that something
  else broke and where. Blish, Pathing, BhudLens and NexusShim keep their text (told apart by whether the logger is a type in their
  assembly).
- **The text of a Blish, Pathing, BhudLens or NexusShim line that seems to be about someone:** it says character, player, guild, friend,
  squad, whisper or user name, or has an account Wisp doesn't know. Lines whose names are in a known place are kept, with the names replaced.
- **What the player copied, pasted or sent in the game's chat.** Blish logs the text when that fails.
- **A last line that is still being written.** It could end in half a name.
- **Blish's and other modules' ordinary lines.** Mostly noise, and the line with the account and all its characters is one of them.
- **The key and the token**, the names of Pathing profiles, and what's in the data files.

What can still get through: someone else's name that Wisp has never seen, in what the player wrote, in the name of a marker pack or a file,
or in a Blish line without one of those words. So can part of the player's own, such as only the first word of a character's name, and an account name typed without its digits when
neither the game's API nor the logs of the last two sessions gave it (no API key in Blish). Also:

- A name of one word, written together with another word or name without a space ("ZaraMoonfall" for a Zara and a Moonfall), and a longer one
  written like that without the capital, or with letters after it ("Zara Moonfalls").
- A name with something else between its words ("Zara: Moonfall", "Zara, Moonfall"), or with an accent it doesn't have.
- The company or school in "OneDrive - ..." without a slash before it. In quotes it can be a sentence. Of a name with more than seven
  words, or without capitals and without a slash after it, part can stay. The other way round, up to seven words before a next slash go.

## How it's built

- `DiagnosticsRedactor`, `DiagnosticsLog`, `DiagnosticsText`, `DiagnosticsFiles`, `SupportPackage` (the limits and the request),
  `SupportSender` (on `WispServer`, which the usage stats use too), `SupportForm` (the state of the form) and `SupportText` (the words) have no Blish in them and are tested.
  `DiagnosticsService` reads what's in memory on the main thread and does everything with files and the network on a pool thread.
- `SupportForm` lives as long as the module, so a report goes on when the window closes. `ReportForm` is the controls; it reads the form
  each frame, and nothing calls into controls from another thread. `Module.Unload` stops a report that's on its way.
- `SettingEntriesView` disposes `ReportForm` when another page or tab opens, since Blish only takes it off the page. A resize changes
  its width and doesn't rebuild it, so the box being typed in stays the same.
- `WrappingTextBox` is there because Blish's box of several lines doesn't wrap (1.0.0 to 1.3).
- The log is opened so that Blish can go on writing, and move or delete it. Blish starts a file per run (`blishhud.<date>-<time>.log`)
  and moves one aside at 1 MB. This session's is the first one from when Blish's process started: a second Blish that finds the first
  one running leaves a newer file.
- Every repeat in the patterns has a limit, so a very long text without a space doesn't hold it up.
- The file is written under another name and then renamed, so a full disk leaves no half file. Only files with exactly the name Wisp gives
  them are deleted; a copy the player renamed stays.
- Blish doesn't keep a setting's default. `Module.DefineSettings` runs once over an empty collection first, and that one is compared with.
