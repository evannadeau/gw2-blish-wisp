# Direction guidance: design

> 0.9.1 note: the "8-way snap" decision below was reversed on the operator's feedback; the arrow now rotates freely like #8's, and `Octant` was removed.

Status: proposal for the operator's review. No product code in this PR.
Source: [Quarry PR #8](https://github.com/ArranPell/Quarry/pull/8) by Matsadura (open, unmerged, MIT).
Backlog item this answers: "Bearing arrow: the risk is vector precision" (docs/BACKLOG.md).

## Goal

Show which way the nearest remaining objective is, relative to where the player is looking, next to the
distance Wisp already shows. First in the Target List rows and its Nearest strip; the Inspector's Next line
and the Here cards if cheap. A later in-world floating "Wisp guide" must reuse the same direction code, so
the math lives in one pure function and nothing about it is tied to a control.

Non-goals: the rest of #8 (resizable windows, auto-fit height, the settings write path, wiki image cache,
API-category cache, marker-pack index and lookup performance work, the Here strip rewrite, the step-number
dedupe). Also not now: "Guide me" focus, the on-screen ScreenGuide, the three keybinds, the arrival tick.
They are a second slice once the arrow is trusted (see Approaches).

Anti-goals: no arrow that looks precise when the data is not (a confident wrong direction is worse than
none); no new per-frame allocation; no extra network or API traffic; no change to which objective is
"nearest" or to bit alignment.

## What we take from #8, and what we leave

Take, adapted:

- `ObjectiveGeometry.ScreenBearing(facing, toTarget)`, the signed-angle formula (cross and dot of two
  ground vectors, negated for screen rotation). It is six lines; we move it into the new pure type below.
- The `RemainingObjective.Position` idea and the `HeightHint` text ("N m up/down" at 5 m or more, none for
  ground-only). `GroundDistanceOnly` already exists in Wisp and drives the "~".
- `BearingArrow` (a small control that draws the arrow each frame from Mumble) and its "closer than 3 m
  draw a dot" rule.
- The refresh cadence: 4 Hz while moving (position moved more than 0.5 m), every 2 s when still.

Leave for now: `GuidanceService`, `GuideTarget`, `ScreenGuide`, `ScreenArrowMode`, the keybinds, the
`RemainingOnMap` one-second cache (add only if profiling shows `GetRemaining` is hot at 4 Hz), the
`NearestWaypoint` squared-distance rewrite, and the `AchievementCard` / `HereStrip` restructuring.

Differences from #8 on purpose: #8's arrow rotates freely; Wisp's backlog wants eight snapped directions
at 14 px, because a free arrow reads as jitter. Snapping is a display choice in `BearingArrow`; the shared
function returns the exact angle. #8 reads `PlayerCamera.Forward`; the backlog assumed
`PlayerCharacter.Forward`. Camera facing is right for "relative to where you look", and is what #8 tested in
game. Needs an in-game check (below).

## Mapping onto Wisp

| New or changed | Role |
| --- | --- |
| `Services/DirectionMath.cs` (new, pure) | The shared API, see next section. Takes plain floats, no Blish types. |
| `Models/RemainingObjective.cs` | Add `Position` (Vector3, Blish world space) and `Precision`. |
| `Services/NearestObjectiveService.cs` | Fill both in the two places it builds a `RemainingObjective` (untagged pool and per bit), from `ObjectiveGeometry.ToWorld`. |
| `Services/ObjectiveGeometry.cs` | Unchanged except a `PrecisionOf(AchievementObjective)` helper. |
| `UserInterface/Controls/BearingArrow.cs` (new) | Draws the arrow; reads Mumble position and camera each frame; no allocation in `Paint`. |
| `UserInterface/Windows/AchievementTrackWindow.cs` | Row arrow and Nearest-strip arrow; text gets "~" and height hint; refresh cadence per above. |
| `InspectorWindow.cs`, `AchievementCard.cs` | Same text helper and an arrow; second step. |
| `INearestObjectiveService` | No signature change. |

A shared text helper (`DistanceText.Format(objective, player)`) replaces the four places that format
distance by hand today (Target List row, Nearest strip, Inspector Next line, card), which currently disagree
("~12 m", "12 m (ground)").

## RemainingObjective position

`Position` is where the objective is in Mumble/Blish world space, the same space as
`PlayerCharacter.Position`. `Precision` is an enum, not a bool, so the arrow can decide what to draw:

- `Exact`: pack-sourced, native Mumble space, height known. Arrow and "N m up/down".
- `GroundOnly`: wiki coordinate, `HeightUnknown`. Arrow yes, "~", no height text; Z is not read.
- `Area`: sector centroid (`AreaHint` set). The objective is an area, so no arrow; text says "in <sector>".

Nothing else about the object changes, so ordering, row-to-bit mapping and the tooltip text stay as is.

## Precision plan

The backlog says `TryContinentToWorld` accuracy is unmeasured. That is partly out of date: the code comment
in `CurrentMapService` records converting API points of interest on four maps (Skywatch Archipelago,
Amnytas, Echovald Wilds, Seitung Province) and landing 0.01 to 0.15 m from pack markers on the same POIs.
So the transform is good. The weak link is the source data, not the math: wiki coordinates are hand
entered and some rows are only a sector centroid.

Plan, in order:

