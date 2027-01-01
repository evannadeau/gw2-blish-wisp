using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Models.Markers;

namespace Wisp.Services
{
    // 0.20.1: draws only the points or only the paths of a shown route. Packs often keep both in one category, and Pathing
    // switches whole categories, so this hides single markers and trails instead (IPathable). HuntService still turns the
    // categories on and off. Pathing builds new markers and trails for every map and every reload, so Update looks for them.
    // Blish-free, so the test project can link it. Update and RestoreAll run on the main thread.
    public class RoutePartsService : IRoutePartsService
    {
        // How many Updates go by before it's worked out again what's done: about a second.
        public const int LooksPerCheck = 10;

        // Not a name in the enum: the settings page would offer it.
        private const RouteParts Nothing = 0;

        private readonly IPathingBridge pathingBridge;
        private readonly IHuntService huntService;
        private readonly IMarkerPackIndexService markerPackIndexService;
        private readonly Func<RouteParts> trackedParts;

        // Written on the main thread, read by a save on another.
        private readonly object choicesLock = new object();
        private readonly Dictionary<int, RouteParts> choices = new Dictionary<int, RouteParts>();

        private readonly Dictionary<int, RouteCategories> categoriesById = new Dictionary<int, RouteCategories>();

        // What's hidden now, all from lastSnapshot.
        private readonly HashSet<IPathable> hidden = new HashSet<IPathable>();
        private PathableSnapshot lastSnapshot;
        private string lastWanted;

        // 0.34.0: with nothing left of an achievement on the map the player is on, its points and paths are hidden there. By
        // achievement, what the route has on doneMap if it's done there, else nothing.
        private readonly Func<int> currentMapId;
        private readonly Func<int, int, bool> isDoneOn;
        private readonly Action<string> log;
        private readonly Dictionary<int, RouteParts> doneHere = new Dictionary<int, RouteParts>();
        private int doneMap;
        private int looks;
        private string lastDone = string.Empty;

        // What the player switched on again on a map that's done. For that map, until a step opens there or Blish closes.
        private readonly Dictionary<(int AchievementId, int MapId), ShownAgain> shownAgain = new Dictionary<(int, int), ShownAgain>();

        public RoutePartsService(IPathingBridge pathingBridge, IHuntService huntService, IMarkerPackIndexService markerPackIndexService, IAchievementTrackerService achievementTrackerService, Func<RouteParts> trackedParts, Func<int> currentMapId = null, Func<int, int, bool> isDoneOn = null, Action<string> log = null)
        {
            this.pathingBridge = pathingBridge;
            this.huntService = huntService;
            this.markerPackIndexService = markerPackIndexService;
            this.trackedParts = trackedParts;
            this.currentMapId = currentMapId;
            this.isDoneOn = isDoneOn;
            this.log = log;

            // Tracking it again starts from the setting.
            achievementTrackerService.AchievementUntracked += id =>
            {
                this.Choose(id, null);

                foreach (var key in this.shownAgain.Keys.Where(k => k.AchievementId == id).ToList())
                {
                    _ = this.shownAgain.Remove(key);
                }
            };
        }

        public event Action Changed;

        // For the buttons of a part in DoneHere: name is "points" or "paths".
        public static string DoneText(string name, bool lit)
            => lit ? $"Nothing is left here. Click to hide its {name} on this map again." : $"Nothing is left here, so its {name} are hidden on this map. Click to show them here.";

        // 0.31.0: a click showed a route, or turned its points on (UsageStats).
        public event Action<UsageAction> Used;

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

        public void Replace(IReadOnlyDictionary<int, RouteParts> choices)
        {
            lock (this.choicesLock)
            {
                this.choices.Clear();
                this.Load(choices);
            }

            this.shownAgain.Clear();

            this.Changed?.Invoke();

            // Now, not at the next look: a part that's off mustn't show first.
            this.Update();
        }

        public RouteParts Kinds(int achievementId, int? mapId = null)
        {
            var categories = this.CategoriesOf(achievementId);

            if (categories == null)
            {
                return Nothing;
            }

            return mapId == null
                ? categories.Kinds
                : KindsOf(categories.Route.Objectives.Where(o => o.MapId == mapId && !string.IsNullOrEmpty(o.Namespace)));
        }

        public RouteParts Lit(int achievementId)
            => this.IsShown(achievementId) ? this.ShowsHere(achievementId, this.On(achievementId)) : Nothing;

        public RouteParts DoneHere(int achievementId)
            => this.IsShown(achievementId) ? this.DonePartsHere(achievementId) : Nothing;

