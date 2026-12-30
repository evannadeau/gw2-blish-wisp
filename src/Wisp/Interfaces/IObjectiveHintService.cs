using Wisp.Models;
using Wisp.WikiData.Achievement;
using System;
using System.Collections.Generic;

namespace Wisp.Interfaces
{
    // 0.7.0: what to say about an achievement with nothing to point at on this map.
    public interface IObjectiveHintService
    {
        // Works out which achievements are parents now, off the main thread, instead of in the first answer that needs it.
        void Warm();

        // The child achievements when this is a parent achievement, unfinished first; otherwise null.
        MetaInfo Meta(AchievementTableEntry achievement);

        // The same children by id, in the parent's own order; null when it isn't a parent. Fetches nothing,
        // so it is cheap enough to ask about a whole list.
        IReadOnlyList<int> ChildIdsOf(int achievementId);

        // Raised (off the main thread) once the parents' API records are in: which ones count may change.
        event Action ParentsLoaded;

        // bit narrows the answer to one step (the Inspector's objective view).
        ObjectiveHint Describe(AchievementTableEntry achievement, int mapId, int? bit = null);

        // 0.8.2: "Go to <instance>" for a story instance's achievement, unless this map is that instance.
        string InstanceHint(int achievementId, int mapId);
    }
}