1. Pure test of the transform: feed `TryContinentToWorld` the POIs from a cached API map and compare with
   a pack's marker for the same POI (the earlier check, made repeatable as a debug command or a throwaway
   log line, not shipped).
2. Wiki versus pack: for achievements that have both a pack objective and a wiki row for the same bit,
   log the distance between the two positions. That number is the real error bar for `GroundOnly`.
3. In game: stand on a known objective, log Mumble position against the objective position, and check the
   arrow while turning in place (camera convention, mirrored axes). A tester walks a fixed square and
   confirms the eight octants.
4. Set a threshold from step 2. If wiki error is typically under about 10 m, `GroundOnly` keeps its
   arrow; objectives whose pack/wiki gap exceeds the threshold get `Area` treatment.

Until step 4, `GroundOnly` shows the arrow dimmed and "~" in the text.

## Shared bearing API

```csharp
public static class DirectionMath
{
    public static Bearing Compute(float playerX, float playerY, float playerZ,
                                  float facingX, float facingY,
                                  float targetX, float targetY, float targetZ,
                                  bool heightKnown);
}

public readonly struct Bearing
{
    public float RelativeRadians;  // 0 = ahead, positive = turn right (clockwise on screen)
    public float CompassRadians;   // 0 = north, clockwise; for a world-fixed or compass display
    public float GroundMetres;
    public float DistanceMetres;   // 3-D when heightKnown, else ground
    public float? HeightDelta;     // target Z minus player Z; null when not known
    public bool Arrived;           // ground distance under 3 m, or facing too short to trust
}
```

Pure, static, no Blish or MonoGame types, so a test project can compile just this file. The in-world wisp
calls the same `Compute` each frame with Mumble values; the UI arrow and the in-world wisp can never
disagree on convention. `BearingArrow` owns the 8-way snap (a second small pure function,
`Octant(relativeRadians)`, also tested).

## Performance

The arrow is drawn each frame from `Compute` on cached numbers: a few floats, no allocation, no service
call, so it follows camera turns smoothly without waiting for the refresh. The text and nearest-objective
lookup refresh at 4 Hz while the player moves over 0.5 m between ticks, 2 s otherwise (today the Target List
refreshes every 2 s). `GetRemaining` allocates a dictionary and lists per call; at 4 Hz times the tracked
count that is acceptable, and the cache from #8 is the fallback if measured otherwise. Mumble reads are
done once per tick, not per row.

## Settings

One: "Show direction arrows" (default on), in Settings. No keybinds in this slice. The later in-world wisp
gets its own settings.

## Test plan

The repo has no test project and no CI workflow. Propose `src/Wisp.Tests` (xUnit, net472, as Quarry's
`Quarry.Tests` does), compiling only `DirectionMath.cs` by link, so it needs no Blish reference and runs
with `dotnet test` on any machine. Cases: the three #8 cases (ahead, left, right), behind, all eight
octants including boundaries, ground-only (no height), arrived and zero-length facing, height delta sign.
Not tested: anything touching Mumble, Controls or services; those are checked in game (precision steps 1
to 3 above) and noted in the PR. Cost: one csproj and one solution entry; the alternative (no tests)
leaves the one part that can silently mirror north for south with no guard.

## Approaches

A. Arrow only, Target List first (recommended). `DirectionMath`, `Position` and `Precision`, `BearingArrow`,
text helper, test project. Smallest change, answers the backlog item, provides the API for the in-world
wisp. Inspector and cards follow as small PRs.

B. A plus #8's guidance layer (`GuidanceService`, "Guide me", `ScreenGuide`, keybinds). A second
coordinating service and a new settings area before anyone has seen the arrow work; and it overlaps with
the planned in-world wisp, which would replace `ScreenGuide`.

C. Take #8's code largely verbatim. Fastest to get something on screen, but drags in the free-rotating
arrow the backlog rejected and Quarry-shaped plumbing (cache, `GuidanceService` timing) that Wisp's
Target List does not need, and widens the credit and review surface.

## Licence and credit

Quarry is MIT (checked: `gh api repos/ArranPell/Quarry/license`). Wisp's LICENSE already carries Quarry's
copyright line (ArranPell) and Denrage's, which satisfies MIT for what we have taken so far. Required for
this port: keep that notice; put a header comment in each adapted file ("Adapted from Quarry PR #8 by
Matsadura, MIT, https://github.com/ArranPell/Quarry/pull/8"); add a line to the README Credits section
naming Matsadura for the direction arrow design. `DirectionMath` is a fresh implementation of a standard
signed-angle formula, but we still credit it. Caveat: #8 is unmerged, and Quarry's LICENSE does not list
Matsadura, so whether ArranPell's notice covers their contribution is unclear; the cautious route is a
`Copyright (c) 2026 Matsadura (Quarry PR #8)` line in LICENSE too.

## Open questions for the operator

1. Approach A, B or C?
2. Should an `Area` (sector centroid) objective show no arrow (recommended) or an arrow to the centroid?
3. Camera facing (recommended, as #8) or the avatar's facing?
4. A Matsadura line in LICENSE as well as README, or file headers and README only?
5. Add the test project (recommended), accepting a new csproj and no CI to run it?
6. Is the wiki-versus-pack error threshold (about 10 m) acceptable, or do you want it stricter?
