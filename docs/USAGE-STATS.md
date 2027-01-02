# Usage stats (0.31.0, longer list in 1.1.0)

Wisp can send me which features you use and how much you finish. It's off until you say yes, and it helps me see which parts of Wisp are
worth working on.

## In short

- **Off by default.** Wisp asks the first time you open its window. Until you click **Share usage stats**, nothing is counted, saved
  or sent, and there's no ID. If you close the window without an answer, it asks again next time.
- **Asked again when the list grows.** 1.1.0 sends more than 1.0.1 did, so a yes from before doesn't cover it. Wisp asks again, and until you
  say yes it counts and sends nothing. If you said no, it doesn't ask again.
- **What goes out:** one small report per hour you play. It has counts, minutes, yes or no answers, and the names of Wisp's own features you
  turned off. The whole list is below.
- **A random ID, never your name or account.** Wisp makes it up when you say yes. It's there so I can see if people keep using Wisp.
- **See it yourself:** in Settings, under **Support**, **See what's sent** shows the last report exactly as it was sent, and the hour so far.
- **Stop:** untick **Share usage stats** there. Wisp stops and deletes what it had counted on your PC.
- **Delete:** click **Delete my data** there. Every usage stats report under your ID is deleted from the server, and Wisp forgets
  the ID. Totals have no ID, so they stay. Problem reports are separate and aren't deleted.
- **What "removed from the server" means:** when Wisp says that, your reports are gone from the database. A copy can stay in the database's
  backup for up to 7 more days, then that's gone too.

## What's in a report

| | |
|---|---|
| Who | the random ID, the version of this list, Wisp's version, the report's number, minutes played |
| Tracking | the most achievements tracked at once: story, other, and how many of all of them have a route in your marker packs; if the Target List was open |
| Guiding | minutes led by the 2D wisp, by the 3D wisp, and with an arrow on the screen; if BhudLens was on |
| Points and paths | how often a route's points were turned on, by tracking or with a click; how often you showed a route with a click; if Pathing was on; the Pack items setting |
| Hide and show | how often you used Hide all, Hide story items, Restore, and the eyes on the cards |
| Searching | how often you searched on All achievements or filtered the Story tab by text, and how often you picked a filter (mastery point, title, item to keep) on All achievements and on Here |
| Clicks | how often you clicked a wisp icon, copied a waypoint, opened a wiki page, marked a step as done by hand, opened the Inspector, and opened a "?" |
| Settings | how often you opened each page of the settings: Guide wisp, Target List, Inspector, General, Hunt & Esc, Profiles, Support |
| Achieved | steps and achievements finished, each split in two: Wisp led you to that achievement in the last 5 minutes, or it didn't |
| Tabs | minutes with Story, Here, Closest to done, All achievements and the Inspector on the screen |
| Characters | how many you played; if they each have their own Target List and Pathing changes; how many Pathing profiles you have |
| Turned off | which of 13 features you turned off: guide, guide heading, arrows and distance on the list, Here in the Target List, the notification on map change, both overlay modes, untrack when completed, pack items, Target List and Pathing per character, the corner icon |
| Progress | how much of all achievements, and of the story on this character, is done, in steps of 5% |

Searching, Clicks and Settings are new in 1.1.0. They're only numbers, each at most 1,000 a report, and only for what you do yourself: not for
a page or window that Wisp opens on its own.

**Never:** account, character or profile names, which achievements, what you searched for, which filter, waypoint or wiki page, the map you're on, the names of marker packs, your API key, file
names or folders, your language, or anything about your PC. There's no free text in it.

## Where it goes and how long it's kept

- To `wisp.evannadeau.ca`, a server of mine at Cloudflare. Only I can read the reports.
- **A report is deleted when it's 12 months old**, by a job that runs once a day, so it can take up to a day longer. After that it can stay
  up to 7 more days in the database's backup, which can't be cleared sooner. The same 7 days go for **Delete my data**.
- **Totals:** each night the day before is added up, for example how many players used the Target List. Those daily totals have no ID and are
  deleted after 12 months. Before old reports are deleted, they're also added to monthly totals without an ID, which are kept for good. **Delete my
  data** can't take you out of totals that are already added up.
- The server keeps the day a report came in, not the time. It doesn't read or keep your IP address. Cloudflare has to handle it to get the
  report there.
- **A problem report is separate.** Your ID is never in it, in Wisp's log or in the diagnostics file, and nothing in a problem report says
  which stats are yours.

## If deleting doesn't work

**Delete my data** first saves that sharing is off, then has the server delete your reports, then forgets the ID. If one of these fails,
Wisp stops there, says which, and keeps the ID so you can try again. If the server keeps refusing, tell me with the problem report form on
the same page. Nothing is counted or sent meanwhile. Only when Wisp can't write to its data folder at all, your old choice is back at the
next start; it says that too, for a delete and for unticking. Without the ID, nobody can tell which reports are yours, me included. So click
it before you remove Wisp or its files.

