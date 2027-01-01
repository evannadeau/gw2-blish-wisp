using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Interfaces;
using Wisp.Models;

namespace Wisp.Services
{
    // 0.20.1: draws only the points or only the paths of a shown route. Packs often keep both in one category, and Pathing
    // switches whole categories, so this hides single markers and trails instead (IPathable). HuntService still turns the
    // categories on and off. Pathing builds new markers and trails for every map and every reload, so Update looks for them.
    // 0.35.0 (docs/PACK-ITEMS-DESIGN.md): it also tells HuntService which categories a route needs (Needs), from the switches, the packs
    // Pathing has and the maps that are done.
    // Blish-free, so the test project can link it. Update and RestoreAll run on the main thread.
    public class RoutePartsService : IRoutePartsService
    {
        // How many Updates go by before it's worked out again what's done: about a second.
        public const int LooksPerCheck = 10;

        // For how many checks on a map "not known yet" keeps what was known about it before: about a minute.
        public const int ChecksToKnow = 60;

        // Not a name in the enum: the settings page would offer it.
        private const RouteParts Nothing = 0;

        private readonly IPathingBridge pathingBridge;
        private readonly IHuntService huntService;
        private readonly IMarkerPackIndexService markerPackIndexService;
        private readonly IAchievementTrackerService achievementTrackerService;
        private readonly Func<RouteParts> trackedParts;

        // For choices, routes, doneMaps, passedOver and shownAgain: a save reads them on another thread, and so does HuntService (Needs) with
        // its own lock held. So never call HuntService or raise an event while holding this one.
        private readonly object choicesLock = new object();
        private readonly Dictionary<int, RouteParts> choices = new Dictionary<int, RouteParts>();

        private readonly Dictionary<int, RouteState> routes = new Dictionary<int, RouteState>();

        // 0.35.0: by shown achievement, the maps that were done when the player was last there. What's done is only known for the map the
        // player is on. Saved (Storage.DoneMaps).
        private readonly Dictionary<int, HashSet<int>> doneMaps = new Dictionary<int, HashSet<int>>();

        // 0.35.0: packs the player had switched off for a route, with another one on, when this session started. They aren't chosen.
        private readonly Dictionary<int, HashSet<(string Pack, RouteParts Kind)>> passedOver = new Dictionary<int, HashSet<(string, RouteParts)>>();

        // Pathing's boxes are looked at once in LooksPerCheck, or at the next look when due.
        private bool due;

        // Pathing loaded its packs since they were last looked at.
        private bool packsReloaded;

        // Routes switched by a click, until HuntService has followed.
        private readonly HashSet<int> clicked = new HashSet<int>();

        // What's hidden now, all from lastSnapshot.
        private readonly HashSet<IPathable> hidden = new HashSet<IPathable>();
        private PathableSnapshot lastSnapshot;
        private string lastWanted;

        // 0.34.0: with nothing left of an achievement on the map the player is on, its points and paths are hidden there. By
        // achievement, what the route has on doneMap if it's done there, else nothing. isDoneOn gives null while it isn't known yet.
        private readonly Func<int> currentMapId;
        private readonly Func<int, int, bool?> isDoneOn;
        private readonly Action<string> log;
        private readonly Dictionary<int, RouteParts> doneHere = new Dictionary<int, RouteParts>();
        private int doneMap;
        private int looks;
        private int checksHere;
        private string lastDone = string.Empty;

        // What the player switched on again on a map that's done. For that map, until a step opens there or Blish closes.
        private readonly Dictionary<(int AchievementId, int MapId), ShownAgain> shownAgain = new Dictionary<(int, int), ShownAgain>();