        // Of a route that's on: on this map a part that's done shows only if the player asked for it here.
        private RouteParts ShowsHere(int achievementId, RouteParts on)
        {
            var done = this.DonePartsHere(achievementId);

            if (done == Nothing)
            {
                return on;
            }

            var again = this.shownAgain.TryGetValue((achievementId, this.doneMap), out var shown) ? shown.Parts : Nothing;
            return (on & ~done) | (again & done);
        }

        private RouteParts DonePartsHere(int achievementId)
        {
            if (this.isDoneOn is null || this.currentMapId is null)
            {
                return Nothing;
            }

            var mapId = this.currentMapId();

            if (mapId != this.doneMap)
            {
                this.doneHere.Clear();
                this.doneMap = mapId;
                this.looks = 0;
            }

            if (!this.doneHere.TryGetValue(achievementId, out var parts))
            {
                parts = this.isDoneOn(achievementId, mapId) ? this.Kinds(achievementId, mapId) : Nothing;
                this.doneHere[achievementId] = parts;

                if (parts == Nothing)
                {
                    _ = this.shownAgain.Remove((achievementId, mapId));
                }
            }

            return parts;
        }

        // Its categories are on and Wisp's to show, even if both parts are switched off.
        private bool IsShown(int achievementId)
            => (this.huntService.IsRevealed(achievementId) && this.huntService.CanPeek) || this.huntService.IsShownByTracking(achievementId);

        // What's on for all maps, whatever is done on this one.
        private RouteParts On(int achievementId)
            => this.IsShown(achievementId) ? this.Wanted(achievementId) & this.Kinds(achievementId) : Nothing;

        public void Toggle(int achievementId, RouteParts part)
        {
            var kinds = this.Kinds(achievementId);
            part &= kinds;

            if (part == Nothing || !this.huntService.CanPeek)
            {
                return;
            }

            if ((this.DonePartsHere(achievementId) & part) != Nothing)
            {
                this.SwitchHere(achievementId, part, kinds);
            }
            else
            {
                // The player's own switch for all maps from here on, not a click's on a map that's done.
                this.ForgetSwitchedOn(achievementId);
                this.Switch(achievementId, part, kinds);
            }

            // Now, not at the next look: the part that's off mustn't show first.
            this.Update();
        }

        // Done on this map: only what shows here changes. A route that isn't on at all has to be switched on, which is for all maps; that
        // goes again with the last part hidden here.
        private void SwitchHere(int achievementId, RouteParts part, RouteParts kinds)
        {
            var key = (achievementId, this.doneMap);

            if ((this.Lit(achievementId) & part) == Nothing)
            {
                var wasOn = this.IsShown(achievementId);

                if (!wasOn)
                {
                    this.ForgetSwitchedOn(achievementId);
                }

                if (!wasOn || !this.shownAgain.TryGetValue(key, out var shown))
                {
                    this.shownAgain[key] = shown = new ShownAgain { SwitchedOn = !wasOn, WasTracked = this.huntService.IsTrackedRoute(achievementId) };
                }

                shown.Parts |= part;

                if (!wasOn)
                {
                    this.Switch(achievementId, part, kinds);
                }
            }
            else if (this.shownAgain.TryGetValue(key, out var again))
            {
                again.Parts &= ~part;

                if (again.Parts == Nothing)
                {
                    _ = this.shownAgain.Remove(key);

                    // Not when it was tracked since: then it's on for all maps because of that.
                    if (again.SwitchedOn && this.huntService.IsTrackedRoute(achievementId) == again.WasTracked)
                    {
                        this.Switch(achievementId, this.On(achievementId), kinds);
                    }
                }
            }

            this.Changed?.Invoke();
        }

        private void ForgetSwitchedOn(int achievementId)
        {
            foreach (var shown in this.shownAgain.Where(s => s.Key.AchievementId == achievementId))
            {
                shown.Value.SwitchedOn = false;
            }
        }

        private void Switch(int achievementId, RouteParts part, RouteParts kinds)
        {
            var lit = this.On(achievementId);
            var wanted = lit ^ part;

            if (wanted == Nothing && this.huntService.IsRevealed(achievementId))
            {
                this.huntService.Hide(achievementId);
                this.Choose(achievementId, null);
            }
            else
            {
                // All a route has counts as both, so it stays whole if a pack update adds the other kind.
                this.Choose(achievementId, wanted == kinds ? RouteParts.PointsAndPaths : wanted);

                if ((wanted & part) != Nothing)
                {
                    this.huntService.Peek(achievementId);

                    if (lit == Nothing)
                    {
                        this.Used?.Invoke(UsageAction.RouteByHand);
                    }

                    if ((wanted & part & RouteParts.PointsOnly) != Nothing)
                    {
                        this.Used?.Invoke(UsageAction.PointsShown);
                    }
                }
            }
        }

