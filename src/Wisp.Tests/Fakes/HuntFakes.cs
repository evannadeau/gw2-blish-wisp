using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Models.Markers;
using Wisp.Services;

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

        // 0.35.0: packs (the first part of a category's name) that aren't loaded: Pathing doesn't know their categories.
        public HashSet<string> Unloaded { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public List<(string Namespace, bool Inactive)> Sets { get; } = new List<(string, bool)>();

        public bool IsAvailable => this.Available;

        // 0.13.0: Pathing's category tree for the hide buttons, in pre-order: (namespace, display name, achievement id).
        // RawInactive comes from Inactive when the tree is read.
        public List<(string Namespace, string Name, int AchievementId)> Tree { get; } = new List<(string, string, int)>();

        // False while Pathing is still loading its packs.
        public bool TreeReady { get; set; } = true;

        // When set, TryGetInactive reads this instead of Inactive: Pathing's evaluated view, which lags a burst of
        // writes by up to 100 ms. TryGetRawInactive always reads Inactive.
        public HashSet<string> StaleEvaluated { get; set; }

        public bool IsLoading { get; set; }

        public int? ChangeVersion => this.Sets.Count;

        // While set, a hide, restore or profile pass doesn't finish until RunPass.
        public bool HoldPasses { get; set; }

        private readonly Queue<ChunkedPass> passes = new Queue<ChunkedPass>();

        public int PassesWaiting => this.passes.Count;

        public void RunPass()
        {
            var pass = this.passes.Dequeue();
            while (!pass.Step())
            {
            }
        }

        public void CancelPass() => this.passes.Dequeue().Cancel();

        // 0.20.0: what Pathing has loaded for the map; null when it can't be read.
        public PathableSnapshot Pathables { get; set; }

        public PathableSnapshot GetPathables() => this.Available ? this.Pathables : null;

        public bool IsTreeReady => this.Available && !this.IsLoading && this.TreeReady;

        public void AddTree(params string[] namespaces)
        {
            foreach (var ns in namespaces)
            {
                this.Tree.Add((ns, ns, -1));
            }
        }

        public bool TryGetInactive(string categoryNamespace, out bool inactive)
        {
            inactive = (this.StaleEvaluated ?? this.Inactive).Contains(categoryNamespace);
            return this.Available;
        }

        public bool TryGetRawInactive(string categoryNamespace, out bool inactive)
        {
            // Like the real one: no tree, no answer.
            inactive = this.Inactive.Contains(categoryNamespace);
            return this.Available && this.TreeReady && !this.Unloaded.Contains(categoryNamespace.Split('.')[0]);
        }

        public bool TryGetCategories(out IReadOnlyList<PathingCategoryInfo> categories)
        {
            categories = null;

            if (!this.IsTreeReady)
            {
                return false;
            }

            categories = this.Tree.Select(t => new PathingCategoryInfo(t.Namespace, t.Name, t.AchievementId, this.Inactive.Contains(t.Namespace))).ToList();
            return true;
        }

        public Task<PassResult> SetInactiveManyAsync(IReadOnlyList<PathingCategoryInfo> items, bool inactive)
        {
            var pass = new ChunkedPass(items, c => this.TrySetInactive(c.Namespace, inactive), 1000);

            if (this.HoldPasses)
            {
                this.passes.Enqueue(pass);
                return pass.Completion;
            }

            while (!pass.Step())
            {
            }

            return pass.Completion;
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

        public bool IsReplacing { get; private set; }

        public void Replace(IReadOnlyCollection<int> achievements)
        {
            this.IsReplacing = true;
            TrackedList.Replace(this.active, achievements, this.AchievementUntracked, this.AchievementTracked, null);
            this.IsReplacing = false;
        }

        public void TrackAchievement(int achievement)
        {
            if (this.active.Contains(achievement))
            {
                return;
            }

            this.active.Add(achievement);
            this.AchievementTracked?.Invoke(achievement);
        }
    }

    public class FakeMap : IMapChangedSource
    {
        public event Action Changed;

        public void Change() => this.Changed?.Invoke();
    }
}
