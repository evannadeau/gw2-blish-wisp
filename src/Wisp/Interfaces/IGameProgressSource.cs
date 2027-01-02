using System;

namespace Wisp.Interfaces
{
    // 1.1.0: the piece of IAchievementService that AchievementBadges needs, split out so the test project can link it without Gw2Sharp (as
    // IMapChangedSource).
    public interface IGameProgressSource
    {
        // The progress changed: an answer from the API, a manual tick, saved progress at the start, or none any more because another
        // account logged in.
        event Action PlayerAchievementsLoaded;

        // The game says it's done. Unlike HasFinishedAchievement, steps ticked by hand don't count: they don't give the rewards.
        bool IsDoneInGame(int achievementId);
    }
}
