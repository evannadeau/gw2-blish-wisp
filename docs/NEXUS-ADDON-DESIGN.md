# Nexus addon design: feeding RTAPI data to Wisp

**Status: superseded (0.17.4, 2026-12-22).** The addon was built and worked in game, but BhudLens already passes RTAPI's live
positions into Blish by replacing `Gw2MumbleService.RawClient`, so Wisp reads them there (`LiveCamera`) and needs no addon
of its own. The reader described below is gone from Wisp; the addon's own repo is kept as a fallback in case that stops
working. What Wisp relies on now: Blish's public `RawClient`. No BhudLens code, and not its private shared-memory format,
which changes with its versions. Without live positions the guide shows the 2D wisp.

The rest is the original design. Sources (checked 2026-12-20) are at the end; **unchecked** means not confirmed.

## Why

Wisp pins the guide wisp to the player using Mumble data, which only updates on the game's tick, so
today it smooths the position and camera (`CameraRelativeSmoother`). RTAPI (Raidcore's real-time API)
publishes `CharacterPosition`, `CharacterFacing`, `CameraPosition`, `CameraFacing` and `CameraFOV`
synced to each presented frame [1]. The catch: an addon gets it only in-process, through Nexus
`DataLink_Get("RTAPI")` [1][2]. A net4.7.2 Blish module runs in Blish's process, so it can't reach it.
Nexus's addon-facing `DataLink_Share` allocates plain heap memory (`ShareResource(..., "", false)`),
not a named file mapping, so there's nothing to open from outside the game either [3].

## Goals and non-goals

Goals: a small C++ Nexus addon that copies a handful of RTAPI fields into a named shared-memory
mapping each frame; Wisp reads it behind a setting that's off by default, and falls back silently to
today's smoothing when the addon or RTAPI isn't there.

Non-goals: no rendering, no input, no keybinds, no UI beyond Nexus's own addon list, no game-memory
reads or writes, no network. No combat or group data. It won't make Blish draw in lockstep with the
game: Blish still runs its own frame loop, so the gain is fresher data, not perfect sync.

Data flow: GW2 presents a frame, RTAPI updates `RealTimeData` [1], our per-frame callback copies a few
fields into the named mapping `Local\WispNexusFeed`, and Wisp's `Update` reads a snapshot.

## Shared-memory layout (version 1, 128 bytes, little-endian, packed, fixed size)

| Offset | Field | Notes |
| --- | --- | --- |
| 0 | `uint32 Magic` | `'WSPF'`; reader rejects anything else |
| 4 | `uint32 Version` | 1; reader rejects unknown versions |
| 8 | `uint32 Size` | 128; reader rejects a mismatch |
| 12 | `uint32 Sequence` | seqlock: odd while writing, even when stable |
| 16 | `uint32 GameProcessId` | lets Wisp check it's the same GW2 Blish is attached to |
| 20 | `uint32 GameBuild` | copied from RTAPI; 0 means stale (RTAPI unloaded [1] or our addon unloading) |
| 24 | `uint64 FrameCount` | +1 per publish |
| 32 | `int64 QpcTimestamp` | `QueryPerformanceCounter` at publish; .NET `Stopwatch.GetTimestamp()` reads the same clock |
| 40 | `float[3] CharacterPosition`, `float[3] CharacterFacing` | as RTAPI gives them |
| 64 | `float[3] CameraPosition`, `float[3] CameraFacing`, `float CameraFOV` | as RTAPI gives them |
| 92 | `uint32 MapId`, `uint32 Flags` | bit 0 `IsActionCamera` |
| 100 | reserved, zeroed | room to append fields without a version bump |

Writer: bump `Sequence` to odd, write the payload, bump to even, with release ordering. Reader: read
`Sequence`, copy the 128 bytes, read `Sequence` again; retry up to 3 times if it changed or was odd,
then treat the frame as missing. A seqlock beats a double buffer here: one writer, tiny payload.
Wisp treats the feed as stale when `GameBuild == 0`, the timestamp is older than 250 ms, the PID
doesn't match, or any float is non-finite. Units and axes: **unchecked**. The header has no unit
comments [2]; I expect Mumble's metres with Y up, so `MumbleSpace.ToWorld` would apply unchanged.

## Wisp-side reader (net4.7.2)

- `FeedLayout` and `FeedSnapshot` (pure): offsets, parse a `byte[128]`, validate magic, version,
  size, finiteness. `SeqlockReader` (pure) runs the retry loop over a tiny `IFeedView` interface.
  All of these get unit tests in `Wisp.Tests`, including torn reads and stale cases.
- `MmfFeedView` (thin, not unit-tested): `MemoryMappedFile.OpenExisting(name, Read)`, a read-only
  view accessor. If the mapping isn't there, retry at most every 2 s; never throw into `Update`.
- New setting "Use Nexus camera feed (experimental)", off by default. When on and the snapshot is
  fresh, the guide uses feed position and camera and skips the smoother; otherwise today's path runs.

With BhudLens on (checked in game 2026-12-22, 0.16.1): BhudLens captures Blish's 3D layer and shifts it to the game's
current camera as if everything in it were fixed in the world. A wisp that moves with the player jitters under that shift,
so while the layer is captured the wisp is painted on the UI layer, which BhudLens doesn't shift (`WispOverlayControl`).
0.17.4 adds the other way as a choice: on the 3D layer, behind the game's interface, drawn at the distance where the shift
comes out nearly right for it (`ShiftDepth`). In game that one still jitters a little.

## Addon lifecycle in Nexus

- Exports `GetAddonDef()` returning `AddonDefinition_t` with `NEXUS_API_VERSION` [2][4]. Flags
  `AF_None`: hot-loading allowed, not volatile, since we never touch game memory.
- `Load`: `CreateFileMappingW` the 128-byte mapping, write the header, `DataLink_Get(DL_RTAPI)`,
  subscribe `EV_ADDON_LOADED`/`EV_ADDON_UNLOADED` and match `RTAPI_SIG` to pick RTAPI up or drop it
  when it loads late or unloads [1], and register one `RT_PreRender` callback that draws nothing.
  Which render slot sits closest to RTAPI's present-time update is **unchecked**.
- Per frame: if the RTAPI pointer is null or its `GameBuild` is 0, publish `GameBuild = 0`; else copy.
- `Unload`: publish `GameBuild = 0`, deregister the callback, unsubscribe, unmap, close the handle.

## Build and release

C++17, CMake, MSVC x64, static runtime. This Linux/WSL box can't produce the DLL, so a GitHub Actions
`windows-latest` job builds it on every push and attaches it to a release on each tag. The operator
downloads the DLL and drops it into `<GW2 folder>\addons` by hand (Nexus's addon path [5]). Code
starts from scratch on the MIT `Nexus.h` [2] and `RTAPI.h` [1] headers only. Nexus's own source is
all rights reserved [6] and was read only to confirm behaviour; BhudLens has no licence, so it's the
idea and nothing else. Private repos bill Windows runner minutes at a multiplier (**unchecked**).

## Repo layout (operator's decision)

Recommendation: a separate repo, e.g. `evannadeau/gw2-wisp-nexus-addon`, private first. Different
language, toolchain and release cadence, and it's an optional extra for Wisp users. The only shared
contract is the layout table above, copied into both repos with a version number.

## ArenaNet's third-party policy

The policy (help.guildwars2.com article 360013625034) says ArenaNet doesn't endorse third-party
programs, you use them at your own risk, and they must not give an unfair advantage. That page
returned 403 to automated fetches, so its exact wording is **unchecked**; RTAPI's README repeats the
"not supported, at your own risk" disclaimer and links the same policy [1]. What this addon does:
reads data that the game and Nexus already expose to addons, republishes it locally on the same
machine, draws nothing, sends nothing. The operator has to accept the account risk before it ships
publicly.

## Test plan

- Unit (Wisp): layout parse, validation, seqlock retries, staleness rules, fallback selection.
- Addon: builds clean on CI; a tiny console tool (built in the same job) dumps the mapping.
- Morning test checklist:
  1. Install RTAPI and our DLL in Nexus; addon shows as loaded in Nexus's list.
  2. Run the dump tool: `FrameCount` climbs, `GameBuild` non-zero, position matches Mumble's.
  3. Turn the Wisp setting on: the wisp holds steady while running and swinging the camera.
  4. Unload RTAPI in Nexus: dump shows `GameBuild` 0 and Wisp drops back to smoothing, no errors.
  5. Remove our addon: Wisp keeps working with the setting on, nothing in Blish's log beyond a debug line.

## Open questions

1. Repo: separate private repo as recommended, or a folder in this one?
2. Addon signature: any random constant, or does Raidcore expect a registered or negative ID?
3. Multiboxing: is one fixed mapping name fine, or should it carry the GW2 PID?
4. Release: private releases only, or public once the policy risk is accepted?
5. Should a later version also carry the cursor position (RTAPI has it [1]) for map-click features?

## Sources

[1] gwdevcommunity/GW2-RealTime-API-Releases @ fca173b, `README.md` and `RTAPI.h` (MIT).
[2] RaidcoreGG/Nexus-API `Nexus.h` (MIT). [4] RaidcoreGG/Nexus-Template-cpp `src/entry.cpp` (MIT).
[3] [5] [6] RaidcoreGG/Nexus: `Nexus/Host/GW2/Addons/API/ApiBuilder.cpp` with `Nexus/Engine/DataLink/DlApi.cpp`;
`Nexus/Engine/Runtime/Paths.cpp`; `LICENSE`.
