using Gw2Sharp.WebApi.V2.Models;
using System.Linq;
using Wisp.Interfaces;

namespace Wisp.Services
{
    // 0.24.0: whether an achievement starts again every day or week. The game's API says so in its flags. Null while its record
    // hasn't been fetched.
    public static class AchievementResets
    {
        public static bool? Resets(this IBitAlignmentService achievements, int achievementId)
            => achievements.TryGetCachedAchievement(achievementId, out var record)
                ? record.Flags?.Any(f => f.Value == AchievementFlag.Daily || f.Value == AchievementFlag.Weekly) ?? false
                : (bool?)null;
    }
}
