# Changelog

Keyed by the `version` in `src/Wisp/manifest.json`. Dates are release dates.

## Wisp 1.1.0 (2027-01-02)

- **New:** achievement cards and the Inspector show when an achievement gives a mastery point, a title or an item to keep: a weapon, armor,
  a back item, a mini or a skin. Point at the icon to see which one. A mastery point you already got from another achievement doesn't show,
  as in the game.
- **New:** a filter for these on the All achievements and Here tabs. On All achievements it leaves only the categories where you still have
  one to get, with how many, and it works together with the search.
- **Changed:** the All characters heading in the Target List has the game's own arrow for opening and closing it, and lights up under the
  mouse. It was a typed "v" or ">".
- **Changed:** the usage stats, if you share them, also say how often you search, pick a filter, click a wisp icon, copy a waypoint, open a wiki
  page, tick a step, and open the Inspector, a "?" and each page of the settings. Never what you searched for, or which achievement, waypoint
  or wiki page. If you said yes before, Wisp asks you again, and counts and sends nothing until you answer. If you said no, it stays a no.
- **Fixed:** when the game's API didn't answer for the map you're on, the Here tab stayed empty and waypoints and areas were missing until you
  changed map. Wisp now asks again after 10 seconds, after 30 more, and then every minute for as long as you're there.
  When the API says the map or its waypoints don't exist, which isn't always true, it asks again every 5 minutes and the next time you're there.
- **Fixed:** after logging in to another account with Blish open, Wisp showed the first account's progress for up to five minutes. It now
  checks as soon as Blish passes on the other account's API key, and takes the first account's progress away.
- **Fixed:** what you did long ago on another account no longer takes achievements off your Target List or drops steps you ticked by hand.
  Both accounts still share the list, what you hid and your ticks.
- **Fixed:** the Story tab forgot where your characters are, pins included, when you opened it on another account.

## Wisp 1.0.1 (not released by itself; part of 1.1.0)

- **Fixed:** Wisp said you don't own Visions of Eternity when you do. The game's API leaves that expansion out of its list for everybody, so
  Wisp no longer goes by the list for it.
- **Fixed:** the same for Heart of Thorns, when it came with your Path of Fire.
- **Changed:** a problem report has its own line for the expansions the game's API lists. It was only in the log part.
- **New:** click the guide heading at the top of the Target List to open its achievement in the Inspector, as a click on a name in the list does.

## Wisp 1.0.0: the first full release (2027-01-01)

- **Fixed:** the Story, Here and Closest to done tabs said there was no API key, or to check it, when Blish took longer than 20 seconds to hand
  it over. Wisp waits two minutes now, and the Story tab says that it can take a while.
- **Fixed:** a full disk or a crash while saving could empty your Target List. Wisp now keeps the save before it, and reads that one if the last
  one is damaged. A save that another program has open is no longer taken for a damaged one.
- **Fixed:** steps you tick by hand are saved within seconds, and no longer only when Blish closes.
- **Fixed:** Blish could freeze, rarely, while the Here tab was being worked out.
- **Fixed:** Wisp could fail to start while another program, like OneDrive, was reading one of its files.
- **Fixed:** when one request to the game's API failed, some skin and miniature collections could show the wrong steps as done until you
  restarted Blish.
- **Fixed:** after turning Wisp off and on again, changing a Target List setting could go wrong in the window that was already gone.
- **Fixed:** achievement cards and settings rows you had left behind kept working in the background until you closed Blish.
- **Changed:** the search on the All achievements tab starts at three letters and shows the first 200 it finds. One letter could stop the game
  for a while.
- **Added:** a tooltip on the Target List's number of achievements you can do on this map.
- **Removed:** the Target List's "⋯" menu, which couldn't be clicked. **Hide all**, **Hide story items** and **Restore** are in the settings,
  under Profiles.
- **Changed:** clearer texts in a few tooltips and messages.

## Wisp 0.35.0: one marker pack per achievement (2027-01-01)

- **New:** when more than one of your marker packs has an achievement, Wisp turns on the pack that covers the most maps and steps, and
  another one only for maps or steps that one doesn't have. Points and paths are chosen separately. If you had switched one of them off
  in Pathing and left another on, Wisp keeps to the one you left on for as long as the route is on.
- **New:** Wisp turns on only what you chose to see of an achievement: with points only, it doesn't turn on categories that have only paths.
- **New:** when nothing of an achievement is left on the map you're on, Wisp also unticks what it had ticked in Pathing for that map, unless another
  route it shows needs it. When a step opens there again, as with a daily, it's ticked again once you're on that map. A category for several
  maps is unticked when all of them are done; until then its points and paths are only hidden on the maps that are.
- **New:** to see such a category anyway, tick it again in Pathing. The next time you start Blish its points and paths are hidden again if
  nothing is left there, and it stays ticked.
- None of this unticks what you had ticked in Pathing yourself before Wisp needed it.
- **Changed:** the Target List's *Open Wisp* icon opens the tab you used last, like the corner icon. It always opened All achievements.

## Wisp 0.34.0: done on this map, off your map (2027-01-01)

- **New:** once nothing of an achievement is left on the map you're on, Wisp hides its points and paths there, for the routes Wisp shows.
  Other maps keep theirs, and they come back when a step opens again, as with a daily. Pathing's own switches don't change.
- **New:** to see them anyway, click *Show points* or *Show paths* in the Inspector or the Target List's menu. They then show on this map
  only, and *Hide* hides them there again, until Blish closes. To switch a route off for all maps, do it on a map with something left, or drop
  it from your Target List. The buttons still work for all maps when Wisp isn't showing the route, or when it has no points or no paths on
  the map you're on.

## Wisp 0.33.3: switch a route off when you're done with it (2027-01-01)

- **Fixed:** the Inspector's buttons that show or hide a route's points and paths were gone when nothing was left on the map you're on. Now they're
  there for every achievement with a route in your marker packs, so you can still hide a route that Wisp shows.
- **Fixed:** a finished achievement that stays on your Target List, such as a daily, can have its points and paths hidden too.
- **Changed:** a link from the wiki's data only opens if it's a web address.

## Wisp 0.33.2: no more routes to finished steps (2027-01-01)

