# Wisp

A [Blish HUD](https://blishhud.com/) module for Guild Wars 2 that shows which achievements you can finish where you are, and in the story you're playing.

## What it does

- **Here:** a short list of achievements you can progress on the current map, closest to done first.
- **Story:** your character's story quests with the achievements that go with them, ready to track.
- **Target List:** a small window showing what's left on each tracked achievement, the nearest objective with an arrow pointing the way, and a waypoint when porting beats walking. Click the small wisp on a row and a blue wisp floats in the world 5 m ahead of you and a little above, leading to that item's nearest objective (click again to stop). A setting, "Wisp guides to nearest tracked objective" (off by default), makes it follow the nearest objective across everything you track. The in-world wisp follows Blish's own character position with a fixed 35 ms camera-relative smoothing (the 0.11.x test settings for these were removed in 0.12.3).
- **Inspector:** objectives, completion state, wiki notes, image and location for one achievement.
- **Opening them:** right-click the Wisp corner icon for Open Wisp, Target List and Inspector, or use the two buttons in the Wisp window's title bar (the eye is the Target List, the "i" the Inspector). The Inspector reopens on the achievement shown last.
- **Hunt mode** (off by default): turns on a marker pack's routes in the Pathing module for what you're tracking.

The window has tabs for Story (the default), Here, Closest to done, All achievements and Settings (one tab with a menu on the left, like Blish's own Settings window: the guide wisp, the Target List, the Inspector, general options, and Hunt and Esc). Achievements you cannot start yet (an expansion you do not own, unmet prerequisites, or one that needs unlocking) show a lock and the reason at the bottom of the Here and Closest to done lists. Wisp is English only.

## Requirements

- Blish HUD 0.5.2 or later.
- An API key in Blish HUD with `account` and `progression`, plus `characters` for the Story tab.
- Optional: the [Pathing](https://blishhud.com/modules/?module=bh.community.pathing) module and marker packs, for better guidance.

## Recommended marker packs

Wisp's routes come from the marker packs you have installed. In a comparison in December 2026, these three together gave routes for 1,750 achievements:

| Pack | Achievements with a route | What it adds in this order |
| --- | --- | --- |
| Lady Elyssa's AP Guides | 906 | 906 |
| Tekkit's Guides | 898 | 497 more |
| ReActif Pack | 806 | 347 more |

Install all three if you can. The Pathing module can download marker packs in game.

## Install

In Blish HUD, open Manage Modules, find Wisp in the module repository and enable it.

Wisp keeps tracked achievements, window positions (the Target List, Inspector and Wisp window are remembered as fractions of the screen) and downloaded data in `addons\blishhud\wisp\`. It reads marker packs from `addons\blishhud\markers\` and never changes them.

## Credits and licence

Wisp is built on [Quarry](https://github.com/ArranPell/Quarry) by ArranPell, which grew out of [Achievement Tracker](https://github.com/Denrage/AchievementTrackerModule) by Denrage and Atzie. The direction arrow is adapted from the design in [Quarry PR #8](https://github.com/ArranPell/Quarry/pull/8) by Matsadura. Thanks also to the marker pack authors and the Guild Wars 2 Wiki.

MIT, see [`LICENSE`](LICENSE).

The data files Wisp downloads from [gw2-blish-wisp-data](https://github.com/evannadeau/gw2-blish-wisp-data) include Guild Wars 2 Wiki content. Contributor text is under the [GNU Free Documentation License 1.3](http://www.gnu.org/copyleft/fdl.html); game content it reproduces, such as achievement names and descriptions, belongs to ArenaNet and NCSoft.

Wisp is not affiliated with ArenaNet or NCSoft. Guild Wars 2 is a trademark of NCSoft.
