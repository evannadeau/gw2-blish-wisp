# Wisp

Enjoy the story without missing the good stuff. Wisp follows your progress, finds nearby achievements you haven't finished, and guides you to them.

## Requirements

- [Blish HUD](https://blishhud.com/) 1.0.0 or later.
- An API key with `account` and `progression`, plus `characters` for the Story tab.
- Optional, but highly recommended: the [Pathing](https://blishhud.com/modules/?module=bh.community.pathing) module and marker packs. Wisp is designed to work with them, and it's pretty boring without them.
- Optional, but highly recommended: [BhudLens](https://github.com/Obi-Wan-Cantobi/BhudLens). It gives you the 3D wisp, which floats in the world ahead of you, and that's the best way to use Wisp. Without it, you get a flat one on your screen. BhudLens is in Blish's module list, and the 3D wisp needs two game addons with it: Nexus and RTAPI. Add gw2-good-render too, and BhudLens can also hide markers behind hills and buildings, so you only see what's really in front of you.

## Install

In Blish HUD, open Manage Modules, find Wisp in the module repository and enable it.

## Recommended marker packs

Optional, but highly recommended. Wisp's routes come from your installed marker packs, and these three cover the most achievements together:

| Pack | Achievements with a route | What it adds in this order |
| --- | --- | --- |
| Lady Elyssa's AP Guides | 906 | 906 |
| Tekkit's Guides | 898 | 497 more |
| ReActif Pack | 806 | 347 more |

## Help

Questions, or no GitHub account? Visit the [#help](https://discord.gg/qJdUhdG) channel in the Blish HUD Discord and mention Wisp. Bugs and ideas can also go in [Issues](https://github.com/evannadeau/gw2-blish-wisp/issues/new/choose), and you can send a problem report from Wisp itself, in Settings, under Support.

## Usage stats

Wisp asks if you want to share usage stats, and asks again if it wants to send more than you said yes to. They show me what gets used, so I know what to work on. Nothing is counted or sent unless you say yes. It uses a random ID, never your name or account, and you can stop or delete your stats in Settings, under Support. [What's sent, how long it's kept and how to delete it](docs/USAGE-STATS.md).

## Credits

Wisp is built on [Quarry](https://github.com/ArranPell/Quarry) by ArranPell, which grew out of [Achievement Tracker](https://github.com/Denrage/AchievementTrackerModule) by Denrage and Atzie. The direction arrow is adapted from Matsadura's [Quarry PR #8](https://github.com/ArranPell/Quarry/pull/8). Thanks also to the marker pack authors and the Guild Wars 2 Wiki.

## History

Wisp started in December 2026 as a fork of Quarry 2.0.7, renamed and developed on its own since. The Quarry releases (2.0.0 to 2.0.7) are kept in [`CHANGELOG.md`](CHANGELOG.md) as history; Wisp's own versions follow after them, and 1.0.0 is the first full release.

## Licence

MIT, see [`LICENSE`](LICENSE).

Wisp's downloaded data ([gw2-blish-wisp-data](https://github.com/evannadeau/gw2-blish-wisp-data)) includes Guild Wars 2 Wiki content: contributor text is under the [GNU FDL 1.3](http://www.gnu.org/copyleft/fdl.html), and game content such as achievement names and descriptions belongs to ArenaNet and NCSoft. Wisp isn't affiliated with ArenaNet or NCSoft. Guild Wars 2 is a trademark of NCSoft.