- **Fixed:** the wisp, the arrows and the Next line could lead to a step you had finished, if the marker pack doesn't say which step a trail
  or pin is for (Dive Master in Lion's Arch). Where the wiki lists a map for every step, Wisp now skips the trails and pins on a map once
  all its steps are done. Where it lists areas, a trail goes as a whole once it only leads to finished steps.
- **Fixed:** Wisp read the points of trails with north and height swapped, so distances, arrows and the wisp were off for every trail.
- **Fixed:** the far end of trails over 1.6 km was missing.
- **Changed:** Wisp leads to the closest pin, and to a trail only where no pin is left. Cards and Here still count both.
- **Added:** still led to a finished step? Go there and right-click the step in the Inspector: Wisp stops guiding to the trail or pin you're
  at. The step gets a blue bar. On a step that isn't done, the same click also ticks it. If the step is open again, because you untick it or
  a daily resets, so are its trail and pin.
- **Changed:** **Stop guiding to this trail** now drops the whole trail, not only its closest point. **Undo** shows as long as there's
  something to bring back, also after a right-click on a step.
- **Changed:** on the first start, Wisp reads your marker packs again in the background. Until it's done, cards have no distances or routes.
- **Fixed:** a pack that was in use while Wisp read it could stay missing until a pack changed. Wisp now tries again on the next start.

## Wisp 0.33.1: steps you tick yourself (2027-01-01)

- **Changed:** in the Inspector, a step you ticked is now solid blue with a readable number. It turns green when the game confirms it.
- **Added:** the Inspector's **?** and the tooltips say what a tick does: Wisp skips that step and leads you to the next closest one, so you
  don't have to wait for the game's progress to update.
- **Changed:** a step that can't be ticked says so in its tooltip, and why: it has no match in the game's own list.
- **Fixed:** when the game marked a whole achievement as done, the Inspector showed its steps as not done. They're green now.
  Where it needed only some of its steps, they stay gray and the tooltip says that the game doesn't tell which ones counted.

## Wisp 0.33.0: what the icons mean (2027-01-01)

- **Added:** a **?** at the top of Wisp, the Target List and the Inspector. It opens a small window that explains icons, colors and
  clicks that aren't obvious. In Wisp it goes with the tab: the cards, or how the Story tab picks your story. Click it again to close it, or Esc.
- **Changed:** a card's route icons are now the same gray whenever they're off, and bright blue in a box when they're on, as before. They
  no longer take the color of the line on top of the card. Their tooltip says in a few words what the markers do when you finish a step.
- **Changed:** a Target List too narrow for its title now says "Targets". The waypoint icon moved a little to the left, for the **?**.
- **Changed:** if the list of Pathing profiles was lost and found again, the message now says "Your profiles are back".

## Wisp 0.32.1: one set of options (2027-01-01)

- **Changed:** in Settings, **Guide wisp** always shows one set of options: those of the wisp you really get. With **World (3D)** but no
  live positions that's the 2D wisp, so you see only the 2D options, and the note under the dots says why.
- **Changed:** if live positions come or go while the page is open, its options stay as they are until you open it again or change the style.
- **Changed:** `docs/USAGE-STATS.md` says what "removed from the server" means after **Delete my data**.

## Wisp 0.32.0: only the options of the wisp you use (2027-01-01)

- **Changed:** in Settings, under **Guide wisp**, you now see only the options of the wisp in use: the 3D ones with **World (3D)**, the 2D
  ones with **Screen (2D)**. With World but no live positions you get the 2D wisp, so both show. Hidden options keep their values.
- **Changed:** nothing on that page moves by itself any more. If live positions drop out while it's open, the 2D options are added at the
  end and stay until you open the page again or change the style. The room for the note under the dots stays the same too.
- **Changed:** after **Delete my data**, Wisp says that your usage stats have been removed from the server. If the server couldn't delete
  them, it says to try again later, and to tell me with the form below if it keeps failing.

## Wisp 0.31.2: what "Delete my data" deletes (2026-12-31)

- **Changed:** the server now adds up each day in totals without an ID. **Delete my data** deletes your usage stats, but can't take you
  out of those totals. Its tooltip and `docs/USAGE-STATS.md` say so. It doesn't touch problem reports.

## Wisp 0.31.1: a clearer question, and an icon for Support (2026-12-31)

- **Changed:** the question about usage stats now says what they're for: showing me which features you use, so I know what to improve.
- **Fixed:** **Support** has its speech bubble icon again in the list on the Settings tab.

## Wisp 0.31.0: share usage stats, if you want to (2026-12-31)

- **Added:** Wisp can send me which features you use and how much you finish, once an hour while you play. It asks once, when you open its
  window. Nothing is counted or sent unless you say yes, and it uses a random ID, never your name or account.
- **Added:** in Settings, under **Support**: turn it on or off, **See what's sent**, and **Delete my data**. What's in a report and how long
  it's kept is in `docs/USAGE-STATS.md`.

## Wisp 0.30.2: Support is on the Settings tab (2026-12-31)

- **Changed:** the problem report form is now on the Settings tab: pick **Support**, last in the list on the left. The separate Support
  tab is gone. The form works as before, and keeps what you wrote when you pick another page.

## Wisp 0.30.1: names in problem reports, and what happens to your lists (2026-12-31)

- **Added:** with **Target List per character** off, a line under it says that the lists of your other characters are saved and come back
  when you tick it again. It shows only when there are any.
- **Fixed:** your characters' names are also replaced in a report with a dot, comma or slash for the space ("Zara.Moonfall"), when two share
  a word ("Mara Zara Moonfall"), and when the text box stopped you halfway through one.
- **Fixed:** what you wrote after "OneDrive -" in a report was left out. After a path like `D:\OneDrive - ...` a few words still can be.
- **Changed:** when you fill a text box to its limit, the last 100 to 300 characters aren't sent, since a name could be cut off there.
- **Fixed:** in the text boxes on the Support tab, Home and End go to the ends of the line you see. With Ctrl they go to the ends of the
  text.

## Wisp 0.30.0: report a problem from Wisp (2026-12-31)

- **Added:** a **Support** tab, under Settings. Say what happened and click **Submit report**: Wisp saves it with its log, settings and
  versions, and tries to send it. If it arrives, you get a report number. Nothing is sent until you click.
- If a report can't be sent, Wisp says why and keeps what you wrote, so you can try again.
- **Changed:** **Save diagnostics file** is gone from Settings. Each report saves that file in `wisp/diagnostics` (the newest five), with
  what you wrote in it. Its folder doesn't open any more.
- Your character and account names are replaced in what you write too, but not under "How can I reach you?".
- **Fixed:** in the diagnostics file, part of another Windows user's very long name could stay, and so could a computer's name in some
  network paths. Text you copied or sent in chat could be in there after Blish failed to copy or send it.

## Wisp 0.29.0: one file for a bug report (2026-12-30)

- **Added:** **Save diagnostics file**, on the Settings tab under General. It saves one text file for a bug report and opens its folder:
  versions, your settings, how much Wisp has saved, and the log of this session and the one before. Nothing is sent. Look through it,
  then add it to your report yourself.
- Character and account names, your home folder, and API keys are replaced. Warnings and errors of modules Wisp doesn't work with are
  listed without their text, since that can have anyone's name in it.
- The files are in `wisp/diagnostics`. Wisp keeps the newest five.

## Wisp 0.28.0: the Pathing half of the Profiles page (2026-12-30)

- **Changed:** the Pathing half of the Profiles page shows only what's of use. At first that's the checkbox, the Hide and Restore
  buttons and **New profile**. The dropdown, **Rename** and **Delete** come with a second profile.
- **Changed:** the checkbox is called **Pathing per character** (it was "Each character keeps its own changes on top"). Under it are
  your characters and the profile each one uses, and how many changes you have on the character you're on.
- **Changed:** **Copy** is now **New profile**, and asks for a name right away. **Add to the profile** and **Drop** are now named after
  the profile: **Add to Main** and **Back to Main**. **New characters use** is now **New characters start with**, and shows with two or
  more profiles.
- **Changed:** the question when you turn Pathing per character off waits for an answer. It went away after 8 seconds.
- **Changed:** the tooltips of **Hide all**, **Hide story items** and **Restore** say that with Pathing per character on, they're only
  for the character you're on.
- **Changed:** when Pathing isn't there, is loading, or is left alone, the page says so once.
- **Fixed:** turning **Target List per character** or **Pathing per character** off on one character and on again on another lost what
  the second one had. It gets its own list and changes back now, on top of what's there.
- **Fixed:** a route you showed by hand could stay on in Pathing when you changed character while a profile was loading.
- **Fixed:** **Restore** on a character or profile could miss what was hidden elsewhere, such as while Pathing per character was off. A
  category from a new pack that was hidden before a profile had seen it could stay off in that profile for good.

## Wisp 0.27.0: the guide works at once (2026-12-30)

- **Added:** Wisp saves your achievement progress and starts from it next time, so the wisp, the Target List and the Here tab work as
  soon as Wisp is ready. Blish can take half a minute to hand over the API key, and all of them waited for that.
- The Target List says **Progress from your last session** at the bottom until your real progress is in, and why if the API key or the
  API is the problem. So do the Inspector and, for a problem, the Here and Closest to done tabs.
- Until then nothing is announced or untracked, there is no session line, and **Track unfinished**, **Track these** and **Target these**
  wait. The wisp can briefly lead to something you finished while Blish was off.
- Dailies and weeklies that have reset since the save count as not done, as soon as Wisp knows from the game's API that they reset. It
  remembers that for the next start.
- The progress is in `wisp/account_progress.json`, without your account's name.
- **Fixed:** opening the Story or Closest to done tab at the very moment new progress came in could crash Blish.

## Wisp 0.26.3: choose how far away the wisp floats (2026-12-30)

- **Added:** two settings for the 3D wisp, under Guide wisp: **3D wisp distance in front** (3 to 20 m) and **3D wisp distance
  behind** (1 to 10 m). Turning the camera takes the wisp around you on an oval, from one to the other. Lower the second if the wisp
  leaves your screen when the objective is behind you.
- **Changed:** the 3D wisp leads by 8 m when you look toward the objective, down to 3 m when it's behind you. It was 5 m all round.
- **Changed:** the 3D wisp glides to its new spot when you mount or dismount.
- **Added:** a tooltip on the Target List's bottom corner, with **Target List height** on Fit to content: what dragging and
  double-clicking it do.

## Wisp 0.25.1: the Target List keeps its width (2026-12-30)

- **Fixed:** double-clicking the Target List's bottom corner resets its height only. It also made the window about three times as
  wide.

## Wisp 0.25.0: longer lists, and one click for all characters (2026-12-29)

- **Added:** with **Target List per character** on, cards have a second icon next to the eye: two overlapping eyes for **All
  characters**. Click it to track the item for all of them or to move it there, and click it again to drop it for all.
- **Added:** right-click an achievement on the Story tab, or in the Inspector's list of achievements, to **Track for all
  characters** or **Track only on this character**.
- **Changed:** there's no limit of 15 tracked achievements any more. The setting for it is gone.
- **Changed:** with **Target List height** on Fit to content, the list grows to 15 rows and then scrolls. Drag its bottom corner to
  set your own maximum. Double-click the corner to go back to 15.
- **Changed:** the Target List takes less work to refresh, most of all with many items that have nothing on your map.
- **Removed:** the setting **Hide the Wisp window in cutscenes**. Blish has its own: **Cut Scene / Loading Screen** in its settings.
- **Fixed:** the Target List no longer shows on a loading screen or at character select right after Blish starts.
- **Fixed:** the Target List comes back when the world map is opened and closed very quickly, and is remembered as open when Blish
  closes while the map or a loading screen hides it.
- **Fixed:** Wisp's corner icon no longer shows up during loading when Blish is set to hide its icons then.

## Wisp 0.24.0: a list for all characters (2026-12-29)

- **Added:** **All characters**, a list that shows with each character's own Target List. It's for what any of them can work on,
  such as jumping puzzles and weeklies. Right-click a tracked item and pick **Track for all characters**, or **Track only on this
  character** to take it back. It needs **Target List per character**, which is still off by default.
- **Added:** in the Target List it's a section at the bottom. Click its heading to fold it. Folded items keep their markers, and
  the wisp and the closest-item heading still lead to them.
- **Added:** the Profiles page lists your characters and how many items each tracks. **View** shows them, and **Copy** adds them
  to the character you're on.
- **Added:** turning on Target List per character asks once whether what you track stays on this character or is for all of them.
- **Changed:** the Profiles page starts with its two checkboxes, then **Hide all**, **Hide story items** and **Restore**.
- **Changed:** a character Wisp hasn't seen yet starts with an empty list of its own, not a copy.
- **Changed:** a daily or weekly in All characters stays when it's done, also with **Untrack when completed** on. Its route goes
  off, and comes back after the reset.
- **Changed:** **Untrack all** shows with Target List per character on, and empties the list of the character you're on only.
- **Fixed:** a tracked route that two characters share no longer goes off and on when their Pathing changes are swapped.
- For testing: while the Target List is open, the Blish log gets a line a minute on how long it takes to refresh.

## Wisp 0.23.0: a note after an update (2026-12-24)

- **Added:** after an update with something new to find, the Wisp window shows a short **What's new** note above the tab, with a
  button to the page it's about. **Got it** or the button puts it away. New installs don't get one.

## Wisp 0.22.0: Pathing profiles (2026-12-24)

- **Added:** **Pathing profile** on the **Profiles** settings page: named sets of what's on in Pathing. Pick one to load it, and
  copy, rename or delete it. What you turn on or off in Pathing is saved in the loaded profile. You start with one, **Main**, and
  until you make another or tick the box below, nothing changes.
- **Added:** **Each character keeps its own changes on top**, off by default. Characters share a profile and Wisp remembers what
  each one has different, and which profile it last used. **Add to the profile** makes one character's changes everyone's,
  **Drop** goes back to the profile, and **New characters use** picks what a new character starts with.
- **Changed:** **Hide all**, **Restore** and **Hide story items** moved from Hunt & Esc to the Profiles page, under the loaded
  profile. Restore belongs to the profile, or to the character's changes on it.
- **Fixed:** a tracked route that was already on when you tracked it, and that you then turned off in Pathing, stays off at the
  next start.
- **Fixed:** showing a route while Pathing is still loading its packs works once they're loaded.

## Wisp 0.21.0: a Target List per character (2026-12-24)

- **Added:** a **Profiles** page in the settings, with **Target List per character**. Turn it on and each character keeps its own
  Target List, routes, and points and paths choices, and Wisp switches when you do. It's off by default. The character you're on
  keeps the current list, and a character you haven't played since starts with a copy.
- **Added:** **Untrack all**, on the same page, empties the Target List. It asks first.
- **Fixed:** turning Wisp off, or closing Blish, while Wisp was still starting could empty your saved Target List.

## Wisp 0.20.2: the first prerelease, with a switch each for points and paths (2026-12-23)

- **Added:** cards have two switches for a route: a pin for its **points** and a dotted trail for its **paths**. Start with the
  points, and turn on the path if you get stuck. They're dim when off and lit when on. A route with one kind has one switch.
- **Changed:** the switches replace the words "Route", "Guided", "Showing" and "Tracked" on the card. Hover to read what the route
  can tell you. The words stay when the route can't be switched, such as when its pack isn't loaded.
- **Changed:** the Inspector and the Target List's right-click menu have the same two, in place of **Show route in Pathing**.
- **Added:** **Tracked routes show**, under **Pack items**: whether tracking turns on a route's points, its paths or both. Points
  only is the default.
- **Changed:** with Pack items set to Tracked, you can now turn off the route of one tracked achievement.
- **Changed:** **Pack items** is now Tracked by default: tracking an achievement shows its points. If you've used Wisp before, your
  Pack items setting stays as it is; if it was already Tracked, set **Tracked routes show** to both to see the paths again.
- **Changed:** on the Hunt & Esc settings page, **Hide all**, **Restore** and **Hide story items** are now at the top, so the two
  dropdowns sit together.
- It works even when a pack keeps points and paths in one category.

## Wisp 0.19.10: better defaults (2026-12-23)

- **Fixed:** with **Turn off Wisp's routes on disable** on, the routes you showed are off after a restart, also when you just closed
  Blish or it crashed. Tracked routes come back on.
- **Fixed:** hiding one route no longer turns off another that uses the same category.
- **Fixed:** a route you hide or untrack while Pathing is still loading its packs goes off once they're loaded.
- **Fixed:** the Target List says why it's empty (no API key, or the API is down) with its Here section off too.
- **Fixed:** closing the game during a fight no longer makes Wisp forget that the Target List was open.
- **Changed:** when you stop tracking an achievement, a route you showed for it goes off too. Routes for achievements you never
  tracked stay until you hide them.
- **Changed:** new installs start with better settings. Settings you already have stay as they are.
  - **Wisp:** Guide to nearest objective is on, and the 2D wisp is bigger (size 200, area 50).
  - **In combat:** the wisp, the Target List and the Inspector hide.
  - **Target List:** Medium text, two-line rows without an arrow or distance (the heading has both), no Here section, and Esc
    doesn't close it.
  - **Inspector and Story:** Large text in the Inspector, and the Story tab in Story order.
- 0.19.7 to 0.19.9 were test builds and were never released.

## Wisp 0.19.6: fewer settings (2026-12-23)

- **Removed:** the setting **2D wisp smoothing**. The 2D wisp keeps the default smoothing.
- **Changed:** **2D wisp diagnostics log** and **Validate bit alignment** are off the settings page. They're only for
  troubleshooting, from Blish's settings file.

## Wisp 0.19.5: a shorter description in Blish (2026-12-23)

- **Changed:** Wisp's description in Blish is shorter and says what it does for you. The module itself is the same as 0.19.4.

## Wisp 0.19.4: an animated wisp (2026-12-22)

- **Changed:** the wisp is redrawn, sharper and animated, in 3D and 2D: a bright orb with blue flames licking upward, small
  wisps drifting off the top, and a light that pulses at uneven moments.
- **Changed:** the corner icon, the window emblems and the Target List's wisp icons match it, the corner icon in the plain
  light grey of Blish's own. Closest to Done has an icon of its
  own, a ring that's nearly full.
- **Changed:** when the 3D wisp gets another target, it swings around you to the new direction instead of jumping there.
- **Added:** **3D wisp size**, from 20 to 200%. The default, 50, makes it a little over half as big as the old wisp.
- **Changed:** **Guide wisp style** is now **Guide wisp render style**, and the settings that only change the 2D wisp say so in
  their names.
- 0.19.0 to 0.19.3 were test builds and were never released.

## Wisp 0.18.4: the 3D wisp gets left behind, and the main window hides in cutscenes (2026-12-22)

- **Added:** **3D wisp trailing**. When you jump, dash, turn or run off, the 3D wisp gets left behind and takes a moment
  to catch up. Pick Off, Light, Medium (the default) or Strong. Running steadily straight ahead looks the same as before.
- **Added:** **Hide the Wisp window in cutscenes**, on by default. The main window now closes during cutscenes and loading
  screens and comes back after, as the wisp, the Target List and the Inspector already did.
- 0.18.0 to 0.18.3 were test builds and were never released.

## Wisp 0.17.5: a smooth 3D wisp, or the 2D one (2026-12-22)

- **Changed:** the World wisp now uses the game's live positions, which the BhudLens module passes into Blish. It needs the
  BhudLens and RTAPI addons in Nexus. When live positions have been gone for 2 seconds you get the 2D wisp instead of the
  old 3D one that jittered. Picking Screen still always gives you the 2D one.
- **Added:** two dots under **Guide wisp style** say whether BhudLens is on and live positions are coming in. If they
  aren't, a note says why you're seeing the 2D wisp.
- **Added:** **Draw 3D wisp**, for when BhudLens draws Blish's 3D elements inside the game. **Over Game UI
  (smoothest)** is the default. **Behind Game UI (some jitter)** lets the game's windows and HUD cover the wisp.
- **Removed:** the **Use Nexus addon camera data** setting. Wisp doesn't need a Nexus addon of its own any more. A saved
  value is ignored.
- 0.17.0 to 0.17.4 were test builds and were never released.

## Wisp 0.16.1: a smooth World wisp with BhudLens on (2026-12-22)

- **Fixed:** with the World wisp fed by Wisp's Nexus addon, turning BhudLens on no longer makes it jitter. BhudLens moves
  Blish's 3D elements as if they stood still in the world, and the wisp moves with you, so Wisp now paints it on Blish's
  flat layer while BhudLens is on. There it draws over terrain and the game's own interface.
- 0.16.0 was a test build that didn't fix it and was never released.

## Wisp 0.15.4: the window background stays inside the window (2026-12-22)

- **Fixed:** the background of the Wisp window, the Target List and the Inspector no longer sticks out above the title
  bar. A crop from 0.12.14 pushed it 45 px up.
- **Fixed:** the Wisp window's background now ends at the window's left edge, as Pathing's does, instead of fading out past
  the tabs.
- **Changed:** the selected tab's background now matches the window's more closely. Double-clicking the resize corner of the Wisp
  window or the Target List resets it to 913 x 731, Blish's standard size for this panel (it was 913 x 686).

## Wisp 0.15.3: Hide all, plainly (2026-12-22)

- **Changed:** the button under Pack items reads "Hide all" again, and so does the Target List's window menu. What it does
  hasn't changed.
- **Changed:** the module description no longer says "spoiler-free". The Story tab lists chapters ahead of you, so that
  was more than Wisp can promise.

## Wisp 0.15.2: the No Spoilers button (2026-12-22)

- **Changed:** the Hide all button under Pack items now reads "Hide all (No Spoilers)", and the same action in the Target
  List's window menu says so too. What it does hasn't changed.

## Wisp 0.15.1: tracked routes show on the badge (2026-12-22)

- **Fixed:** with Pack items set to Tracked, the route badge on a tracked achievement's card (in Here, for example) now
  reads "Tracked", in the same color as "Showing", instead of still reading "~ Route". Its tooltip says why the route
  is on. (#113)
- **Fixed:** the badge now updates right away when a route is shown or hidden from the Inspector or the Target List,
  and when Pack items changes. Before, it waited until you hovered it.

## Wisp 0.15.0: no arrow or distance in the Inspector (2026-12-21)

- **Removed:** the arrow and the distance on the Inspector's Next line. The Inspector can't know which point is
  done until the API reports it, so the Target List and Here give the guidance instead. The Next line still names
  the nearest step.
- **Removed:** the **Show arrow on the Next line** setting that 0.14.0 added. A saved value is ignored.

## Wisp 0.14.1: Pathing parents and Insights under story folders (2026-12-21)

- **Fixed:** when Wisp turns a Pathing category on (Show route in Pathing, Tracked, Restore), it now turns on the
  folders above it first, top down, then the category. Restore never turns on a folder you had off before the hide.
- **Fixed:** Hide story items no longer hides mastery insights inside a story folder, as 0.13.0 said it would. The
  insight, its markers and the folders above it stay on; everything else in the story folder is still hidden.
- **Fixed:** an unreadable `wisp/pathing_snapshot.json` is kept as `pathing_snapshot.json.bak` instead of being
  overwritten by the next hide.

## Wisp 0.14.0: arrow and distance switches per place (2026-12-21)

- **Removed:** the blended "Show direction arrows (guide heading, list, Inspector)" setting. If you had it off, turn off
  the arrows you don't want below; each one is now its own checkbox.
- **New:** under "Show guide heading in the Target List", **Show arrow on guide heading** and **Show distance on guide
  heading** (both on by default).
- **New:** **Show arrow on the Next line** on the Inspector page of Settings (on by default).
- "Show arrow on list items" and "Show distance on list items" are unchanged.

## Wisp 0.13.0: No Spoilers buttons for Pathing (2026-12-21)

- **New:** three buttons under Pack items (Settings > Hunt & Esc), also in the Target List's window menu.
  **Hide all** turns off every Pathing category. **Hide story items** turns off only story categories: story folders
  and Story Journal achievements (Living World map achievements count; mastery insights don't). **Restore** turns back
  on what was on before, and never turns anything off. Packs stay loaded, so Show route in Pathing and Tracked still
  turn single routes on.
- Before hiding, Wisp saves what was on to `wisp/pathing_snapshot.json`, so Restore works across restarts. Open
  reveals and tracked routes stay on after a hide. The buttons are greyed out while Pathing is loading and while Pack
  items is Leave alone; a short line says what happened ("Hid 2,638 items").
- **Changed:** switching Pack items to Leave alone now also restores what the buttons hid. Nothing happens to Pathing
  until you press a button.
- **Changed:** when Wisp shows a route, it reads each Pathing category's own on/off state instead of the inherited one.
  A category you had on under a folder you'd turned off is no longer turned off when the route is hidden again.

## Wisp 0.12.29: shorter Pack items tooltip (2026-12-21)

- **Changed:** the tooltip on the Pack items dropdown is now four short lines saying what Off, Tracked and Leave alone
  do. The setting itself works the same.

## Wisp 0.12.28: Module Settings labels show in full (2026-12-21)

- **Fixed:** in Blish HUD's Manage Modules > Wisp > Module Settings, the labels under the three buttons were cut off at
  the bottom on a 4K display. Each label now gets the font's full line height, placed under its icon.
- **Changed:** the first button reads "Settings" instead of "Open Settings". "Open Story" and "Open Here" are unchanged.

## Wisp 0.12.27: the world wisp can read the Nexus addon's camera data (2026-12-21)

- **New (experimental, off by default):** "Use Nexus addon camera data", under Guide wisp. With Wisp's Nexus addon and
  RTAPI loaded in the game, the world wisp takes the character and camera from the frame the game is drawing, instead
  of Mumble's, and skips its smoothing. The setting's label shows what the addon is doing when the page opens: not
  found, found with fresh data, found with no fresh data, or found with the wrong version. Fresh data also says "units
  unchecked": nobody has confirmed yet that RTAPI uses Mumble's units and axes.
- If the addon isn't installed, stops sending, or sends something that doesn't line up with Mumble (another map, a
  position far from Mumble's, a field of view that isn't in radians), the wisp quietly goes back to Mumble and its
  smoothing. Nothing changes for anyone who leaves the setting off.

## Wisp 0.12.26: a cleaned-up trail stops showing as a route (2026-12-21)

- **Fixed:** for an achievement whose marker pack trail has no achievement bits, the "~ Route" badge stayed after you
  had dismissed or gathered every pin on the map, and the achievement stayed on the Here tab. Wisp now counts only the
  pins you haven't dismissed in the Inspector or gathered in Pathing. Once none are left, the badge goes and Here drops
  the achievement as it does for one with nothing left to guide.

## Wisp 0.12.25: Pack items, routes off until you ask (2026-12-20)

- **Changed:** the Hunt mode setting is now **Pack items**, under Hunt & Esc, with three choices. **Off** (the default)
  means Wisp doesn't turn on any routes by itself. **Tracked** is the old Hunt mode: tracking an achievement shows its
  routes and dropping it hides them. **LeaveAlone** means Wisp never changes Pathing at all. If you had Hunt mode on,
  you're moved to Tracked; if it was off, you're on Off.
- **New:** in Off and Tracked you can show one route when you're stuck. Click a guided Here card's badge, or use Show
  route in Pathing in the Target List menu or the Inspector. The badge then reads "Showing" in cyan, and clicking it
  again hides the route. A shown route stays through map changes and restarts until you hide it or finish the
  achievement.
- **Changed:** switching to Off hides the routes Tracked turned on, and switching to LeaveAlone turns off everything
  Wisp turned on. Wisp still only turns off what it turned on, never what you had on yourself.
- **Fixed:** an achievement tracked before Pathing or the marker packs finished loading now gets its routes once
  they're ready. Before, it got nothing until you tracked it again.
- **Fixed:** when two routes share a parent category, hiding one no longer hides the other.

## Wisp 0.12.24: a shorter README and a new module description (2026-12-20)

- **Changed:** the module description in Blish HUD's module repository now says who Wisp is for: players going
  through the story who don't want to miss the hidden extras. The credit line and links moved out of it; credits live
  in the README and `LICENSE`. The README is shorter: requirements, install, recommended marker packs, credits and
  licence.

## Wisp 0.12.23: a new quest clears the Story pin (2026-12-20)

- **Changed:** on the Story tab, the "I'm here" pin lasts until the character gets a new quest. When a refresh finds a
  new quest in a story the tab shows, the pin is cleared and the tab moves to that story, as it does without a pin. The
  status line says so ("Pin cleared by this new quest."). Pinning again works as before, until the next new quest. The
  first refresh for a character, and quests outside any story the tab shows, leave the pin alone.

## Wisp 0.12.22: Module Settings opens Story and Here (2026-12-20)

- **Changed:** Blish HUD's Manage Modules > Wisp > Module Settings panel has three buttons: Open Settings, Open Story
  and Open Here, each opening the Wisp window on that tab. Open Wisp, All Achievements and Open Target List are gone from
  the panel; the corner icon, its right-click menu and the keybinds still open the Wisp window and the Target List.

## Wisp 0.12.21: one heading box (2026-12-20)

- **Fixed:** the heading box on each Wisp window tab showed a hard-edged dark box inside the title-bar art. The art's
  left part was cut off where the right cap starts, while still dark; it is now scaled to fit, so it fades out into the
  cap. The ragged edges and the right cap stay.

## Wisp 0.12.20: title-bar heading boxes, 62 px left padding (2026-12-20)

- **Changed:** the heading box at the top of each Wisp window tab uses the same GW2 title-bar box as the Target List and
  the Inspector (Blish HUD's own title-bar art) instead of the translucent band. Same place, height and buttons.
- **Changed:** the Wisp window's content starts 62 px from its left edge (was 65). Top and right padding unchanged.
- **Changed:** the Wisp window's minimum width is 902 px (was 905), still the smallest that keeps two "Closest to done"
  columns.

## Wisp 0.12.19: heading boxes, tab tooltips, wider left padding (2026-12-20)

- **Changed:** each tab of the Wisp window opens with a heading box, like Blish HUD's own module settings page: a slightly
  lighter band across the tab with the title on the left and a thin dark line under it. Story and Here keep their status
  line as the title; All achievements and Settings get one (their menu panels lose the title it would repeat).
- **Added:** hovering a tab in the Wisp window's sidebar shows its name and one line on what it shows.
- **Changed:** the Wisp window's content starts 65 px from its left edge (was 60). Top and right padding unchanged.
- **Changed:** the Wisp window's minimum width is 905 px (was 900), so "Closest to done" keeps two columns with the
  wider left padding.

## Wisp 0.12.18: fixes from the 0.12.17 test (2026-12-20)

- **Fixed:** the Story tab follows the Wisp window's width live; its header, toolbar and rows used to keep the old width
  until you switched tabs and back.
- **Fixed:** "Closest to done" shows two columns again. 0.12.17's wider left inset dropped it to one at the 900 px
  minimum width.
- **Changed:** the Wisp window's side padding is back to 0.12.16 (content 13 px from the tab sidebar), and its top
  padding is 13 px to match (was 20). The Target List and the Inspector keep 0.12.17's padding.
- **Changed:** with no path packs installed, the Here tab says so and suggests installing some, instead of
  "only guided achievements shown here".

## Wisp 0.12.17: padding like Blish's own windows (2026-12-20)

- **Changed:** content in the Wisp window, the Target List and the Inspector starts 20 px under the title bar (2 px in
  0.12.16), matching Blish's own Settings window. The Wisp window's content also sits 20 px right of the tab sidebar (was 13).
  One constant for both, `WindowTopLayout.ContentInset`.
- **Changed:** half the side padding in the Target List (rows 15 px from the left edge and 30 px from the right, were 30 and
  60) and the Inspector (text 20 and 24 px, were 40 and 48; the window is 44 px narrower for the same content width).
- **Changed:** "Show direction arrows" moves from the Guide wisp settings to the top of the Target List settings, relabelled
  "Show direction arrows (guide heading, list, Inspector)". Same setting, same saved value.

## Wisp 0.12.16: content flush under the title bar, Settings menu (2026-12-20)

- **Fixed:** the empty band under the title bar in the Wisp window, the Target List and the Inspector. Blish placed the content
  40 px below the title bar whatever the panel crop; each window now moves its content up to 2 px under it. The Target List
  and the Inspector keep their outer size, so they show more content (Fit to content windows get shorter).
- **Changed:** Target List names keep a fixed indent: the arrow's slot stays reserved when the arrow is hidden, in both row
  layouts. The distance column still collapses when hidden.
- **Changed:** the Settings tab has a left menu like Blish's own Settings window (Guide wisp, Target List, Inspector, General,
  Hunt & Esc); the page on the right shows the picked group only and remembers it for the session.

## Wisp 0.12.15: tighter top, one Settings tab (2026-12-20)

- **Changed:** less space above the content in the Wisp window, the Target List and the Inspector (title-bar gap, content
  insets); the main window now crops the panel art's blank top band like the other two.
- **Changed:** one Settings tab with a heading per section (Guide wisp, Target List, Inspector, General, Hunt & Esc) replaces
  the Guide, Windows and Settings tabs. No setting or saved value moves.
- **Added:** "Show arrow on list items"; "Show distance" is now "Show distance on list items". Both affect the Target List rows
  only: the guide heading always shows its arrow and distance. Hidden columns take no room.

## Wisp 0.12.14: single-line rows, closer to the title bar (2026-12-20)

- **Changed:** Target List rows are one line by default: arrow, name, distance, then the count, the eye and the wisp icon on
  the right. The name takes all leftover width and is trimmed; the arrow, distance and icons never are. The arrow slot, the
  distance column and the icon column are the same on every row. No separate objective-name line in this layout (the heading
  and the Inspector have the detail).
- **Added:** "Target List row layout" (Windows tab): Single line (default) or Two lines. Two lines puts the name alone on line
  1 and the arrow, objective (when it has a name of its own), distance, count, eye and wisp icon on line 2.
- **Changed:** the guide heading's text is 2 px larger than the list text (14 to 20 px across the four text sizes).
- **Fixed:** the blank band under the title bar of the Target List and the Inspector. The panel art's top band, drawn below
  the title bar, is cropped so content starts 4 px under it; Fit to content shrinks by the same amount. The main Wisp
  window is unchanged.
- **Changed:** the three Esc options (Achievements window, Target List, Inspector) are back together on the Settings tab.

## Wisp 0.12.13: guide heading, Show distance, no duplicate line (2026-12-20)

- **Added:** "Show guide heading in the Target List" (Windows tab, default on): a highlighted strip under the title bar saying
  what the wisp is guiding to (arrow, name, distance). It marks " (pinned)" when a row's wisp icon chose the target, and it
  takes no space while nothing is guided to or the setting is off. It follows the guide live.
- **Added:** "Show distance" (Guide tab, after "Show direction arrows", default on). Off hides the metre count in the Target
  List rows and heading.
- **Changed:** a row's second line is dropped when the objective only repeats the achievement name (or has none). Its arrow
  and distance go on the name's own line, after the name, and only when they fit without trimming it; otherwise a second
  line holds just the arrow and distance. With arrow and distance both off there is no second line, and the row is shorter.
  The row's wisp icon sits on the name line, left of the count, for those rows.
- **Fixed:** the Inspector's blank band under the title bar (the content's 10 px inset, left from the old Pin/Clear labels, is
  3 px). The Target List's own top inset is 2 px.
- Behaviour, as read from the code: an active row wisp icon overrides the nearest and stays on that item until clicked again
  or the item is untracked. If that item has no spot to lead to (locked, area, hint), the wisp shows nothing; it does not fall
  back to the nearest.

## Wisp 0.12.12: Windows tab, eraser Clear, scrolling settings (2026-12-20)

- **Changed:** the Inspector's "Pin" label is gone. The pin code stays (dormant, tested) and is on the backlog for a keep-or-delete review.
- **Changed:** Clear is now an eraser icon in the Inspector's title bar, left of the overlay glyph, shown only while the
  Inspector shows something. Tooltip: "Clear: stop showing this item". Falls back to a text glyph if the icon fails to load.
- **Fixed:** the Guide and Settings tabs had no scroll bar when the window was shrunk. They now follow the tab's size,
  scroll with a vertical bar whenever the rows are taller than the tab, and keep a gutter so the bar never covers a control.
- **Added:** a Windows tab (between Guide and Settings) holding every Target List option, then every Inspector option, under
  two headings. Settings keep their keys and stored values; only where they show moved.

## Wisp 0.12.11: Clear works (2026-12-20)

- **Fixed:** the Inspector's "Clear" did nothing. The content panel covers the whole content area and was created after the
  Pin and Clear labels, so it sat on top and took their clicks. The labels are now brought to the front after every
  rebuild. A pinned copy shows no Clear and keeps what it shows.
- **Changed:** "Pin" and "Clear" light up under the mouse so they read as clickable. Pin's tooltip says what it does:
  "Freeze this Inspector and open a fresh one on the next click".

## Wisp 0.12.10: fit, trim, empty Inspector, ready Closest to done (2026-12-20)

- **Fixed:** the Target List's fit-to-content height was a hair short, so a scroll bar showed (and sometimes flashed) as
  rows, the Here strip or details loaded. It now measures with a small safety margin, re-fits after every content change
  until the numbers settle, and shows the bar only when the list is taller than the screen cap allows. The Inspector's
  fit has the same margin and also re-fits when its content changes, not only on its 0.25 s poll.
- **Fixed:** with larger text sizes (and a wide window) Target List names were cut short with "..." far from the right-hand
  columns. Names were trimmed once, against the width the row had when it was built, and never again; they are now
  trimmed from the full name against the real width on every resize and text size change, the progress column is only as
  wide as its text, and the Next and Here lines follow. The Inspector's lines and child list do the same.
- **Changed:** the Inspector can always be opened (corner menu, title-bar "i"). With nothing selected it shows "Select a
  target in the Target List to see its details here." A "Clear" button returns it to that. When the achievement it shows
  is untracked (dropped, or finished and auto-untracked) it goes back to the placeholder and no longer reopens on it.
  Pinned copies keep what they show.
- **Changed:** the Closest to done tab no longer starts on "Loading". The ranking is computed in the background once your
  progress is in, and again (debounced) when progress, hide/snooze or the API data change; the tab draws from that.

## Wisp 0.12.9: easier ways to open the Target List and the Inspector (2026-12-20)

- **Added:** right-click the Wisp corner icon for a menu: Open Wisp, Target List (show or hide) and Inspector (show or
  hide). Left click still toggles the Wisp window.
- **Added:** two buttons in the Wisp window's title bar, left of the close button: the eye opens the Target List, the "i"
  opens the Inspector (tooltips say which).
- **Changed:** the Inspector shows one achievement, so "open the Inspector" reopens it on the achievement shown last. Until
  you have clicked a Target List row it has nothing to show: the menu item is greyed with that reason, and the title-bar
  button says so in a notification.
- **Removed:** the "Target List" buttons on the All achievements and Here tabs, now that the title bar has one. The
  "Toggle Target List" keybind and Blish's Module Settings buttons are unchanged.

## Wisp 0.12.8: textured Target List, fit-to-content height, hide in combat (2026-12-20)

- **Changed:** the Target List body is now the main window's panel texture, like the Inspector (the flat black body is
  the fallback if the texture never loads). Its content area is a little narrower than before (the panel has a frame),
  so the minimum width is now 280.
- **Added:** settings "Target List background" and "Inspector background" (Textured or Black, default Textured, live).
- **Added:** settings "Target List height" and "Inspector height" (Fit to content or Fixed, default Fit to content).
  Fit makes the window as tall as its content, at most 85% of the screen, then it scrolls; the width stays yours, the
  top edge stays put, and the height you had as Fixed is kept for when you switch back. The height-fit idea is adapted
  from Quarry PR #8 by Matsadura (MIT).
- **Added:** "Hide the Inspector in combat" (default off) hides the main and pinned Inspectors while in combat and
  brings back only the ones it hid; and "Hide the guide wisp in combat" (default off, Guide tab) hides the world and
  screen wisp while in combat, still leading to the same target afterwards. The direction arrows are not part of the
  wisp and stay (they follow "Show direction arrows").
- **Fixed:** "Inspector overlay background opacity (%)" was so long that it overlapped its number box and squeezed the
  slider; it is now "Inspector overlay opacity (%)". Three other long labels are shortened too (details in their tooltips).
- **Fixed:** the line above the Target List's Here strip is drawn at the strip (it ignored the content area's offset).

