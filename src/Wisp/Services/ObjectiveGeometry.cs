using Wisp.Models;
using Wisp.Models.Markers;
using Microsoft.Xna.Framework;

namespace Wisp.Services
{
    // Phase 17: the only place that knows about the Mumble/pack coordinate swap. A marker's xpos/ypos/zpos are
    // Mumble-space metres (TacO reads the avatar position straight from Mumble Link, no scale); Pathing's
    // own StandardMarker[xpos,ypos,zpos].cs transposes to Vector3(x, z, y) for Blish's Z-up world, and
    // GameService.Gw2Mumble.PlayerCharacter.Position is that same space -- so distance needs no
    // conversion beyond the same transpose.
    public static class ObjectiveGeometry
    {
        // 0.33.2: a trail's points are in world space already. TmfLib swaps y and z when it reads a .trl, and the index keeps what it
        // gets. In a real install 4,252 of 8,186 trail sections come within 10 m of a marker of their own achievement and map read this
        // way, 108 read as a marker is. Until then every trail was led to with its height and its north swapped.
        public static Vector3 ToWorld(AchievementObjective objective)
            => objective.IsTrail
                ? new Vector3(objective.X, objective.Y, objective.Z)
                : new Vector3(objective.X, objective.Z, objective.Y);

        public static Vector2 Ground(AchievementObjective objective)
        {
            var world = ToWorld(objective);
            return new Vector2(world.X, world.Y);
        }

        // A sector centroid is an area, not a point (no arrow); a wiki coordinate has no height; a pack
        // marker is exact.
        public static ObjectivePrecision PrecisionOf(AchievementObjective objective)
            => objective.SectorName != null
                ? ObjectivePrecision.Area
                : objective.HeightUnknown ? ObjectivePrecision.GroundOnly : ObjectivePrecision.Exact;

        // To the line between two points of a trail.
        public static float DistanceMetres(Vector3 player, AchievementObjective from, AchievementObjective to)
        {
            var (a, b) = (ToWorld(from), ToWorld(to));
            var (dx, dy, dz) = (b.X - a.X, b.Y - a.Y, b.Z - a.Z);
            var squared = (dx * dx) + (dy * dy) + (dz * dz);
            var along = squared == 0f ? 0f : (((player.X - a.X) * dx) + ((player.Y - a.Y) * dy) + ((player.Z - a.Z) * dz)) / squared;
            along = System.Math.Max(0f, System.Math.Min(1f, along));
            return Vector3.Distance(player, new Vector3(a.X + (dx * along), a.Y + (dy * along), a.Z + (dz * along)));
        }

        public static float DistanceMetres(Vector3 player, AchievementObjective objective)
        {
            var world = ToWorld(objective);

            // Phase 28: a wiki coordinate has no height, so compare on the ground plane only. Filling in
            // a guessed height would produce a confidently wrong number -- the exact failure Phase 24
            // removed for trails -- and on foot the horizontal distance is the one you care about anyway.
            if (objective.HeightUnknown)
            {
                var dx = player.X - world.X;
                var dy = player.Y - world.Y;
                return (float)System.Math.Sqrt((dx * dx) + (dy * dy));
            }

            return Vector3.Distance(player, world);
        }
    }
}