## How it's built

- **Two files** in Wisp's data folder, neither of them in the settings. `usage_stats.json` has the answer, the ID and the number of the last
  report; it's there from the first answer on. `usage_counts.json` has the hour so far, the reports that wait and the last one sent; it's
  only there while sharing, or while Wisp asks again after an update. It's saved every 5 minutes, so that's what a crash can lose. A damaged `usage_stats.json` counts as no answer,
  never as a yes. One that can't be opened stops it for the session.
- **A no that can't be written** to `usage_stats.json` leaves an empty `usage_stats.off` next to it. While that's there, a yes doesn't count.
- **One Wisp at a time.** Blish can run twice, for two games, on one data folder. Wisp holds `usage_stats.lock` open while it runs; it's empty,
  and also there before there's an answer. A second copy doesn't ask, count, send or write, and Support says why. It tries again each minute,
  so it takes over when the first closes. Windows lets go of the file when a program ends, so a crash blocks nobody.
- **The file has the last word.** It's read again right before each report goes and before a new number is saved. If it no longer has the same
  yes, Wisp takes over what it says and drops what it counted. Only a click writes a new yes.
- **A synced folder:** Documents can be in OneDrive, so two PCs can use the same files in turn. The lock doesn't reach the other PC. The higher
  report number, saved or known, is used, so a number isn't used twice. Two PCs that play at the very same time can still use the same number,
  or bring back an older file, before the sync catches up. The server then drops a report as a copy, or an untick has to be done again.
- **The number** goes up with each report and is saved before the report can go. It goes on after unticking, a restart and an update, and
  starts again only with a new ID: the server takes a number it has seen for a copy.
- **Counting** (`UsageCounter`): `Module.Update` adds up time and `UsageReader` looks once a second, so a frame costs an addition. Files are
  written on another thread while you play, and a frame never waits for them. Only time
  in the game world counts. A report closes after 60 minutes of it; the last part is saved when Blish closes and sent at the next start.
- **Progress** comes from `SessionSummaryService`, when the game's API answers. The first answer after a yes is skipped, since it can have
  what was done before it.
- **Sending** (`UsageStats`, `UsageSender`): one at a time on a pool thread, 5 to 10 seconds apart, at most 48 waiting, then the oldest goes. The
  sender asks for the yes itself, right before each request.
- **Everything is brought inside the server's limits** in `UsageHour.ToReport`, since it refuses a whole report for one number over its maximum.
- **What's counted as one** (`PlayerActions`, called from the windows where the click is handled):
  - a search, once it was carried out and its text was left alone for 2 seconds. Typing on or emptying the box starts that over. Another filter
    does the same search again, and that isn't counted.
  - a filter, each time another one is picked. Going back to Everything isn't counted.
  - a click on a wisp icon in the Target List, to send the wisp there or to stop it.
  - a waypoint, when its code was copied: the icon in the Target List's title bar, Copy waypoint in the Inspector, and a waypoint in the wiki's text
    there. Codes of other places in that text aren't counted, and neither is a code without a name next to it.
  - a wiki page: the Wiki button and the links in the wiki's text, both in the Inspector. Links to other sites aren't counted.
  - a step that's ticked, by right-click or with its box. Unticking isn't counted.
  - the Inspector, when a click opens it. With it open already, a click that shows another achievement in it isn't counted.
  - a "?", when it opens, in the Wisp window, the Target List and the Inspector.
  - a Settings page that's picked in the menu, or with the button in the note after an update. The page the tab opens with isn't counted.
- **A changed list** needs a higher `UsageReport.CurrentFormat`. A yes to the old list then no longer counts, and Wisp asks again. 1.0.x sends
  format 1, 1.1.0 and later format 2, and the server takes both.
- **Coming from 1.0.x with a yes:** the reports that still waited and the part of an hour that was counted stay in `usage_counts.json`, untouched,
  until there's an answer. A yes sends them in format 1, which is what the first yes was for, and the new counts start at 0. The ID and the report
  number go on. A no deletes them.
- **Going back to 1.0.x:** it doesn't know a yes to format 2, so it asks again. The ID, the number and a no stay. Reports that still waited are
  deleted.
- **The log** says when a report wasn't taken, without its number: the log goes along with a problem report.

| Answer | What Wisp does |
|---|---|
| 200, stored or duplicate | the report is done |
| 400, 413, 415 | drops it, it would never be accepted |
| 410 | stops counting and sending until another version of Wisp; deleting still works |
| 429 with `idLimit` or `dailyLimit` | tries again at a random moment in the 2 hours after 00:01 UTC |
| any other 429 | tries again in 1 to 6 minutes |
| 503, no connection, anything else | tries again in 1 to 2 hours |

These waits last through a restart. They're random because many players can get the same answer at once. For the same reason a report goes
0 to 10 minutes after its hour is full, or after Wisp starts: after a game update everybody starts to play together.