        public RoutePartsService(IPathingBridge pathingBridge, IHuntService huntService, IMarkerPackIndexService markerPackIndexService, IAchievementTrackerService achievementTrackerService, Func<RouteParts> trackedParts, Func<int> currentMapId = null, Func<int, int, bool?> isDoneOn = null, Action<string> log = null)
        {
            this.pathingBridge = pathingBridge;
            this.huntService = huntService;
            this.markerPackIndexService = markerPackIndexService;
            this.achievementTrackerService = achievementTrackerService;
            this.trackedParts = trackedParts;
            this.currentMapId = currentMapId;
            this.isDoneOn = isDoneOn;
            this.log = log;
            this.huntService.Needs = this.Needs;

            // Tracking it again starts from the setting.
            achievementTrackerService.AchievementUntracked += id =>
            {
                this.Choose(id, null);
                this.ForgetMaps(id);

                lock (this.choicesLock)
                {
                    foreach (var key in this.shownAgain.Keys.Where(k => k.AchievementId == id).ToList())
                    {
                        _ = this.shownAgain.Remove(key);
                    }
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

        public IReadOnlyDictionary<int, List<int>> DoneMaps
        {
            get
            {
                lock (this.choicesLock)
                {
                    return this.doneMaps.ToDictionary(kv => kv.Key, kv => kv.Value.ToList());
                }
            }
        }

        public void Load(IReadOnlyDictionary<int, RouteParts> saved, IReadOnlyDictionary<int, List<int>> savedDoneMaps = null)
        {
            lock (this.choicesLock)
            {
                foreach (var entry in savedDoneMaps ?? new Dictionary<int, List<int>>())
                {
                    if (entry.Value?.Count > 0)
                    {
                        this.doneMaps[entry.Key] = new HashSet<int>(entry.Value);
                        this.NeedsChanged(entry.Key);
                    }
                }

                foreach (var entry in saved ?? new Dictionary<int, RouteParts>())
                {
                    if (IsValid(entry.Value))
                    {
                        this.choices[entry.Key] = entry.Value;
                    }
                }
            }
        }

        public void Replace(IReadOnlyDictionary<int, RouteParts> choices, IReadOnlyDictionary<int, List<int>> doneMaps = null)
        {
            lock (this.choicesLock)
            {
                this.choices.Clear();
                this.shownAgain.Clear();

                if (doneMaps != null)
                {
                    this.doneMaps.Clear();
                }

                this.Load(choices, doneMaps);

                foreach (var state in this.routes.Values)
                {
                    state.Needs = null;
                }
            }

            this.due = true;
            this.Changed?.Invoke();

            // Now, not at the next look: a part that's off mustn't show first.
            this.Update();
        }

        public RouteParts Kinds(int achievementId, int? mapId = null)
        {
            lock (this.choicesLock)
            {
                var packs = this.StateOf(achievementId)?.Packs;
                return packs is null ? Nothing : mapId is null ? packs.Kinds : packs.KindsOn(mapId.Value);
            }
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

            lock (this.choicesLock)
            {
                var again = this.shownAgain.TryGetValue((achievementId, this.doneMap), out var shown) ? shown.Parts : Nothing;
                return (on & ~done) | (again & done);
            }
        }

        private RouteParts DonePartsHere(int achievementId)
        {
            if (this.isDoneOn is null || this.currentMapId is null)
            {
                return Nothing;
            }

            this.SeeMap();

            if (!this.doneHere.TryGetValue(achievementId, out var parts))
            {
                parts = this.IsDoneHere(achievementId) ? this.Kinds(achievementId, this.doneMap) : Nothing;
                this.doneHere[achievementId] = parts;

                if (parts == Nothing)
                {
                    lock (this.choicesLock)
                    {
                        if (this.shownAgain.Remove((achievementId, this.doneMap)))
                        {
                            this.NeedsChanged(achievementId);
                        }
                    }
                }
            }

            return parts;
        }

        private bool IsDoneHere(int achievementId)
        {
            var done = this.isDoneOn(achievementId, this.doneMap);

            if (done is null && this.checksHere < ChecksToKnow)
            {
                lock (this.choicesLock)
                {
                    return this.doneMaps.TryGetValue(achievementId, out var maps) && maps.Contains(this.doneMap);
                }
            }

            return done ?? false;
        }

        // True on another map than at the last look.
        private bool SeeMap()
        {
            var mapId = this.currentMapId?.Invoke() ?? 0;

            if (mapId == this.doneMap)
            {
                return false;
            }

            this.doneHere.Clear();
            this.doneMap = mapId;
            this.looks = 0;
            this.checksHere = 0;
            this.packsReloaded = true;
            return true;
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

            _ = this.clicked.Add(achievementId);
            this.due = true;

            // Now, not at the next look: the part that's off mustn't show first.
            this.Update();
        }

        // Done on this map: only what shows here changes. A route that isn't on at all has to be switched on, which is for all maps; that
        // goes again with the last part hidden here.
        private void SwitchHere(int achievementId, RouteParts part, RouteParts kinds)
        {
            var key = (achievementId, this.doneMap);
            var wasTracked = this.huntService.IsTrackedRoute(achievementId);

            if ((this.Lit(achievementId) & part) == Nothing)
            {
                var wasOn = this.IsShown(achievementId);

                if (!wasOn)
                {
                    this.ForgetSwitchedOn(achievementId);
                }

                lock (this.choicesLock)
                {
                    if (!wasOn || !this.shownAgain.TryGetValue(key, out var shown))
                    {
                        this.shownAgain[key] = shown = new ShownAgain { SwitchedOn = !wasOn, WasTracked = wasTracked };
                    }

                    shown.Parts |= part;
                    this.NoteDone(achievementId, this.doneMap, true);
                    this.NeedsChanged(achievementId);
                }

                if (!wasOn)
                {
                    this.Switch(achievementId, part, kinds);
                }
            }
            else
            {
                ShownAgain last = null;

                lock (this.choicesLock)
                {
                    if (this.shownAgain.TryGetValue(key, out var again))
                    {
                        again.Parts &= ~part;
                        this.NeedsChanged(achievementId);

                        if (again.Parts == Nothing)
                        {
                            last = again;
                            _ = this.shownAgain.Remove(key);
                        }
                    }
                }

                // Not when it was tracked since: then it's on for all maps because of that.
                if (last != null && last.SwitchedOn && wasTracked == last.WasTracked)
                {
                    this.Switch(achievementId, this.On(achievementId), kinds);
                }
            }

            this.Changed?.Invoke();
        }

        private void ForgetSwitchedOn(int achievementId)
        {
            lock (this.choicesLock)
            {
                foreach (var shown in this.shownAgain.Where(s => s.Key.AchievementId == achievementId))
                {
                    shown.Value.SwitchedOn = false;
                }
            }
        }

        // It isn't shown any more. What was shown again stays for when it is, as before.
        private void ForgetMaps(int achievementId)
        {
            lock (this.choicesLock)
            {
                _ = this.doneMaps.Remove(achievementId);

                if (this.passedOver.Remove(achievementId) && this.routes.TryGetValue(achievementId, out var state))
                {
                    state.Choice = null;
                }

                this.NeedsChanged(achievementId);
            }
        }

        // Caller holds choicesLock. True when that's news.
        private bool NoteDone(int achievementId, int mapId, bool done)
        {
            _ = this.doneMaps.TryGetValue(achievementId, out var maps);

            if ((maps?.Contains(mapId) ?? false) == done)
            {
                return false;
            }

            if (done)
            {
                if (maps is null)
                {
                    this.doneMaps[achievementId] = maps = new HashSet<int>();
                }

                _ = maps.Add(mapId);
            }
            else if (maps.Remove(mapId) && maps.Count == 0)
            {
                _ = this.doneMaps.Remove(achievementId);
            }

            this.NeedsChanged(achievementId);
            return true;
        }

        private void Switch(int achievementId, RouteParts part, RouteParts kinds)
        {
            var lit = this.On(achievementId);
            var wanted = lit ^ part;

            if (wanted == Nothing && this.huntService.IsRevealed(achievementId))
            {
                this.huntService.Hide(achievementId);
                this.Choose(achievementId, null);
                this.ForgetMaps(achievementId);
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
        public void SettingChanged()
        {
            this.due = true;
            this.Changed?.Invoke();
        }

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
        private IEnumerable<int> ChosenAndStillOn(IReadOnlyCollection<int> shown)
        {
            List<int> chosen;

            lock (this.choicesLock)
            {
                chosen = this.choices.Keys.ToList();
            }

            return chosen.Except(shown).Where(this.huntService.IsShownByTracking);
        }

        // Called several times a second. Does nothing past the first check while every shown route shows all it has.
        public void Update()
        {
            var moved = this.SeeMap();
            var check = !moved && ++this.looks >= LooksPerCheck;

            if (check)
            {
                this.looks = 0;
                this.checksHere++;
                this.doneHere.Clear();
            }

            var shown = this.huntService.ShownRoutes;
            var changed = false;

            foreach (var id in shown)
            {
                changed |= this.RememberHere(id);
            }

            if (check)
            {
                changed |= this.ForgetWhatIsNotShown();
                this.LookAtPacks(shown);
            }

            // Not right on a new map: Pathing is about to load, and can lose what's changed just before.
            if (check || this.due)
            {
                this.due = false;
                changed |= this.ReconcileBoxes(shown);
            }

            var wanted = shown
                .Union(this.ChosenAndStillOn(shown))
                .Select(id => (Id: id, Route: this.RouteOf(id)))
                .Where(r => r.Route.Packs != null)
                .Select(r => (r.Id, r.Route, Parts: this.Wanted(r.Id)))
                .Select(r => (r.Id, r.Route, r.Parts, Here: this.ShowsHere(r.Id, r.Parts)))
                .Select(r => (r.Id, r.Route, Parts: r.Here, Done: r.Parts & r.Route.Packs.Kinds & ~r.Here))
                .OrderBy(r => r.Id)
                .ToList();

            var done = string.Join(", ", wanted.Where(r => r.Done != Nothing).Select(r => $"{r.Id} ({r.Done})"));
            if (done != this.lastDone)
            {
                this.lastDone = done;
                this.log?.Invoke(done.Length == 0 ? "Nothing hidden as done on this map." : $"Done on map {this.doneMap}, hidden there: {done}");
                changed = true;
            }

            if (changed)
            {
                this.Changed?.Invoke();
            }

            if (wanted.All(r => (r.Route.Packs.Kinds & ~r.Parts) == Nothing && !r.Route.Choice.LeavesPartOut))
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

            var wantedKey = string.Join(",", wanted.Select(r => $"{r.Id}:{(int)r.Parts}:{r.Route.Version}"));
            if (ReferenceEquals(snapshot, this.lastSnapshot) && wantedKey == this.lastWanted)
            {
                return;
            }

            // Two shown routes can share a category: it draws whatever either of them wants. One that's on without being from a chosen
            // pack of any (the player ticked it) follows the switches too.
            var byCategory = new Dictionary<string, RouteParts>(StringComparer.OrdinalIgnoreCase);
            var notChosen = new Dictionary<string, RouteParts>(StringComparer.OrdinalIgnoreCase);
            foreach (var route in wanted)
            {
                foreach (var ns in route.Route.Packs.Namespaces)
                {
                    var uses = route.Route.Choice.Uses(ns);
                    var draws = uses == Nothing ? notChosen : byCategory;
                    _ = draws.TryGetValue(ns, out var other);
                    draws[ns] = other | (uses == Nothing ? route.Parts : route.Parts & uses);
                }
            }

            foreach (var category in notChosen.Where(c => !byCategory.ContainsKey(c.Key)))
            {
                byCategory[category.Key] = category.Value;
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

        // What a route needs on in Pathing now. HuntService calls it, on any thread, and the same object means nothing changed.
        private RouteNeeds Needs(int achievementId)
        {
            // Asks HuntService, so not inside the lock.
            var on = this.Wanted(achievementId);

            lock (this.choicesLock)
            {
                var state = this.StateOf(achievementId);

                if (state is null)
                {
                    return null;
                }

                var choice = this.ChoiceOf(achievementId, state);

                if (state.Needs is null || state.On != on)
                {
                    var done = this.doneMaps.TryGetValue(achievementId, out var maps)
                        ? maps.ToDictionary(m => m, m => this.shownAgain.TryGetValue((achievementId, m), out var again) ? again.Parts : Nothing)
                        : new Dictionary<int, RouteParts>();
                    state.On = on;
                    state.Needs = choice.Needs(on, done);
                }

                return state.Needs;
            }
        }

        // Caller holds choicesLock.
        private void NeedsChanged(int achievementId)
        {
            if (this.routes.TryGetValue(achievementId, out var state))
            {
                state.Needs = null;
            }
        }

        // Caller holds choicesLock. Read once per route; a rebuilt pack index hands out new route objects.
        private RouteState StateOf(int achievementId)
        {
            if (!this.markerPackIndexService.TryGet(achievementId, out var route))
            {
                return null;
            }

            if (!this.routes.TryGetValue(achievementId, out var state) || !ReferenceEquals(state.Packs.Route, route))
            {
                this.routes[achievementId] = state = new RouteState(new RoutePacks(route), (state?.Version ?? 0) + 1);
            }

            return state;
        }

        // Caller holds choicesLock. While Pathing's categories can't be read, every pack counts.
        private PackChoice ChoiceOf(int achievementId, RouteState state)
        {
            if (state.Choice is null || (state.IsGuess && this.pathingBridge.IsTreeReady))
            {
                state.IsGuess = !this.pathingBridge.IsTreeReady;
                state.KnownNamespaces = new HashSet<string>(state.Packs.Namespaces.Where(ns => state.IsGuess || this.IsInPathing(ns)), StringComparer.OrdinalIgnoreCase);
                _ = this.passedOver.TryGetValue(achievementId, out var without);
                state.Choice = state.Packs.Choose(state.KnownNamespaces.Contains, without);
                state.Version++;
                state.Needs = null;
            }

            return state.Choice;
        }

        private (RoutePacks Packs, PackChoice Choice, int Version) RouteOf(int achievementId)
        {
            lock (this.choicesLock)
            {
                var state = this.StateOf(achievementId);
                return state is null ? default : (state.Packs, this.ChoiceOf(achievementId, state), state.Version);
            }
        }

        private bool IsInPathing(string categoryNamespace) => this.pathingBridge.TryGetRawInactive(categoryNamespace, out _);

        // Its own box, whatever its parents'.
        private bool IsOnInPathing(string categoryNamespace) => this.pathingBridge.TryGetRawInactive(categoryNamespace, out var inactive) && !inactive;

        // Whether the map the player is on is done. True when that's news.
        private bool RememberHere(int achievementId)
        {
            if (this.isDoneOn is null)
            {
                return false;
            }

            var done = this.DonePartsHere(achievementId) != Nothing;

            lock (this.choicesLock)
            {
                return this.NoteDone(achievementId, this.doneMap, done);
            }
        }

        // Hidden by something else than a switch, or done by the API: the next time it's shown starts with no map done.
        private bool ForgetWhatIsNotShown()
        {
            List<int> ids;

            lock (this.choicesLock)
            {
                ids = this.doneMaps.Keys.ToList();
            }

            var gone = ids.Where(id => this.huntService.IsFinished(id) || !(this.achievementTrackerService.IsBeingTracked(id) || this.huntService.IsRevealed(id))).ToList();
            gone.ForEach(this.ForgetMaps);
            return gone.Count > 0;
        }

        // A pack can be loaded or unloaded in Pathing at any time. One category per pack tells, but for a reload, when its files can be new.
        private void LookAtPacks(IEnumerable<int> shown)
        {
            if (!this.pathingBridge.IsTreeReady)
            {
                this.packsReloaded = true;
                return;
            }

            lock (this.choicesLock)
            {
                if (this.packsReloaded)
                {
                    foreach (var state in this.routes.Values)
                    {
                        state.Choice = null;
                    }

                    this.packsReloaded = false;
                    return;
                }

                foreach (var state in shown.Select(this.StateOf).Where(s => s?.Choice != null))
                {
                    if (state.Packs.OnePerPack.Any(ns => this.IsInPathing(ns) != state.KnownNamespaces.Contains(ns)))
                    {
                        state.Choice = null;
                    }
                }
            }
        }

        // True when something changed in Pathing, or the player asked for a map there.
        private bool ReconcileBoxes(IReadOnlyCollection<int> shown)
        {
            var changes = new List<string>();
            var asked = false;

            // All of them before anything is switched: what one route turns off can be a parent in another's pack.
            foreach (var id in shown.Where(this.huntService.IsFirstLook))
            {
                this.PassOverWhatIsOff(id);
            }

            foreach (var id in shown.OrderBy(id => id))
            {
                var change = this.huntService.Reconcile(id, this.clicked.Contains(id));

                if (!change.Looked)
                {
                    continue;
                }

                _ = this.clicked.Remove(id);
                var on = change.TurnedOn;
                var off = change.TurnedOff;

                if (change.TickedAgain.Count > 0)
                {
                    asked = true;
                    this.ShowAgain(id, change.TickedAgain);
                    change = this.huntService.Reconcile(id);
                    on += change.TurnedOn;
                    off += change.TurnedOff;
                }

                if (on + off > 0)
                {
                    changes.Add($"{id} ({(off == 0 ? $"{on} on" : on == 0 ? $"{off} off" : $"{on} on, {off} off")})");
                }
            }

            this.clicked.IntersectWith(shown);

            if (changes.Count > 0)
            {
                this.log?.Invoke($"On map {this.doneMap}, categories switched in Pathing for what's left: {string.Join(", ", changes)}");
            }

            return asked || changes.Count > 0;
        }

        // After a start. Someone who unticked one of two packs by hand keeps the other one: what's off isn't turned on, so choosing it would
        // leave nothing. The same when a better pack was added meanwhile.
        private void PassOverWhatIsOff(int achievementId)
        {
            var on = this.Wanted(achievementId);
            var asDone = new HashSet<string>(this.huntService.UntickedAsDone.Values.SelectMany(v => v), StringComparer.OrdinalIgnoreCase);

            lock (this.choicesLock)
            {
                var state = this.StateOf(achievementId);

                if (state is null)
                {
                    return;
                }

                var off = state.Packs.OffBesideAnother(on, this.IsInPathing, ns => RouteNeeds.WithParents(ns).All(p => asDone.Contains(p) || this.IsOnInPathing(p)));

                // Only what would be chosen: another one may be needed once this one is gone.
                var without = new HashSet<(string Pack, RouteParts Kind)>();
                List<(string Pack, RouteParts Kind)> next;

                do
                {
                    var choice = state.Packs.Choose(this.IsInPathing, without);
                    next = off.Where(p => choice.Takes(p.Pack, p.Kind)).ToList();
                    without.UnionWith(next);
                }
                while (next.Count > 0);

                if (without.Count > 0)
                {
                    this.passedOver[achievementId] = without;
                    state.Choice = null;
                }
            }
        }

        // The player ticked what Wisp had unticked because its maps were done: it shows on those maps, as with a click on Show.
        private void ShowAgain(int achievementId, IEnumerable<string> categories)
        {
            var on = this.Wanted(achievementId);

            lock (this.choicesLock)
            {
                var packs = this.StateOf(achievementId)?.Packs;

                if (packs is null || !this.doneMaps.TryGetValue(achievementId, out var maps))
                {
                    return;
                }

                foreach (var (ns, map) in categories.SelectMany(ns => maps.Select(m => (ns, m))))
                {
                    var parts = packs.KindsOn(map, ns) & on;

                    if (parts == Nothing)
                    {
                        continue;
                    }

                    if (!this.shownAgain.TryGetValue((achievementId, map), out var shown))
                    {
                        this.shownAgain[(achievementId, map)] = shown = new ShownAgain();
                    }

                    shown.Parts |= parts;
                }

                this.NeedsChanged(achievementId);
            }
        }

        private sealed class ShownAgain
        {
            public RouteParts Parts { get; set; }

            // The route wasn't on at all before the click.
            public bool SwitchedOn { get; set; }

            public bool WasTracked { get; set; }
        }

        private sealed class RouteState
        {
            public RouteState(RoutePacks packs, int version)
            {
                this.Packs = packs;
                this.Version = version;
            }

            public RoutePacks Packs { get; }

            // Null when it has to be made again, with Needs.
            public PackChoice Choice { get; set; }

            // Made while Pathing's categories couldn't be read.
            public bool IsGuess { get; set; }

            public HashSet<string> KnownNamespaces { get; set; }

            // Another number for every choice.
            public int Version { get; set; }

            // For On. Null when the maps that are done changed since.
            public RouteNeeds Needs { get; set; }

            public RouteParts On { get; set; }
        }
    }
}
