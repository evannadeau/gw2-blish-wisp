using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Interfaces;

namespace Wisp.Services
{
    // 0.5.0: the Story tab's "Track unfinished". Free of Blish types so it can be exercised outside Blish.
    public static class StoryTracking
    {
        // Tracks them in the given order and says how many that were. Never untracks.
        public static int TrackUnfinished(IEnumerable<int> achievementIds, Func<int, bool> isUnfinished, IAchievementTrackerService tracker)
        {
            var wanted = achievementIds.Distinct().Where(id => !tracker.IsBeingTracked(id) && isUnfinished(id)).ToList();

            foreach (var id in wanted)
            {
                tracker.TrackAchievement(id);
            }

            return wanted.Count;
        }

        public static string Describe(int tracked)
        {
            if (tracked == 0)
            {
                return "Nothing to track: each one is done or already tracked";
            }

            return tracked == 1 ? "Tracked 1 achievement" : $"Tracked {tracked} achievements";
        }
    }
}
