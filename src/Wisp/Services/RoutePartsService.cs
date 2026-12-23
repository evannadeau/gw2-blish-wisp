using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Models.Markers;

namespace Wisp.Services
{
    // 0.20.0: draws only the points or only the paths of a shown route. Packs often keep both in one category, and Pathing
    // switches whole categories, so this hides single markers and trails instead (IPathable). HuntService still turns the
    // categories on and off. Pathing builds new markers and trails for every map and every reload, so Update looks for them.
    // Blish-free, so the test project can link it. Update and RestoreAll run on the main thread.
    public class RoutePartsService : IRoutePartsService
    {
        private readonly IPathingBridge pathingBridge;
        private readonly IHuntService huntService;
        private readonly IMarkerPackIndexService markerPackIndexService;
        private readonly Func<RouteParts> defaultParts;

        // Written on the main thread, read by a save on another.
        private readonly object choicesLock = new object();
        private readonly Dictionary<int, RouteParts> choices = new Dictionary<int, RouteParts>();

        private readonly Dictionary<int, RouteCategories> categoriesById = new Dictionary<int, RouteCategories>();

        // What's hidden now, all from lastSnapshot.
        private readonly HashSet<IPathable> hidden = new HashSet<IPathable>();
        private PathableSnapshot lastSnapshot;
        private string lastWanted;

        public RoutePartsService(IPathingBridge pathingBridge, IHuntService huntService, IMarkerPackIndexService markerPackIndexService, Func<RouteParts> defaultParts)
        {
            this.pathingBridge = pathingBridge;
            this.huntService = huntService;
            this.markerPackIndexService = markerPackIndexService;
            this.defaultParts = defaultParts;
        }

        public event Action Changed;

        public IReadOnlyDictionary<int, RouteParts> Choices
        {
            get
            {
                lock (this.choicesLock)
                {
                    return new Dictionary<int, RouteParts>(this.choices);
                }
            }
        }

        public void Load(IReadOnlyDictionary<int, RouteParts> saved)
        {
            lock (this.choicesLock)
            {
                foreach (var entry in saved ?? new Dictionary<int, RouteParts>())
                {
                    if (IsValid(entry.Value))
                    {
                        this.choices[entry.Key] = entry.Value;
                    }
                }
            }
        }

        public RouteParts Get(int achievementId)
        {
            lock (this.choicesLock)
            {
                if (this.choices.TryGetValue(achievementId, out var own))
                {
                    return own;
                }
            }

            return this.Default();
        }

        public void Set(int achievementId, RouteParts parts)
        {
            if (!IsValid(parts) || parts == this.Get(achievementId))
            {
                return;
            }

            lock (this.choicesLock)
            {
                if (parts == this.Default())
                {
                    _ = this.choices.Remove(achievementId);
                }
                else
                {
                    this.choices[achievementId] = parts;
                }
            }

            this.Changed?.Invoke();
        }

        public bool HasBoth(int achievementId) => this.CategoriesOf(achievementId)?.HasBoth ?? false;

        // Called several times a second. Does nothing past the first check while every shown route shows both.
        public void Update()
        {
            var wanted = this.huntService.ShownRoutes
                .Select(id => (Id: id, Route: this.CategoriesOf(id)))
                .Where(r => r.Route != null)
                .Select(r => (r.Id, r.Route, Parts: r.Route.HasBoth ? this.Get(r.Id) : RouteParts.PointsAndPaths))
                .OrderBy(r => r.Id)
                .ToList();

            if (wanted.All(r => r.Parts == RouteParts.PointsAndPaths))
            {
                this.RestoreAll();
                return;
            }

            var snapshot = this.pathingBridge.GetPathables();
            if (snapshot == null)
            {
                this.RestoreAll();
                return;
            }

            var wantedKey = string.Join(",", wanted.Select(r => $"{r.Id}:{(int)r.Parts}"));
            if (ReferenceEquals(snapshot, this.lastSnapshot) && wantedKey == this.lastWanted)
            {
                return;
            }

            // Two shown routes can share a category: it draws whatever either of them wants.
            var byCategory = new Dictionary<string, RouteParts>(StringComparer.OrdinalIgnoreCase);
            foreach (var route in wanted)
            {
                foreach (var ns in route.Route.Namespaces)
                {
                    byCategory[ns] = byCategory.TryGetValue(ns, out var other) ? other | route.Parts : route.Parts;
                }
            }

            var stale = new HashSet<IPathable>(this.hidden);
            this.hidden.Clear();

            foreach (var item in snapshot.Items)
            {
                var kind = item.IsPath ? RouteParts.PathsOnly : RouteParts.PointsOnly;
                var wasHidden = stale.Remove(item);
                var hide = byCategory.TryGetValue(item.Namespace, out var parts) && (parts & kind) == 0;

                if (hide != wasHidden)
                {
                    item.SetHidden(hide);
                }

                if (hide)
                {
                    _ = this.hidden.Add(item);
                }
            }

            // Not in Pathing's list any more; put back anyway, in case something else still holds them.
            foreach (var item in stale)
            {
                item.SetHidden(false);
            }

            this.lastSnapshot = snapshot;
            this.lastWanted = wantedKey;
        }

        public void RestoreAll()
        {
            foreach (var item in this.hidden)
            {
                item.SetHidden(false);
            }

            this.hidden.Clear();
            this.lastSnapshot = null;
            this.lastWanted = null;
        }

        private RouteParts Default()
        {
            var parts = this.defaultParts();
            return IsValid(parts) ? parts : RouteParts.PointsAndPaths;
        }

        private static bool IsValid(RouteParts parts) => parts >= RouteParts.PointsOnly && parts <= RouteParts.PointsAndPaths;

        // Read once per route; a rebuilt pack index hands out new route objects.
        private RouteCategories CategoriesOf(int achievementId)
        {
            if (!this.markerPackIndexService.TryGet(achievementId, out AchievementRoute route))
            {
                return null;
            }

            if (!this.categoriesById.TryGetValue(achievementId, out var categories) || !ReferenceEquals(categories.Route, route))
            {
                categories = new RouteCategories(route);
                this.categoriesById[achievementId] = categories;
            }

            return categories;
        }

        private sealed class RouteCategories
        {
            public RouteCategories(AchievementRoute route)
            {
                var objectives = route.Objectives.Where(o => !string.IsNullOrEmpty(o.Namespace)).ToList();
                this.Route = route;
                this.Namespaces = objectives.Select(o => o.Namespace).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                this.HasBoth = objectives.Any(o => o.IsTrail) && objectives.Any(o => !o.IsTrail);
            }

            public AchievementRoute Route { get; }

            public IReadOnlyList<string> Namespaces { get; }

            public bool HasBoth { get; }
        }
    }
}
