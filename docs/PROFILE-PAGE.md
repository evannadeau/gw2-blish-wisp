# Profile page

The text for Wisp's page on SSRD (`PUBLISHING.md`, first-time setup), approved 2026-12-23 and updated 2027-01-01. On SSRD the pictures are
uploaded with **Add image**, which gives the links used here. They aren't kept in this repo.

## Module Summary

Enjoy the story without missing the good stuff. Wisp follows your progress, finds nearby achievements you haven't finished, and guides you to them.

## Profile Page

Paste everything below the line into the Profile Page field.

---

![The wisp leading a skyscale rider](https://pkgs.blishhud.com/metadata/img/profile/1798845119-bb47bc23ec6deb97.jpg)

## Why Wisp

Guild Wars 2 has years' worth of content packed into it. Coming back to play the story, I wanted the achievements along the way, and I didn't want to replay instances for the ones I'd missed. But turn on every marker in the world, and there's not much mystery left.

So I built Wisp. It gives you hints as you go, for what's nearby and where you are in the story, so you don't miss the good stuff and still get to discover it.

## What it does

- **Story:** follows your character through the story and shows the achievements in each instance, so you get them the first time.
- **Here:** a short list of what you can finish on the map you're on, mastery insights included.
- **Closest to done:** the achievements you've nearly finished, wherever they are.
- **Target List:** keeps your picks on screen, with the direction and distance to the one the wisp is leading you to.
- **The wisp:** pick a target, and a small blue wisp floats ahead and leads you to it.
- **Stuck?** Turn on the points for just that one achievement, or the path too, then hide them again.

![The Story tab, with the achievements in each story instance](https://pkgs.blishhud.com/metadata/img/profile/1798844239-d3229e5174b985fa.jpg)

![One story instance's achievements, sent to the Target List](https://pkgs.blishhud.com/metadata/img/profile/1798844251-6bf465b61ce03149.jpg)

![The Here tab, with what you can finish on this map](https://pkgs.blishhud.com/metadata/img/profile/1798844257-9c233c7697f76607.jpg)

![The Closest to done tab, with nearly finished achievements](https://pkgs.blishhud.com/metadata/img/profile/1798844264-b17806590c41aed4.jpg)

![The wisp leading the way, with the Target List open](https://pkgs.blishhud.com/metadata/img/profile/1798844272-50bd12d6bdc0c265.jpg)

![The wisp, the Inspector, the Target List and one route marker](https://pkgs.blishhud.com/metadata/img/profile/1798844278-0e274d82a380c7f0.jpg)

## A clean map

Marker packs are great, but with everything on, your map gets cluttered. **Hide all** clears it in one click, and your packs stay loaded, so Wisp can still show you one route when you're stuck. **Hide story items** hides only the story markers, and **Restore** puts back what you had on.

## What you need

- **Blish HUD** 1.0.0 or later.
- **An API key** with `account` and `progression`. Add `characters` for the Story tab.
- **Pathing and a marker pack or two.** They're optional, but Wisp's routes come from them, and it's pretty boring without them. I'd start with Lady Elyssa's AP Guides, Tekkit's Guides, and the ReActif Pack.
- **BhudLens** (optional, but highly recommended). It gives you the 3D wisp, which floats in the world ahead of you, and that's the best way to use Wisp. Without it, you get a flat one on your screen. BhudLens is in Blish's module list, and the 3D wisp needs two game addons with it: Nexus and RTAPI. Add gw2-good-render too, and BhudLens can also hide markers behind hills and buildings, so you only see what's really in front of you.

## Usage stats

Wisp asks if you want to share usage stats, and asks again if it wants to send more than you said yes to. They show me what gets used, so I know what to work on. Nothing is counted or sent unless you say yes. It uses a random ID, never your name or account, and you can stop or delete your stats in Settings, under Support. [What's sent and how long it's kept](https://github.com/evannadeau/gw2-blish-wisp/blob/main/docs/USAGE-STATS.md).

## Credits and help

Wisp is built on [Quarry](https://github.com/ArranPell/Quarry) by ArranPell, which grew out of [Achievement Tracker](https://github.com/Denrage/AchievementTrackerModule) by Denrage and Atzie. The direction arrow comes from Matsadura's work on Quarry. Thanks also to the marker pack authors and the Guild Wars 2 Wiki.

Questions? Visit [#help](https://discord.gg/qJdUhdG) in the Blish HUD Discord and mention Wisp. Bugs and ideas can go on [GitHub](https://github.com/evannadeau/gw2-blish-wisp/issues/new/choose).

You can also send a problem report from Wisp itself, in Settings, under Support.
