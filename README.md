# Wisp

A [Blish HUD](https://blishhud.com/) module for Guild Wars 2 that shows which achievements you can finish where you are, and in the story you're playing.

## What it does

- **Here:** a short list of achievements you can progress on the current map, closest to done first.
- **Story:** your character's story quests with the achievements that go with them, ready to track.
- **Target List:** a small window showing what's left on each tracked achievement, the nearest objective and a waypoint when porting beats walking.
- **Inspector:** objectives, completion state, wiki notes, image and location for one achievement.
- **Hunt mode** (off by default): turns on a marker pack's routes in the Pathing module for what you're tracking.

The window also has tabs for all achievements, ones unavailable without an expansion, and settings. Wisp is English only.

## Requirements

- Blish HUD 0.5.2 or later.
- An API key in Blish HUD with `account` and `progression`, plus `characters` for the Story tab.
- Optional: the [Pathing](https://blishhud.com/modules/?module=bh.community.pathing) module and marker packs, for better guidance.

## Install

Copy `Wisp.bhm` into `Documents\Guild Wars 2\addons\blishhud\modules\` and enable it under Manage Modules.

Wisp keeps tracked achievements, window positions and downloaded data in `addons\blishhud\wisp\`. It reads marker packs from `addons\blishhud\markers\` and never changes them.

## Building

Needs Visual Studio 2022 or Build Tools, the .NET Framework 4.7.2 targeting pack and the .NET 8 SDK.

```
dotnet build src/Wisp/Wisp.csproj -c Debug
```

The output is `src\Wisp\bin\Debug\net4.7.2\Wisp.bhm`. To run it without installing:

```
& "<Blish HUD install>\Blish HUD.exe" --debug --module "<repo>\src\Wisp\bin\Debug\net4.7.2\Wisp.bhm"
```

Plans and design notes are in `docs/`.

## Credits and licence

Wisp is built on [Quarry](https://github.com/ArranPell/Quarry) by ArranPell, which grew out of [Achievement Tracker](https://github.com/Denrage/AchievementTrackerModule) by Denrage and Atzie. Thanks also to the marker pack authors and the Guild Wars 2 Wiki.

MIT, see [`LICENSE`](LICENSE).

The data files Wisp downloads from [gw2-blish-wisp-data](https://github.com/evannadeau/gw2-blish-wisp-data) include Guild Wars 2 Wiki content. Contributor text is under the [GNU Free Documentation License 1.3](http://www.gnu.org/copyleft/fdl.html); game content it reproduces, such as achievement names and descriptions, belongs to ArenaNet and NCSoft.

Wisp is not affiliated with ArenaNet or NCSoft. Guild Wars 2 is a trademark of NCSoft.
