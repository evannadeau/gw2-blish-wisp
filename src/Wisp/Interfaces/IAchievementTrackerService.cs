using System;
using System.Collections.Generic;

namespace Wisp.Interfaces
{
    public interface IAchievementTrackerService
    {
        IReadOnlyList<int> ActiveAchievements { get; }

        // Phase 32: how many further TrackAchievement calls will succeed -- int.MaxValue when the
        // 15-cap setting is off.
        int FreeSlots { get; }

        event Action<int> AchievementTracked;

        event Action<int> AchievementUntracked;

        void RemoveAchievement(int achievement);

        bool IsBeingTracked(int achievement);
        
        bool TrackAchievement(int achievement);

        // 0.21.0: makes this the whole list, raising AchievementUntracked and AchievementTracked for what differs, right
        // away. Main thread only.
        void Replace(IReadOnlyCollection<int> achievements);

        // True while Replace raises its events: the player didn't track anything themselves.
        bool IsReplacing { get; }
    }
}
