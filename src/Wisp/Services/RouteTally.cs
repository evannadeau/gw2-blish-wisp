// 0.12.26: what an achievement's marker-pack route still has on one map, for NearestObjectiveService.GetGuidance.
// Untagged pins count only while they are still open (not dismissed in the Inspector, not gathered in Pathing), so a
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

        // bitFinished: the achievement bit is done. pinDone: the untagged pin is dismissed or gathered; asked only
        // about untagged objectives (Bit < 0) on this map.
        public static Result Count(IEnumerable<AchievementObjective> objectives, int mapId, Func<int, bool> bitFinished, Func<AchievementObjective, bool> pinDone)
        {
            var result = default(Result);

            foreach (var objective in objectives)
            {
                if (objective.MapId != mapId)
                {
                    continue;
                }

                if (objective.Bit < 0)
                {
                    if (pinDone(objective))
                    {
                        continue;
                    }

                    result.HasRoute = true;
                    result.HasTrail |= objective.IsTrail;
                    continue;
                }

                if (!bitFinished(objective.Bit))
                {
                    result.RemainingTagged++;
                }
            }

            return result;
        }
    }
}
