# Profile page (draft)

The text for Wisp's Profile Page on SSRD (`PUBLISHING.md`, first-time setup). Only sections marked approved are final.

## Module Summary (approved 2026-12-22)

Enjoy the story without missing the good stuff. Wisp follows your progress, finds the achievements you haven't finished nearby, and guides you to them.

## Why Wisp (approved 2026-12-22)

Guild Wars 2 has years of things to do packed into it. Coming back and playing the story, I wanted the achievements along the way, and I didn't want to replay instances for the ones I'd missed. But turn on every marker in the world and there's not much mystery left.

So I built Wisp. It gives you hints as you go, for what's nearby and where you are in the story, so you don't miss the good stuff and still get to discover it.

## What it does (approved 2026-12-22)

- **Story:** follows your character through the story and shows the achievements in each instance, so you get them the first time.
- **Here:** a short list of what you can finish on the map you're on, mastery insights included.
- **Closest to done:** the achievements you've nearly finished, wherever they are.
- **Target List:** keeps your picks on screen, with the direction and distance to each.
- **The wisp:** pick a target, and a small blue wisp floats ahead and leads you to it.
- **Stuck?** Show the route for just that one achievement, then hide it again.

Screenshots (`docs/images/`): `story.png`, `here.png`, `closest-to-done.png`, `target-list.png`. All four show the old wisp icon and need retaking with 0.19.4
or later, plus one of the wisp in game.

## A clean map (approved 2026-12-22)

Marker packs are great, but with everything switched on, there's a lot on your map. **Hide all** clears it in one click, and your packs stay loaded, so Wisp can still show you one route when you're stuck. **Hide story items** hides only the story markers, and **Restore** puts back what you had on.

## What you need (approved 2026-12-22, except the last sentence)

- **Blish HUD** 1.0.0 or later.
- **An API key** with `account` and `progression`. Add `characters` for the Story tab.
- **Pathing and a marker pack or two.** They're optional, but Wisp's routes come from them, and it's pretty boring without. I'd start with Lady Elyssa's AP Guides, Tekkit's Guides and the ReActif Pack.
- **BhudLens** (optional). It hides markers behind hills and buildings, so you only see what's really in front of you. It's in Blish's module list, and it needs two game addons, Nexus and gw2-good-render. Add RTAPI too, so markers keep up with your camera. With RTAPI you also get the 3D wisp, which floats in the world ahead of you; without it, you get a flat one on your screen.

## Credits and help (approved 2026-12-22)

Wisp is built on [Quarry](https://github.com/ArranPell/Quarry) by ArranPell, which grew out of [Achievement Tracker](https://github.com/Denrage/AchievementTrackerModule) by Denrage and Atzie. The direction arrow comes from Matsadura's work on Quarry. Thanks also to the marker pack authors and the Guild Wars 2 Wiki.

Questions? Visit [#help](https://discord.gg/qJdUhdG) in the Blish HUD Discord and mention Wisp. Bugs and ideas can go on [GitHub](https://github.com/evannadeau/gw2-blish-wisp/issues/new/choose).