## Wisp 0.12.7: the screen wisp orbits you (2026-12-20)

- **Changed:** the screen guide wisp now goes around the middle of its area on a circle instead of sliding along a
  horizontal line: target ahead = top, right = right edge, behind = bottom, left = left edge, with no flat stretch.
  The sweep is narrower and the wisp smaller toward the back, smoothly (no step at 90 degrees). The old radar mapping
  (centre when ahead) is replaced. Easing runs on the angle, so it glides across the bottom at 180 degrees without
  flipping. The small up/down nudge for targets with a known height, arrival (centre and pulse within 3 m) and the
  bob are unchanged. Settings are unchanged. The diagnostics log line now also shows the vertical term and nudge used.
- **Fixed:** a NaN bearing or distance can no longer poison the wisp's smoothed state.

## Wisp 0.12.6: window titles follow the text size, Inspector overlay mode (2026-12-20)

- **Changed:** the Target List and Inspector titles are now drawn at a size from their own text-size setting (body
  size + 4: 16, 18, 20 or 22 px), live. With the defaults the Inspector title is much smaller than before (it was
  Blish's fixed 32 px) and the Target List title larger (it was 14 px). Long titles are trimmed with an ellipsis.
- **Added:** Inspector overlay mode: a ◐ button on the Inspector and the settings "Inspector overlay mode" and
  "Inspector overlay background opacity (%)" (default 0), working like the Target List's. Pinned Inspectors follow
  the setting too.

## Wisp 0.12.5: a Guide settings tab, no more periodic auto save (2026-12-20)

- **Added:** the main Wisp window has a "Guide" tab (before Settings) holding the guide-wisp settings: Show
  direction arrows, Wisp guides to nearest tracked objective, Guide wisp style and all the Screen wisp settings.
  The Settings tab shows everything else. Setting names and stored values are unchanged, so nobody's choices reset.
- **Removed:** the setting "Also auto save every 5 minutes" and its timer. Window placement is saved about a second
  after a change, tracked achievements, dismissed pins and the Story pin shortly after a change, and everything on
  exit or when the module is disabled. A hide or snooze from Here is now also saved shortly after, where it used
  to wait for exit or the periodic save. An old stored "AutoSave" value stays in the file but is ignored and not shown (the tabs list only settings this version defines, as Blish's own settings view does).

## Wisp 0.12.4: Inspector and Wisp window placement, Inspector look, text sizes (2026-12-20)

- **Changed:** the Inspector (the default, unpinned one) and the main Wisp window now remember their position the
  way the Target List does: saved about a second after a move or resize, as fractions of the screen, and pulled
  fully on-screen at load and when the screen size changes. Pinned Inspectors still don't save. Blish's own saved
  position is no longer used for either; until you move a window once, it opens where Blish would put it (the Wisp
  window at its usual default spot) and is only kept on-screen. The Wisp window's old pixel size is still read when
  no fractions are saved yet.
- **Changed:** the Inspector now uses the same panel background as the Wisp window instead of the flat dark one. The
  panel's frame is a little thicker, so the window is somewhat larger around the same content area.
- **Added:** settings "Target List text size" and "Inspector text size" (Small, Medium, Large, ExtraLarge: Blish
  font sizes 12, 14, 16, 18). Medium is the old size. Defaults: Target List Large (one step up), Inspector Small
  (one step down). Changes apply at once, and row and line heights follow the size so nothing is clipped.

## Wisp 0.12.3: the Target List remembers where it is (2026-12-20)

- **Fixed:** moving or resizing the Target List is now saved about a second after you stop, not only on exit,
  so a crash no longer throws the position away. Only the small `persistanceStorage.json` is written.
- **Changed:** the position and size are stored as fractions of the screen (the old pixel fields are still
  written). An existing file with only pixels is converted using the current screen, so nobody loses their spot.
- **Fixed:** the window is pulled fully on-screen at load and whenever the screen size changes (resolution,
  windowed/fullscreen, UI scale), and shrunk if it is bigger than the screen. Going back to the larger screen
  restores the original spot, because the remembered placement is not overwritten by the clamp.
- **Removed:** the settings "Guide wisp position source (test)" and "Guide wisp smoothing (ms)". The World wisp
  always follows Blish's position with 35 ms smoothing. Stale stored values are ignored.
- **Fixed:** "Screen wisp area size (% of screen height)" overlapped its number box; renamed "Screen wisp area
  (% screen)" with the explanation in the tooltip.

## Wisp 0.12.2: screen wisp is a radar of the relative bearing (2026-12-18)

- **Changed:** 0.12.1 put the dot at (bearing minus yaw, elevation minus pitch), and with a normally pitched-down
  camera and unknown target heights it sat in the top half and never showed a target behind you. Now the wisp
  shows the full +-180 degrees of the ground bearing relative to the camera: dead ahead in the centre, 90 degrees
  right/left at the side edges, directly behind at the bottom edge (smaller). Its distance from the centre only
  grows with the angle off-axis, so a 30 degree turn already moves it out about half way.
- **Changed:** elevation minus camera pitch is only a small nudge (at most 25% of the half-size), and only for
  targets whose height is known. Unknown-height targets have no vertical term, so camera pitch cannot bias the dot.
- Diagnostics line, sizes and settings are unchanged from 0.12.1.

## Wisp 0.12.1: screen wisp orbits and swings wide (2026-12-18)

- **Changed:** the screen wisp is now a compass dot. Its angle round the centre of the area is the direction of
  the objective in camera space (bearing minus yaw, elevation minus pitch) and its radius grows with the angle
  off-axis, reaching the edge at about 20 degrees (was 40, in a square), so a modest turn swings it far. Past the
  edge it pins on the circle and shrinks.
- **Changed:** sizes follow the screen height, not fixed pixels. "Screen wisp area size (% of screen height)"
  10 to 100, default 45, replaces the pixel setting (stored pixel values are ignored); new "Screen wisp size
  (%)" 40 to 300, default 100 (about 4% of the height at mid distance, bigger when nearer). Read every frame, so
  resizes and UI scale changes apply. X/Y offsets stay in pixels with wider ranges.
- **Added:** "Screen wisp diagnostics log" (off by default): a `Wisp screen:` line at most once a second with the
  target, player, bearing, elevation, camera pitch and the wisp's position.
- **Fixed:** the style setting's description lacked a comma; the arrived test now checks that the wisp moves from
  an off-centre spot to the centre and pulses.

## Wisp 0.12.0: screen-space guide wisp (2026-12-18)

- **Added:** setting "Guide wisp style": `World` (the existing in-world wisp, default, unchanged) or `Screen`.
  Only one is active at a time, switchable live. Screen draws the same wisp texture as a flat, mouse-transparent
  Blish control on the UI layer, so it avoids the world wisp's stepped-Mumble jitter.
- **Screen wisp:** the box is a window onto the objective's direction in camera space. Horizontal angle =
  ground bearing minus camera yaw (DirectionMath, the arrows' angle); vertical angle = elevation to the
  objective (height difference over ground distance, 0 if the height is unknown) minus camera pitch. Both map
  linearly to the box (edge at about 40 degrees) and clamp there, where the wisp pins and shrinks. Turning
  right moves it left, looking up moves it down, aiming straight at the objective centres it. Bigger when
  nearer (clamped), floating bob; within 3 m it sits centre and pulses. Motion is eased with a frame-rate
  independent exponential every render frame, so a stepped update becomes a short glide.
- **Anchor:** the box is at a fixed screen position (centre horizontally, a little above the vertical middle),
  not the character's projected position. Settings: "Screen wisp box size (px)" 100 to 400 (default 200), box
  X and Y offsets, "Screen wisp smoothing (ms)" 0 to 300 (default 140, 0 = off).
- Row-icon activation and visibility (map change, hidden, map open, out of game) behave as for the world wisp.

## Wisp 0.11.3: camera-relative smoothing, Game raw default (2026-12-17)

- **Changed:** "Guide wisp position source (test)" now defaults to `GameRaw` (the closest in the operator's
  0.11.2 test). Settings already stored keep their value; only new or unset installs get the new default.
- **Added:** setting "Guide wisp smoothing (ms)", 0 to 100 (steps of 5), default 35, read live every frame. The
  wisp's offset from the camera (wisp - camera position, from the same camera sample that draws the frame) is
  low-pass filtered with a time-based exponential (alpha = 1 - exp(-dt / tau), dt clamped to 0.1 s, so the
  response is the same at 30, 60 or 144 fps) and the wisp is drawn at camera + filtered offset. The camera and
  the player both step on Mumble ticks, so when the camera steps the wisp steps with it in the same frame and
  only relative motion is smoothed. It wraps whichever position source is chosen; 0 bypasses it exactly (the
  0.11.2 look). The filter snaps on the first frame, a source change, a map change or a player jump over 15 m,
  and never trails more than 3 m behind. Pure class `CameraRelativeSmoother`, unit tested.
- **Log:** the "Wisp guide:" line (at most every 30 s) now also gives the smoothing ms.
- **Fixed (docs):** 0.11.2 said Blish averages about 8 Mumble ticks. It averages about 8 frames (one sample per
  Update frame in an 8-of-12 ring buffer), and only when Blish's "smooth character position" is on, so
  BlishSmoothed only differs from GameRaw then. Comments, tooltip and this changelog corrected.
- **Not changed:** Quarry attribution (ArranPell's Quarry, PR #8 lineage).

## Wisp 0.11.2: guide wisp position source, live A/B test (2026-12-17)

- **Added:** a setting, "Guide wisp position source (test)", to switch live (no reload) which position of your
  character the wisp is pinned to: `BlishSmoothed` (default in 0.11.2, the 0.11.1 behaviour: Blish's moving average, about 8 frames, see 0.11.3), `GameRaw` (the game's position exactly as the last tick wrote it) or
  `RawPlusPrediction` (raw, moved forward each frame by the speed seen between the last two ticks, capped at
  0.25 s, speed dropped on a jump over 15 m or a tick gap under 2 ms or over 0.5 s; the `PlayerMotion` class
  from 0.10.1, restored).
- **Why:** the 0.11.1 wisp improved but was still jittery. Hypothesis: Blish's averaged position is out of
  phase with the camera and character, which are not averaged. The raw modes convert the game's position with
  the same axis swap Blish uses (Mumble Y up to Blish Z up). The 0.10.1 raw attempt skipped that swap, so it
  never really ran raw.
- **Log:** the "Wisp guide:" line (at most every 30 s) now names the source and gives the mean and max
  per-frame change of (wisp - raw player position), in world metres and in screen pixels, over the last 5 s.
  Smaller is steadier; compare the modes on the same walk.
- **Diagnostic experiment:** once the steadiest mode is chosen, the others and the setting are removed.
  Not tried: a camera-relative mode and a screen-locked 2D mode (see BACKLOG).

## Wisp 0.11.1: the guide wisp rides rigidly with you (2026-12-17)

- **Changed:** the in-world wisp is pinned to your position each frame, like the markers in other Blish
  modules: 5 m ahead toward the target (along the ground) and 3 m above your feet, plus the gentle bob. On a
  mount it leads 7 m ahead and 4 m up. It has no follower, no prediction and no anchor, so it moves exactly as
  smoothly as your character does. Within 8 m of the target it blends (by distance, no pop) into hovering over
  the target, as in 0.10.x. Its quad is the 0.10.0 size up close and grows a little with distance (about
  0.7 m wide at 5 m).
- **Why:** the follower (0.10.0), the extrapolation (0.10.1) and the 40 m hopping anchor (0.11.0) were all
  tested in game and rejected as jittery or not working well. Other modules (PlayerMarker, DistanceRings)
  draw from `PlayerCharacter.Position` directly with the camera's view and projection, and move smoothly.
- **Removed:** the anchor and hop code (`WispAnchor`) and its tests. The "Wisp guide:" log line stays (mount
  state, lead distance and height, Mumble tick interval stats, at most every 30 s). Not yet confirmed in game.

## Wisp 0.11.0: the guide wisp hops between fixed points (2026-12-17)

- **Changed:** the in-world wisp no longer follows you. It sits at a fixed point in the world, about 40 m
  ahead toward the target and 4 m above your feet (clear of tall characters and mounts), and only bobs, so it
  holds still like a pathing marker. When you get within 10 m of it, or the direction to the target changes
  (new target, you circled round, you went up or down far, you teleported), it hops on to a new point with a
  short eased flight, never twice within a second. Within 40 m of the target it hovers over the target, as before. It grows with distance so
  it stays readable at 40 m. The gentle bob is unchanged.
- **Why:** 0.10.1's per-frame extrapolation did not stop the jitter in game; Mumble delivers your position in
  steps, so anything that follows it inherits them. A fixed point has nothing to jitter.
- **Added:** the log gets "Wisp guide:" lines (anchor distance, hop count and reason, and the Mumble tick
  interval min/mean/max over the last 5 s, at most every 30 s) to show whether any remaining jitter is bound
  by the game's tick rate.
- **Removed:** the position-following code (`WispFollower`, `PlayerMotion`) and its tests. Not yet confirmed in
  game.

## Wisp 0.10.1: a steadier in-world wisp (2026-12-17)

- **Fixed:** the in-world wisp jittered while you moved. Blish updates your position only when the game
  writes a new Mumble tick, and the position it exposes is a moving average that lags the camera. The wisp
  now reads the unsmoothed position every frame, moves it forward by your velocity since the last tick, and is
  drawn with the camera from the same moment, so its motion is continuous at your frame rate. Extrapolation
  stops at 0.25 s after a tick, so a stalled game cannot fling it away. Not yet confirmed in game.
- **Fixed:** tracking an achievement during startup, before the module finished loading, could throw.

## Wisp 0.10.0: an in-world wisp that guides you (2026-12-17)

- **Added:** each Target List row has a small wisp icon. Click it and a blue wisp floats ahead of you in the
  world and leads to that item's nearest remaining objective; it hovers over the spot when you are within 3 m.
  Click another row's icon to switch, the same one to stop. Locked items and objectives with no exact spot
  (areas) have no icon.
- **Added:** a setting, "Wisp guides to nearest tracked objective" (off by default), makes the wisp follow the
  nearest remaining objective across everything you track. A row's icon wins while it is on.
- **Removed:** the NEAREST strip at the top of the Target List (the waypoint-copy icon stays in the title bar),
  and the arrow on Here cards. Arrows stay on tracked items: Target List rows and the Inspector's Next line.
- **Fixed:** the Inspector's Next line no longer leaves a blank gap when direction arrows are off, and its
  arrow lines up with the first line of text.
- Direction code is adapted from Quarry PR #8 by Matsadura (MIT); see the README credits.

## Wisp 0.9.1: smooth direction arrow, arrow in the Inspector and cards, height only when it helps (2026-12-17)

- **Changed:** the direction arrow now turns freely and follows your camera every frame instead of snapping to
  eight directions (the snap looked jittery). Still a dot within 3 m, dimmer for wiki positions.
- **Added:** the arrow also appears beside the Inspector's Next line and on Here cards.
- **Changed:** "8 m up/down" is shown only when you are within 30 m of the objective and at least 5 m above or
  below it, where it helps you find the spot; otherwise only the distance shows.
- **Fixed:** the Nearest strip in the Target List no longer cuts off the distance ("Chicken Scramble · 2");
  a long name is shortened with an ellipsis instead.
- Direction code is adapted from Quarry PR #8 by Matsadura (MIT); see the README credits.

## Wisp 0.9.0: direction arrow in the Target List (2026-12-17)

- **Added:** a small arrow beside the nearest-objective line in the Target List (each row, and the Nearest
  strip) showing which way to go, relative to where your camera looks. It snaps to eight directions, turns
  into a dot within 3 m, and is dimmer when the position comes from the wiki (ground position only). An
  objective that is only an area gets no arrow. A setting, "Show direction arrows", turns it off.
- **Changed:** distance reads the same everywhere (Target List, Nearest strip, Inspector, cards, tooltips):
  "12 m", or "~12 m" when only the ground position is known (it used to say "(ground)" in some places), plus
  "8 m up" or "8 m down" for a marker 5 m or more above or below you.
- **Changed:** the Target List's nearest-objective lines refresh four times a second while you move and every
  two seconds when you stand still (they refreshed every two seconds before).
- Direction code is adapted from Quarry PR #8 by Matsadura (MIT); see the README credits.

## Wisp 0.8.10: lock from the game's art, notification delay label (2026-12-17)

- **Changed:** the lock on cards and the Story tab is now drawn from the game's own art when it loads, and
  falls back to Wisp's own padlock picture if it doesn't.
- **Fixed:** the notification delay setting's label ran into its value box. It is now "Notification delay (sec)".

## Wisp 0.8.9: Story first, Closest to done tab, lock art, notification delay (2026-12-17)

- **Changed:** the tabs are now Story, Here, Closest to done, All achievements, Settings, and the window opens
  on Story. "Closest to done" is the old Anywhere list, moved out of Here into its own tab with the same
  content, locked ones still last. Here now shows this map alone.
- **Changed:** the lock is now a padlock picture drawn to match the game's own, on cards and on the Story tab.
- **Added:** a setting, "Map-change notification delay (seconds)", 0 to 30, default 5. The map-change
  notification waits that long so it doesn't land on top of the game's map-name text; 0 shows it at once. If
  you change map again before it shows, or turn the notification off, it is dropped.

## Wisp 0.8.8: locked achievements move into Here and Anywhere (2026-12-17)

- **Changed:** the Unavailable tab is gone. An achievement you can't start yet now lists at the bottom of
  the Here list and the Anywhere list, under the ones you can, with a lock in place of its icon and the
  reason: "<Expansion> required" when you don't own the expansion, "Prerequisites not met", or the
  achievement's own "To unlock" text.
- Locked ones are not counted in "N achievements close to done", not in the "nearly done" notification, the
  Target List suggestions or "Track these", and carry no route badge. They never take a startable one's
  place in a list of limited length; the header says how many are locked.
- A finished achievement, or one hidden without an account record, is left out as before.

## Wisp 0.8.7: locked achievements show a lock (2026-12-17)

- **Added:** an achievement the game shows with a lock (it needs unlocking first, such as Saving
  Skyscales) now shows one in Wisp too: a small lock beside its name on the Story tab, a lock in place of
  its icon on its card, and "Locked" in the Target List when it has no count. Hover for the game's
  "To unlock" text. A finished achievement is never shown locked.
- Wisp reads this from the achievement's API record (already fetched for counts), so there are no extra
  requests. Until that record is in, the achievement shows as before.

## Wisp 0.8.6: counters show their target (2026-12-16)

- **Added:** an achievement with a count to reach but no list of parts (such as "kill 100") now reads
  "0 / 100" before you have started it, instead of "Not started". The game's panel hides that number. A
  single task still shows nothing.
- **Fixed:** the count was blank until Wisp happened to have the achievement's record. It now asks for it
  when the achievement is shown or tracked, one request for a whole page of them, and the card and the Track
  window update when it arrives.
- **Fixed:** the "nearly done" notification no longer prints "0/1" for a single task.

## Wisp 0.8.5: no status on single tasks (2026-12-16)

- **Changed:** an achievement that is one single task (such as Soft Lander) no longer says "Not started"
  or "0 / 1". Achievements with a count or a list of parts read as before.

## Wisp 0.8.4: achievements spread over story instances (2026-12-16)

- **Added:** on the Story tab, an achievement whose items are found in several story instances (such as
  Investigative Study 3) now shows under each of those instances, with that instance's items and which
  ones you have. It was listed only under "Outside instances" before.

## 2.0.7 — works alongside Pathing 2.0 (2026-12-09)

- **Fixed:** Quarry and Pathing 2.0 or later couldn't run together. Both modules use the TmfLib
  marker-pack library, Blish HUD loads only one copy of it, and Quarry was bringing the older 2.2.5.
  If Quarry loaded first, Pathing failed to start; if Pathing loaded first, Quarry's Enable button did
  nothing ([#7](https://github.com/ArranPell/Quarry/issues/7)). Quarry now uses the same TmfLib
  as Pathing (3.0.0-preview.1). What Quarry reads from your marker packs is unchanged; its pack index
  rebuilds once on the first start after updating.

## 2.0.6 — newer achievements, a Here fix and a lighter icon (2026-09-25)

- **Added:** achievements newer than Quarry's wiki data (22 April 2026) now show up. That's about 730 of
  them, including both newer Visions of Eternity maps, Solitary Throne, the missing Rare Collections and
  a few Explorer and Rift Hunting stragglers. Quarry fetches them from the GW2 API once the categories
  load, so they appear in the All tab, the Inspector and the Target List, and can be tracked. They carry
  the API's text and objectives but no wiki notes, coordinates or images, so their guidance badge reads
  "name only". The Wiki button runs a wiki search for the name.

- **Fixed:** Here showed a multi-map achievement on a map where you'd already finished your part of it.
  An achievement that's in Here only because a marker pack places it on the map now needs something left
  to do on that map. Achievements linked to the map through their category are unchanged.

- **Fixed:** the corner icon was much darker than Blish HUD's other icons
  ([#6](https://github.com/ArranPell/Quarry/issues/6)). It's now light grey, and turns gold on hover.

## 2.0.5 — version bump only (2026-09-23)

- No changes from 2.0.4. The version number moved on so 2.0.4 isn't published twice.

## 2.0.4 — progress fix for accounts with duplicate API entries, and better logs (2026-09-23)

- **Fixed:** on some accounts Quarry showed no progress for any achievement, including completed ones
  ([#5](https://github.com/ArranPell/Quarry/issues/5)). The GW2 API can list the same achievement twice
  for one account (seen for *Raid Mentor: Decima* and *Raid Mentor: Ura*). Quarry failed on the
  duplicate and gave up on every refresh. It now keeps the most-progressed of the two entries.

- **Changed:** logging, so real problems stand out in Blish HUD's error reports:
  - Failures caused by your setup, like a blocked download or a Documents folder Quarry can't write
    to, are now warnings. They were errors. Blish still shows you its own dialog for them.
  - Pathing changing in a way that breaks Hunt mode is now an error. It was a warning.
  - The startup log line now names the achievement data version in use, which helps with bug reports.

## 2.0.3 — manifest fix for the repo downloader (2026-09-21)

- **Fixed:** the module manifest had no `contributors` field, which the official repo downloader requires.
  Without it the download failed. Batch H's Phase 51 had replaced the field with a single-value `author`
  field. `contributors` is back as a one-element array, and the "Authored by" credit is unchanged.

## 2.0.2 — our own data hosting, and Quarry's own mark (2026-09-20)

- **Changed:** the three wiki data files now come from Quarry's own hosting at
  `bhm.blishhud.com/ArranPell.Quarry/` instead of Denrage's module namespace. The files are
  byte-identical mirrors, so existing installs keep their cached copies and download nothing. Quarry no
  longer depends on another module's hosting staying in place. The data is no fresher: it still dates
  from 22 April 2026.

- **Changed:** new artwork. The Blish corner icons, the window emblem and the All tab now use Quarry's
  own reticle mark instead of the icon inherited from Achievement Tracker. If you run both modules, they
  no longer share an icon in the taskbar.

## 2.0.1 — cold-install crash fix (2026-09-15)

- **Fixed:** on a fresh install, opening the Target List crashed Blish HUD with a stack overflow. It
  happened the first time the list ran with an empty tracked set. The cause is a Blish HUD engine bug:
  `Label { WrapText = true, HorizontalAlignment != Left }` recurses without end when drawn, and the
  Target List's "No targets yet" message was such a label. Installs that already had something tracked
  never showed the message, which is how the bug got past testing into 2.0.0.

## 2.0.0 — first public release (2026-09-15)

Quarry began as a fork of Denrage's [Achievement Tracker](https://github.com/Denrage/AchievementTrackerModule)
(MIT) and is now its own module, an achievement hunter. The `1.x` line was the private fork
(`Achievement Tracker+`). `2.0.0` is the first build under the Quarry name and namespace. It installs
alongside Denrage's module instead of replacing it, and starts with an empty tracked set.

### What it does

- **Here.** A short, ranked list of the achievements you can make progress on in your current map, with
  the nearest to done first. Each has a guidance badge: marker-pack objectives, exact wiki coordinates,
  a named area, or the name only. The list is capped at 10 by default (5–15). You can hide or snooze
  what you don't want. An *Anywhere* block lists the closest-to-done achievements across your account,
  and "Target these" fills your free slots from the map's list.
- **The Target List.** The small window you keep open while playing. For each target it shows what's
  left, the nearest remaining objective and its distance, and a waypoint to copy when porting beats
  walking. A three-row Here strip lets you pick a new target without opening the main window, and a
  session line counts what you've completed this session.
- **The Inspector.** One detail pane. It lists the objectives with their completion state, confirmed by
  the API or ticked by you, and shows the wiki's notes and image, the place name and the distance for
  the selected one.
- **Hunt mode** (off by default). Tracking an achievement a marker pack covers turns that pack's routes
  on in the Pathing module. Untracking or finishing it turns off only what Quarry turned on.
- A one-line notification when you enter a map with something for you, a "Done:" toast on completion,
  automatic untracking, and a reload of the tracked set when `persistanceStorage.json` changes on disk.

### Data

- Achievement tables and wiki-derived locations come from Denrage's hosted data files. The wiki subpage
  data used to be a 70 MB download at runtime. It now ships inside the `.bhm` as a 1.2 MB derived file.
- Marker packs in the shared `markers` folder are indexed with TmfLib and cached. Quarry never modifies
  them.

### Compared with Achievement Tracker

Everything above is new. Removed: the per-achievement detail windows, the item detail windows, the
in-app wiki subpage window (wiki links now open your browser), and the `AnyCPU`/`x64` split in the build.
