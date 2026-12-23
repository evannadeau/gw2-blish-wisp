# Release notes for 0.20, the first prerelease (approved 2026-12-23, except the **Stuck?** line)

Blish posts these in its Discord and on blishhud.com (`PUBLISHING.md`, "What players see in Discord").

Wisp helps you get the most out of the Guild Wars 2 story. It follows your progress, finds nearby achievements you haven't finished, and guides you to them. This is a prerelease. I've been the only tester so far, so if something's off, please tell me.

- **Story** shows the achievements in each story instance, so you get them the first time through.
- **Here** lists what you can finish on the map you're on, mastery insights included.
- **Closest to done** lists the achievements you've nearly finished.
- **Target List** keeps your picks on screen, with the direction and distance to the one the wisp is leading you to.
- **The wisp:** pick a target, and a small blue wisp floats ahead and leads you to it.
- **Stuck?** Tracking an achievement shows its points in the world. Turn on its path too when you need more help.

**What you need:** an API key with `account` and `progression`, plus `characters` for the Story tab. Pathing and a marker pack or two are optional, but Wisp's routes come from them. BhudLens is optional too, but I highly recommend it, along with the RTAPI addon: together they give you the 3D wisp, and that's the best way to use Wisp.

Wisp is built on [Quarry](https://github.com/ArranPell/Quarry) by ArranPell, which grew out of [Achievement Tracker](https://github.com/Denrage/AchievementTrackerModule) by Denrage and Atzie. Thank you!

Questions? Mention Wisp in #help. Bugs and ideas can go on [GitHub](https://github.com/evannadeau/gw2-blish-wisp/issues/new/choose).
