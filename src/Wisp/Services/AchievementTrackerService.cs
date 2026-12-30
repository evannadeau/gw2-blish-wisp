using Blish_HUD;
using Wisp.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    public class AchievementTrackerService : IAchievementTrackerService
    {
        private readonly List<int> activeAchievements;
        private readonly Logger logger;

        public event Action<int> AchievementTracked;

        public event Action<int> AchievementUntracked;

        public IReadOnlyList<int> ActiveAchievements => this.activeAchievements.AsReadOnly();

        public AchievementTrackerService(Logger logger)
        {
            this.activeAchievements = new List<int>();
            this.logger = logger;
        }

        public void TrackAchievement(int achievement)
        {
            if (this.activeAchievements.Contains(achievement))
            {
                return;
            }

            this.activeAchievements.Add(achievement);

            // PersistenceService.Reload() (Phase 12) can call this from the autosave background
            // thread; the event builds Track-window panels, so marshal it to the main thread.
            GameService.Overlay.QueueMainThreadUpdate(gameTime => this.AchievementTracked?.Invoke(achievement));
        }

        public bool IsBeingTracked(int achievement)
            => this.activeAchievements.Contains(achievement);

        public void RemoveAchievement(int achievement)
        {
            _ = this.activeAchievements.Remove(achievement);
            this.AchievementUntracked?.Invoke(achievement);
        }

        public bool IsReplacing { get; private set; }

        public void Replace(IReadOnlyCollection<int> achievements)
        {
            this.IsReplacing = true;

            try
            {
                TrackedList.Replace(this.activeAchievements, achievements, this.AchievementUntracked, this.AchievementTracked, ex => this.logger.Error(ex, "Exception occured on switching the Target List"));
            }
            finally
            {
                this.IsReplacing = false;
            }
        }

        public void Load(IPersistenceService persistenceService)
        {
            try
            {
                foreach (var item in persistenceService.Get().TrackedAchievements.Distinct())
                {
                    this.activeAchievements.Add(item);
                }
            }
            catch (Exception ex)
            {
                this.logger.Error(ex, "Exception occured on restoring tracked achievements");
            }
        }
    }
}
