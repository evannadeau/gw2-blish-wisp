using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Wisp.Interfaces;
using Wisp.Models.Markers;

namespace Wisp.Tests.Fakes
{
    // Pathing as HuntService sees it: an inactive map, the known categories, and every TrySetInactive call.
    public class FakePathingBridge : IPathingBridge
    {
        public bool Available { get; set; } = true;

        // While true, TrySetInactive fails (Pathing went away mid-session).
        public bool FailSets { get; set; }

        public HashSet<string> Inactive { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public HashSet<string> Known { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public List<(string Namespace, bool Inactive)> Sets { get; } = new List<(string, bool)>();

        public bool IsAvailable => this.Available;

        public bool TryGetInactive(string categoryNamespace, out bool inactive)
        {
            inactive = this.Inactive.Contains(categoryNamespace);
            return this.Available;
        }

        public bool TrySetInactive(string categoryNamespace, bool inactive)
        {
            if (!this.Available || this.FailSets)
            {
                return false;
            }

            this.Sets.Add((categoryNamespace, inactive));

            if (inactive)
            {
                _ = this.Inactive.Add(categoryNamespace);
            }
            else
            {
                _ = this.Inactive.Remove(categoryNamespace);
            }

            return true;
        }

        public bool TryHasCategory(string categoryNamespace, out bool exists)
        {
            exists = this.Known.Contains(categoryNamespace);
            return this.Available;
        }

        public bool IsOn(string ns) => !this.Inactive.Contains(ns);
    }

    public class FakePackIndex : IMarkerPackIndexService
    {
        private readonly Dictionary<int, AchievementRoute> routes = new Dictionary<int, AchievementRoute>();

        public bool Ready { get; set; } = true;

        public bool HasPacks => this.routes.Count > 0;

        public event Action Changed;

        public void Add(int achievementId, params string[] namespaces)
            => this.routes[achievementId] = new AchievementRoute
            {
                Objectives = namespaces.Select(ns => new AchievementObjective { Namespace = ns }).ToList(),
                Packs = new HashSet<string> { "Test pack" },
            };

        public void RaiseChanged() => this.Changed?.Invoke();

        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

        public bool TryGet(int achievementId, out AchievementRoute route) => this.routes.TryGetValue(achievementId, out route);

        public IReadOnlyCollection<int> AchievementsOnMap(int mapId) => Array.Empty<int>();
    }

    public class FakeTracker : IAchievementTrackerService
    {
        private readonly List<int> active = new List<int>();

        public IReadOnlyList<int> ActiveAchievements => this.active;

        public int FreeSlots => int.MaxValue;

        public event Action<int> AchievementTracked;

        public event Action<int> AchievementUntracked;

        // Restores a tracked id without raising AchievementTracked, like AchievementTrackerService.Load.
        public void Restore(int achievement) => this.active.Add(achievement);

        public void RemoveAchievement(int achievement)
        {
            if (this.active.Remove(achievement))
            {
                this.AchievementUntracked?.Invoke(achievement);
            }
        }

        public bool IsBeingTracked(int achievement) => this.active.Contains(achievement);

        public bool TrackAchievement(int achievement)
        {
            if (this.active.Contains(achievement))
            {
                return false;
            }

            this.active.Add(achievement);
            this.AchievementTracked?.Invoke(achievement);
            return true;
        }
    }

    public class FakeMap : IMapChangedSource
    {
        public event Action Changed;

        public void Change() => this.Changed?.Invoke();
    }
}