        // The cards and the Inspector re-read what's lit.
        public void SettingChanged() => this.Changed?.Invoke();

        // The achievement's own choice; else a tracked route starts from the setting, and any other shows whole.
        private RouteParts Wanted(int achievementId)
        {
            lock (this.choicesLock)
            {
                if (this.choices.TryGetValue(achievementId, out var own))
                {
                    return own;
                }
            }

            // The setting isn't applied to a finished one (Update leaves it alone), so both parts show.
            if (!this.huntService.IsTrackedRoute(achievementId) || this.huntService.IsFinished(achievementId))
            {
                return RouteParts.PointsAndPaths;
            }

            var tracked = this.trackedParts();
            return IsValid(tracked) && tracked != Nothing ? tracked : RouteParts.PointsAndPaths;
        }

        private void Choose(int achievementId, RouteParts? parts)
        {
            lock (this.choicesLock)
            {
                var had = this.choices.TryGetValue(achievementId, out var old);

                if (parts == null ? !had : had && old == parts)
                {
                    return;
                }

                if (parts == null)
                {
                    _ = this.choices.Remove(achievementId);
                }
                else
                {
                    this.choices[achievementId] = parts.Value;
                }
            }

            this.Changed?.Invoke();
        }

        // A finished achievement that stays on the list isn't among the shown routes, but its categories stay on if they were before
        // Wisp. Its own switches still have to work then (0.33.3).
        private IEnumerable<int> ChosenAndStillOn()
        {
            List<int> chosen;

            lock (this.choicesLock)
            {
                chosen = this.choices.Keys.ToList();
            }

            return chosen.Where(this.huntService.IsShownByTracking);
        }

        // Called several times a second. Does nothing past the first check while every shown route shows all it has.
        public void Update()
        {
            if (++this.looks >= LooksPerCheck)
            {
                this.looks = 0;
                this.doneHere.Clear();
            }

            var wanted = this.huntService.ShownRoutes
                .Union(this.ChosenAndStillOn())
                .Select(id => (Id: id, Route: this.CategoriesOf(id)))
                .Where(r => r.Route != null)
                .Select(r => (r.Id, r.Route, Parts: this.Wanted(r.Id)))
                .Select(r => (r.Id, r.Route, r.Parts, Here: this.ShowsHere(r.Id, r.Parts)))
                .Select(r => (r.Id, r.Route, Parts: r.Here, Done: r.Parts & r.Route.Kinds & ~r.Here))
                .OrderBy(r => r.Id)
                .ToList();

            var done = string.Join(", ", wanted.Where(r => r.Done != Nothing).Select(r => $"{r.Id} ({r.Done})"));
            if (done != this.lastDone)
            {
                this.lastDone = done;
                this.log?.Invoke(done.Length == 0 ? "Nothing hidden as done on this map." : $"Done on map {this.doneMap}, hidden there: {done}");
                this.Changed?.Invoke();
            }

            if (wanted.All(r => (r.Route.Kinds & ~r.Parts) == Nothing))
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

        private static bool IsValid(RouteParts parts) => parts >= Nothing && parts <= RouteParts.PointsAndPaths;

        private static RouteParts KindsOf(IEnumerable<AchievementObjective> objectives)
            => objectives.Aggregate(Nothing, (kinds, o) => kinds | (o.IsTrail ? RouteParts.PathsOnly : RouteParts.PointsOnly));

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

        private sealed class ShownAgain
        {
            public RouteParts Parts { get; set; }

            // The route wasn't on at all before the click.
            public bool SwitchedOn { get; set; }

            public bool WasTracked { get; set; }
        }

        private sealed class RouteCategories
        {
            public RouteCategories(AchievementRoute route)
            {
                var objectives = route.Objectives.Where(o => !string.IsNullOrEmpty(o.Namespace)).ToList();
                this.Route = route;
                this.Namespaces = objectives.Select(o => o.Namespace).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                this.Kinds = KindsOf(objectives);
            }

            public AchievementRoute Route { get; }

            public IReadOnlyList<string> Namespaces { get; }

            public RouteParts Kinds { get; }
        }
    }
}
