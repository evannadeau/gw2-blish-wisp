using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Interfaces;

namespace Wisp.Services
{
    public readonly struct StoryTrackResult
    {
        public StoryTrackResult(int tracked, int leftOut)
        {
            this.Tracked = tracked;
            this.LeftOut = leftOut;
        }

        public int Tracked { get; }

        // Unfinished achievements that didn't fit under the Target List's cap.
        public int LeftOut { get; }
    }

    // 0.5.0: the Story tab's "Track unfinished". Free of Blish types so it can be exercised outside Blish.
    public static class StoryTracking
    {
        // Tracks in the given order until the tracker refuses one (the 15 cap). Never untracks.
        public static StoryTrackResult TrackUnfinished(IEnumerable<int> achievementIds, Func<int, bool> isUnfinished, IAchievementTrackerService tracker)
        {
            var wanted = achievementIds.Distinct().Where(id => !tracker.IsBeingTracked(id) && isUnfinished(id)).ToList();
            var tracked = 0;
            while (tracked < wanted.Count && tracker.FreeSlots > 0 && tracker.TrackAchievement(wanted[tracked]))
            {
                tracked++;
            }

            return new StoryTrackResult(tracked, wanted.Count - tracked);
        }

        public static string Describe(StoryTrackResult result)
        {
            if (result.LeftOut > 0)
            {
                return $"Tracked {result.Tracked} · Target list full, {result.LeftOut} not tracked";
            }

            if (result.Tracked == 0)
            {
                return "Nothing to track: each one is done or already tracked";
            }

            return result.Tracked == 1 ? "Tracked 1 achievement" : $"Tracked {result.Tracked} achievements";
        }
    }
}
