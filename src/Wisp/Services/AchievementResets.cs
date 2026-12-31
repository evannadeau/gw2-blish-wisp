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

        // 0.27.0: which reset (GameReset), for the saved progress. Null when it doesn't reset or its record isn't in. One with both flags
        // counts as daily.
        public static string ResetName(this IBitAlignmentService achievements, int achievementId)
            => !achievements.TryGetCachedAchievement(achievementId, out var record) || record.Flags is null ? null
                : record.Flags.Any(f => f.Value == AchievementFlag.Daily) ? GameReset.Daily
                : record.Flags.Any(f => f.Value == AchievementFlag.Weekly) ? GameReset.Weekly
                : null;
    }
}
