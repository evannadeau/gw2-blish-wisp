using Wisp.Models;
using Wisp.WikiData.Achievement;

namespace Wisp.Interfaces
{
    // 0.7.0: what to say about an achievement with nothing to point at on this map.
    public interface IObjectiveHintService
    {
        // The child achievements when this is a parent achievement, unfinished first; otherwise null.
        MetaInfo Meta(AchievementTableEntry achievement);

        // bit narrows the answer to one step (the Inspector's objective view).
        ObjectiveHint Describe(AchievementTableEntry achievement, int mapId, int? bit = null);
    }
}
