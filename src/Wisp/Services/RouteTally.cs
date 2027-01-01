// 0.12.26: what an achievement's marker-pack route still has on one map, for NearestObjectiveService.GetGuidance.
// Untagged pins count only while they are still open (RouteShape.UntaggedLeft, the same rule as the Next line's), so a
// fully cleaned trail stops showing the "~ Route" badge and drops out of Here. Plain types only, so the test project
// can check it without Blish or Gw2Sharp.
using System;
using System.Collections.Generic;
using Wisp.Models.Markers;

namespace Wisp.Services
{
    public static class RouteTally
    {
        public struct Result
        {
            public int RemainingTagged;
            public bool HasRoute;
            public bool HasTrail;
        }

        // bitFinished: the achievement bit is done. untaggedLeft: RouteShape.UntaggedLeft for this map.
        public static Result Count(IEnumerable<AchievementObjective> objectives, int mapId, Func<int, bool> bitFinished, IEnumerable<(RoutePiece Piece, IReadOnlyList<AchievementObjective> Left)> untaggedLeft)
        {
            var result = default(Result);

            foreach (var objective in objectives)
            {
                if (objective.MapId == mapId && objective.Bit >= 0 && !bitFinished(objective.Bit))
                {
                    result.RemainingTagged++;
                }
            }

            foreach (var (piece, _) in untaggedLeft)
            {
                result.HasRoute = true;
                result.HasTrail |= piece.IsTrail;
            }

            return result;
        }
    }
}
