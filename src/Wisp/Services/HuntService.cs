using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Models.Markers;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // Phase 16, reworked for 0.12.25's Pack items setting (docs/PACK-ITEMS-DESIGN.md): owns every change Wisp makes
    // to Pathing's categories. Two records with the same shape and revert rule, both persisted:
    // enabledNamespacesByAchievementId for tracked achievements in Tracked mode (Storage.HuntEnabledNamespaces), and
    // peekNamespacesByAchievementId for reveals, the "show me this one" click (Storage.PackItemsRevealed). A record
    // holds only what Wisp turned on, so whatever the user had on is never turned off. A reveal lasts until it's
    // hidden, the achievement is untracked or done, or the mode goes to Leave alone; map changes and restarts keep it.
    //
    // 0.35.0: a route needs some of its categories (Needs), and which ones changes. Reconcile follows that, by the same rule.
    public class HuntService : IHuntService
    {
        private readonly IPathingBridge pathingBridge;
        private readonly IMarkerPackIndexService markerPackIndexService;
        private readonly IAchievementTrackerService achievementTrackerService;
        private readonly IMapChangedSource mapChangedSource;
        private readonly Func<PackItemsMode> mode;
        private readonly Action<string> logDebug;
        private readonly Action<string> logInfo;

        // Reached from the UI thread (clicks, the setting) and threadpool continuations (map change, pack index
        // rebuild). Every entry point takes this lock -- an unsynchronised Dictionary corrupts rather than throwing,
        // and the revert bookkeeping is the one piece of state that leaves Pathing categories stuck on when it goes
        // wrong.
        private readonly object stateLock = new object();
        private readonly Dictionary<int, List<string>> enabledNamespacesByAchievementId = new Dictionary<int, List<string>>();
        private readonly Dictionary<int, List<string>> peekNamespacesByAchievementId = new Dictionary<int, List<string>>();

        // Reveals the user hid (or that finished) whose revert failed: still in the peek record so it's retried, but
        // no longer shown as revealed.
        private readonly HashSet<int> pendingHides = new HashSet<int>();

        // 0.12.25: tracked ids get one apply pass once Pathing and the pack index are both ready, for anything tracked
        // (or restored) before then. Only once, so a route the user turned off in Pathing isn't forced back on.
        private bool initialApplyDone;

        // 0.19.9: the loaded records are routes left on when Blish closed (or crashed) with HuntRevertOnUnload on. They're
        // turned off once Pathing has its packs, before anything is applied.
        private bool lastSessionOwed;

        // 0.19.10: a revert waits because Pathing is loading; SettleLastSession retries it.
        private bool revertDeferred;

        // 0.21.0: a character switch lands while Pathing loads the new map, when a change can be lost. Tracked routes and reveals
        // that couldn't be shown then; SettleLastSession shows them.
        private readonly HashSet<int> trackedOwed = new HashSet<int>();
        private readonly HashSet<int> revealsOwed = new HashSet<int>();

        // 0.21.0: tracked routes whose record holds only what another route handed over (IsNamespaceStillNeeded). The rest of
        // such a route may still be off, so the record doesn't mean it was applied.
        private readonly HashSet<int> handedOver = new HashSet<int>();

        // 0.24.0: done and still tracked, such as a weekly in All characters: tracking doesn't show its route.
        private readonly HashSet<int> finished = new HashSet<int>();

        // 0.22.0: a Pathing profile is being swapped (PathingProfileService). Until ReleaseRoutes nothing is turned on; it's owed.
        private bool held;

        // 0.35.0: what each route needed when it was last turned on or looked at in this session. A category that was needed then and is off
        // now was unticked by the player.
        private readonly Dictionary<int, LastNeeds> lastNeeds = new Dictionary<int, LastNeeds>();

        // By achievement, what's off in Pathing only because its maps are done: it goes back on when one of them opens again. Only what Wisp
        // turned off or never turned on is in it, never what's on for another route: the player can still untick that. TurnOn and TurnOff
        // keep it so for every route. Saved (Storage.UntickedAsDone).
        private readonly Dictionary<int, HashSet<string>> unticked = new Dictionary<int, HashSet<string>>();

        // What Wisp turned off in this session, and not on again.
        private readonly HashSet<string> turnedOff = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Which routes a revert leaves alone when they need the same category.
        private enum Keep
        {
            // Reveals and, in Tracked mode, tracked routes.
            Shown,

            // Everything Wisp turned on is going.
            Nothing,

            // Tracked routes are applied again right after.
            Reveals,
        }

        // Set under the lock when a reveal changes, or a tracked achievement finishes or starts again; RevealsChanged is raised after the lock is released.
        private bool revealsDirty;

        // Packs already reported as not loaded in Pathing this session, so the log line fires once per pack.
        private readonly HashSet<string> loggedUnloadedPacks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public event Action RevealsChanged;

        // Snapshots, not the live dictionaries: PersistenceService.Save walks these while a map change can be
        // mutating them.
        public IReadOnlyDictionary<int, List<string>> HuntEnabledNamespaces
        {
            get
            {
                lock (this.stateLock)
                {
                    return this.enabledNamespacesByAchievementId.ToDictionary(kv => kv.Key, kv => new List<string>(kv.Value));
                }
            }
        }

        public IReadOnlyDictionary<int, List<string>> PackItemsRevealed
        {
            get
            {
                lock (this.stateLock)
                {
                    return this.peekNamespacesByAchievementId.ToDictionary(kv => kv.Key, kv => new List<string>(kv.Value));
                }
            }
        }

        public IReadOnlyCollection<int> ShownRoutes
        {
            get
            {
                var current = this.mode();
                if (current == PackItemsMode.LeaveAlone)
                {
                    return Array.Empty<int>();
                }

                lock (this.stateLock)
                {
                    return this.ShownIds(current == PackItemsMode.Tracked);
                }
            }
        }

        // Caller holds stateLock.
        private HashSet<int> ShownIds(bool withTracked)
        {
            var ids = new HashSet<int>(this.peekNamespacesByAchievementId.Keys.Where(id => !this.pendingHides.Contains(id)));

            if (withTracked)
            {
                ids.UnionWith(this.achievementTrackerService.ActiveAchievements.Where(id => !this.finished.Contains(id)));
            }

            return ids;
        }

        public bool CanPeek => this.mode() != PackItemsMode.LeaveAlone && this.pathingBridge.IsAvailable;

        // In Tracked mode a tracked achievement's routes are already Wisp's to show, so there's nothing to reveal.
        public bool CanReveal(int achievementId)
            => this.CanPeek && !this.IsTrackedRoute(achievementId);

        public Func<int, RouteNeeds> Needs { get; set; }

        // Null without a route. Caller holds stateLock.
        private RouteNeeds NeedsOf(int achievementId)
            => !this.markerPackIndexService.TryGet(achievementId, out AchievementRoute route) ? null
                : this.Needs is null ? RouteNeeds.All(route)
                : this.Needs(achievementId);

        public bool IsShownByTracking(int achievementId)
            => this.CanPeek
                && this.IsTrackedRoute(achievementId)
                && this.markerPackIndexService.TryGet(achievementId, out AchievementRoute route)
                && (this.IsOffByWisp(achievementId)
                    || route.Objectives.Select(o => o.Namespace).Where(ns => !string.IsNullOrEmpty(ns)).Distinct(StringComparer.OrdinalIgnoreCase).Any(this.IsOnInPathing));

        // Nothing of a route has to be on for it to be Wisp's to show: its maps are done, or its parts are switched off.
        private bool IsOffByWisp(int achievementId)
        {
            lock (this.stateLock)
            {
                if (this.unticked.ContainsKey(achievementId))
                {
                    return true;
                }

                if (this.finished.Contains(achievementId) || !(this.lastNeeds.ContainsKey(achievementId) || this.enabledNamespacesByAchievementId.ContainsKey(achievementId)))
                {
                    return false;
                }

                var needs = this.NeedsOf(achievementId);
                return needs != null && needs.Known && needs.IsSwitchedOff;
            }
        }

        // The category and every parent on, by their own state (the evaluated view lags a burst of writes by up to 100 ms).
        private bool IsOnInPathing(string categoryNamespace)
            => RouteNeeds.WithParents(categoryNamespace).All(ns => this.pathingBridge.TryGetRawInactive(ns, out var inactive) && !inactive);

        public bool IsTrackedRoute(int achievementId)
            => this.mode() == PackItemsMode.Tracked && this.achievementTrackerService.IsBeingTracked(achievementId);

        public bool IsFinished(int achievementId)
        {
            lock (this.stateLock)
            {
                return this.finished.Contains(achievementId);
            }
        }

        public bool IsRevealed(int achievementId)
        {
            lock (this.stateLock)
            {
                return this.IsRevealedLocked(achievementId) || this.revealsOwed.Contains(achievementId);
            }
        }

        // Blish-free so the test project can link it. The mode is read through a Func and a change is pushed in with
        // ModeChanged by whoever owns the setting (Module); logging goes through two Actions.
        public HuntService(IPathingBridge pathingBridge, IMarkerPackIndexService markerPackIndexService, IAchievementTrackerService achievementTrackerService, IMapChangedSource mapChangedSource, Func<PackItemsMode> mode, Action<string> logDebug, Action<string> logInfo)
        {
            this.pathingBridge = pathingBridge;
            this.markerPackIndexService = markerPackIndexService;
            this.achievementTrackerService = achievementTrackerService;
            this.mapChangedSource = mapChangedSource;
            this.mode = mode;
            this.logDebug = logDebug ?? (_ => { });
            this.logInfo = logInfo ?? (_ => { });

            this.achievementTrackerService.AchievementTracked += this.OnAchievementTracked;
            this.achievementTrackerService.AchievementUntracked += this.OnAchievementUntracked;
            this.mapChangedSource.Changed += this.OnMapChanged;
            this.markerPackIndexService.Changed += this.OnPackIndexChanged;
        }

        // Restores the persisted bookkeeping only -- never touches Pathing here. Pathing persists its own category
        // state, so with HuntRevertOnUnload off, routes stay on across a restart, and a reveal open at shutdown comes
        // back as a reveal, so it can still be hidden. With it on, revertFirst makes SettleLastSession turn off whatever
        // the records still hold: Pathing doesn't save what's changed while Blish closes, so it can't be done then.
        // handShown (0.21.0) is RevealedIds as it was saved: a record that isn't in it was being hidden, and one in it without a
        // record was still to be shown. Null in older files: every record is a reveal.
        public void Load(IReadOnlyDictionary<int, List<string>> huntEnabledNamespaces, IReadOnlyDictionary<int, List<string>> packItemsRevealed, bool revertFirst = false, IReadOnlyCollection<int> handShown = null, IReadOnlyDictionary<int, List<string>> untickedAsDone = null)
        {
            lock (this.stateLock)
            {
                foreach (var entry in untickedAsDone ?? new Dictionary<int, List<string>>())
                {
                    if (entry.Value?.Count > 0)
                    {
                        this.unticked[entry.Key] = new HashSet<string>(entry.Value, StringComparer.OrdinalIgnoreCase);
                    }
                }

                foreach (var entry in huntEnabledNamespaces ?? new Dictionary<int, List<string>>())
                {
                    this.enabledNamespacesByAchievementId[entry.Key] = new List<string>(entry.Value ?? new List<string>());
                }

                foreach (var entry in packItemsRevealed ?? new Dictionary<int, List<string>>())
                {
                    this.peekNamespacesByAchievementId[entry.Key] = new List<string>(entry.Value ?? new List<string>());

                    if (revertFirst || (handShown != null && !handShown.Contains(entry.Key)))
                    {
                        _ = this.pendingHides.Add(entry.Key);
                    }
                }

                if (!revertFirst)
                {
                    this.revealsOwed.UnionWith((handShown ?? Array.Empty<int>()).Where(id => !this.peekNamespacesByAchievementId.ContainsKey(id)));
                }

                // Turned off while Pathing was away or loading, and still on when Blish closed.
                this.revertDeferred = this.pendingHides.Count > 0 || this.enabledNamespacesByAchievementId.Keys.Any(id => !this.achievementTrackerService.IsBeingTracked(id));

                this.lastSessionOwed = revertFirst && (this.enabledNamespacesByAchievementId.Count > 0 || this.peekNamespacesByAchievementId.Count > 0);
            }
        }

        public void SettleLastSession()
        {
            this.Locked(() =>
            {
                if (this.lastSessionOwed && this.RevertLastSession())
                {
                    this.EnsureInitialApply();
                }

                // With the pack index too, which says what the routes still shown need.
                if (this.revertDeferred && this.CanShowRoutes && !this.MustWaitToRevert())
                {
                    this.revertDeferred = false;
                    this.RetryPendingReverts();
                    this.revealsDirty = true;
                }

                this.EnsureInitialApply();
                this.ShowOwed();
            });
        }

        // Pathing answers before it has read its packs (its category tree comes with the first map), but turns nothing on then.
        private bool CanShowRoutes => this.pathingBridge.IsAvailable && this.pathingBridge.IsTreeReady && this.markerPackIndexService.Ready;

        // Caller holds stateLock.
        private void ShowOwed()
        {
            if (this.trackedOwed.Count == 0 && this.revealsOwed.Count == 0)
            {
                return;
            }

            // On Leave alone they stay owed, so a character visited then keeps its routes for later.
            if (this.held || this.MustWaitToRevert() || !this.CanPeek || !this.CanShowRoutes)
            {
                return;
            }

            var tracked = this.trackedOwed.ToList();
            this.trackedOwed.Clear();

            foreach (var id in tracked)
            {
                if (this.IsTrackedRoute(id))
                {
                    this.ApplyForAchievement(id);
                    this.revealsDirty = true;
                }
            }

            // One whose pack is gone stays owed, in case the pack comes back.
            foreach (var id in this.revealsOwed.Where(id => this.markerPackIndexService.TryGet(id, out _)).ToList())
            {
                _ = this.revealsOwed.Remove(id);
                this.PeekLocked(id);
            }
        }

        public IReadOnlyCollection<int> RevealedIds
        {
            get
            {
                lock (this.stateLock)
                {
                    return new HashSet<int>(this.ShownIds(withTracked: false).Concat(this.revealsOwed));
                }
            }
        }

        public void ReplaceReveals(IReadOnlyCollection<int> achievementIds)
        {
            this.Locked(() =>
            {
                // 0.28.0: a profile is being swapped, and what stayed on for these is among the tracked ones (ForgetRoutes), as in Hide.
                foreach (var id in this.revealsOwed.Except(achievementIds).Where(id => !this.IsTrackedRoute(id)).ToList())
                {
                    this.RevertForAchievement(id, this.enabledNamespacesByAchievementId);
                }

                this.revealsOwed.Clear();

                foreach (var id in this.ShownIds(withTracked: false).Except(achievementIds).ToList())
                {
                    this.RevertReveal(id);
                }

                this.revealsOwed.UnionWith(achievementIds.Where(id => !this.IsRevealedLocked(id)));
                this.ShowOwed();
            });
        }

        public void HoldRoutes() => this.Locked(() => this.held = true);

        public IReadOnlyCollection<string> ForgetRoutes(ICollection<string> loaded, IEnumerable<string> turningOff)
        {
            var staying = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            this.Locked(() =>
            {
                // Nothing stays while routes of the last session are still to be turned off.
                var held = this.HeldNamespaces;
                var stillOn = new HashSet<string>(this.lastSessionOwed ? Enumerable.Empty<string>() : turningOff.Where(held.Contains), StringComparer.OrdinalIgnoreCase);
                var records = new Dictionary<int, List<string>>();

                foreach (var shown in this.NeedsOfShownRoutes(this.ShownIds(this.mode() == PackItemsMode.Tracked)))
                {
                    var kept = shown.Value.Categories.Where(stillOn.Contains).ToList();
                    if (kept.Count > 0)
                    {
                        records[shown.Key] = kept;
                        staying.UnionWith(kept);
                    }
                }

                // The profile says how every loaded category goes on from here. One whose pack isn't loaded isn't in the pass,
                // so what Wisp turned on there goes off now.
                foreach (var ns in this.HeldNamespaces.Where(ns => !loaded.Contains(ns)))
                {
                    _ = this.pathingBridge.TrySetInactive(ns, true);
                }

                this.revealsOwed.UnionWith(this.ShownIds(withTracked: false));
                this.trackedOwed.UnionWith(this.achievementTrackerService.ActiveAchievements);
                this.enabledNamespacesByAchievementId.Clear();
                this.peekNamespacesByAchievementId.Clear();
                this.pendingHides.Clear();
                this.handedOver.Clear();

                // What's on for a map that's done is the profile's choice from here on.
                this.lastNeeds.Clear();
                this.unticked.Clear();
                this.lastSessionOwed = false;
                this.revertDeferred = false;
                this.initialApplyDone = true;
                this.revealsDirty = true;

                // Among the tracked ones, a reveal's too: Peek takes it over. handedOver: the rest of the route may still be off.
                foreach (var record in records)
                {
                    this.enabledNamespacesByAchievementId[record.Key] = record.Value;
                    _ = this.handedOver.Add(record.Key);
                }
            });

            return staying;
        }

        public void ReleaseRoutes()
        {
            this.Locked(() =>
            {
                this.held = false;
                this.ShowOwed();
            });
        }

        // Caller holds stateLock. True once nothing is owed. It waits for Pathing's packs, not just its state: loading
        // them rereads the state from disk, which would drop a change made in the middle. A reveal the player clicked
        // since isn't pending any more, so it stays.
        private bool RevertLastSession()
        {
            if (!this.lastSessionOwed)
            {
                return true;
            }

            if (!this.pathingBridge.IsAvailable || !this.pathingBridge.IsTreeReady)
            {
                return false;
            }

            this.lastSessionOwed = false;

            // An empty record is a route that was on already: nothing to turn off. If it needs something that goes off here,
            // RevertForAchievement drops it, and it's applied again with the rest.
            foreach (var id in this.enabledNamespacesByAchievementId.Where(kv => kv.Value.Count > 0).Select(kv => kv.Key).ToList())
            {
                this.RevertForAchievement(id, this.enabledNamespacesByAchievementId, Keep.Reveals);
            }

            foreach (var id in this.pendingHides.ToList())
            {
                this.RevertReveal(id, Keep.Reveals);
            }

            // Tracked routes went off with the rest, so they get their one apply pass (again).
            this.initialApplyDone = false;
            this.revealsDirty = true;
            return true;
        }

        // Takes the lock, runs body, then raises RevealsChanged outside the lock if body changed a reveal.
        private void Locked(Action body)
        {
            bool raise;

            lock (this.stateLock)
            {
                body();
                this.ForgetHiddenRoutes();
                raise = this.revealsDirty;
                this.revealsDirty = false;
            }

            if (raise)
            {
                this.RevealsChanged?.Invoke();
            }
        }

        // "Not loaded" = Pathing's category tree was readable and holds none of the route's namespaces,
        // i.e. the pack isn't enabled in Blish. If the tree can't be read (TryHasCategory false) the
        // answer is Ready, never a guessed hint.
        private readonly Dictionary<int, string> lastLoggedRouteStatus = new Dictionary<int, string>();

        private void LogRouteStatusChange(int achievementId, string status, int namespaceCount, int readable, int found)
        {
            lock (this.stateLock)
            {
                if (this.lastLoggedRouteStatus.TryGetValue(achievementId, out var last) && last == status)
                {
                    return;
                }

                this.lastLoggedRouteStatus[achievementId] = status;
            }

            this.logInfo($"Route status for achievement {achievementId}: {status} (namespaces {namespaceCount}, readable in Pathing {readable}, present {found}).");
        }

        public RouteStatus GetRouteStatus(int achievementId, out string packName)
        {
            packName = null;

            if (!this.markerPackIndexService.TryGet(achievementId, out AchievementRoute route))
            {
                return RouteStatus.Ready;
            }

            if (!this.pathingBridge.IsAvailable)
            {
                return RouteStatus.PathingUnavailable;
            }

            var namespaces = route.Objectives.Select(o => o.Namespace).Where(ns => !string.IsNullOrEmpty(ns)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            var readable = 0;
            var found = 0;

            foreach (var ns in namespaces)
            {
                if (this.pathingBridge.TryHasCategory(ns, out var exists))
                {
                    readable++;

                    if (exists)
                    {
                        found++;
                    }
                }
            }

            // Ready when there is nothing to check, when the tree couldn't be read for some namespace, or when any namespace is present.
            var ready = namespaces.Count == 0 || readable < namespaces.Count || found > 0;
            this.LogRouteStatusChange(achievementId, ready ? "Ready" : "PackNotLoaded", namespaces.Count, readable, found);

            if (ready)
            {
                return RouteStatus.Ready;
            }

            packName = string.Join(", ", route.Packs);

            lock (this.stateLock)
            {
                if (this.loggedUnloadedPacks.Add(packName))
                {
                    this.logInfo($"Route for achievement {achievementId} is in pack \"{packName}\", which Pathing hasn't loaded.");
                }
            }

            return RouteStatus.PackNotLoaded;
        }

        // Idempotent. In Tracked mode a tracked id is already shown, unless its categories were turned off in Pathing's own
        // list since; then this turns them back on (0.20.2). An id whose namespaces
        // are all on already still counts as revealed (an empty record), so the controls flip to "hide".
        public void Peek(int achievementId)
        {
            if (!this.CanPeek)
            {
                return;
            }

            this.Locked(() => this.PeekLocked(achievementId));
        }

        // Caller holds stateLock and has checked CanPeek.
        private void PeekLocked(int achievementId)
        {
            this.EnsureInitialApply();

            // A click while Pathing loads its packs, or while a profile is swapped, is kept for when it's done.
            var wait = this.held || !this.pathingBridge.IsTreeReady;

            if (this.IsTrackedRoute(achievementId))
            {
                _ = this.finished.Remove(achievementId);

                if (wait)
                {
                    _ = this.trackedOwed.Add(achievementId);

                    // It may have a record already; this has ApplyForAchievement turn on the rest.
                    _ = this.handedOver.Add(achievementId);
                    return;
                }

                this.EnableTrackedRoute(achievementId);
                return;
            }

            if (this.IsRevealedLocked(achievementId))
            {
                return;
            }

            if (!this.markerPackIndexService.TryGet(achievementId, out _))
            {
                return;
            }

            if (wait)
            {
                _ = this.revealsOwed.Add(achievementId);
                this.revealsDirty = true;
                return;
            }

            // A record still held for this id (a tracked revert or a hide that failed) has namespaces that are on
            // now; they'd read as active and go unrecorded, so they move into the reveal rather than get lost.
            var record = new List<string>();

            if (this.peekNamespacesByAchievementId.TryGetValue(achievementId, out var pending))
            {
                record.AddRange(pending);
            }

            if (this.enabledNamespacesByAchievementId.TryGetValue(achievementId, out var leftover))
            {
                record.AddRange(leftover);
                _ = this.enabledNamespacesByAchievementId.Remove(achievementId);
            }

            record.AddRange(this.EnableRoute(achievementId));
            this.peekNamespacesByAchievementId[achievementId] = record.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            _ = this.pendingHides.Remove(achievementId);
            _ = this.revealsOwed.Remove(achievementId);
            this.revealsDirty = true;
        }

        public void Hide(int achievementId)
        {
            this.Locked(() =>
            {
                _ = this.revealsOwed.Remove(achievementId);
                this.RevertReveal(achievementId);

                // Hidden while a profile is swapped: what stayed on for it is among the tracked ones (ForgetRoutes).
                if (!this.IsTrackedRoute(achievementId))
                {
                    this.RevertForAchievement(achievementId, this.enabledNamespacesByAchievementId);
                }
            });
        }

        public void RevertForCompletion(int achievementId)
        {
            this.Locked(() =>
            {
                if (this.achievementTrackerService.IsBeingTracked(achievementId) && this.finished.Add(achievementId))
                {
                    this.revealsDirty = true;
                }

                _ = this.revealsOwed.Remove(achievementId);
                this.RevertForAchievement(achievementId, this.enabledNamespacesByAchievementId);
                this.RevertReveal(achievementId);
            });
        }

        public void StartAgain(int achievementId)
        {
            this.Locked(() =>
            {
                if (!this.finished.Remove(achievementId) || !this.IsTrackedRoute(achievementId))
                {
                    return;
                }

                this.revealsDirty = true;

                // As ReleaseRoutes does: now, or once Pathing is ready.
                _ = this.trackedOwed.Add(achievementId);
                this.ShowOwed();
            });
        }

        public void RevertAllForUnload()
        {
            this.Locked(this.RevertAll);
        }

        // 0.12.25: called by the setting's owner. To Off: tracked routes go, reveals stay. To Tracked: every tracked
        // id is applied. To Leave alone: everything Wisp turned on is turned off (its own changes, never the user's).
        public void ModeChanged(PackItemsMode oldMode, PackItemsMode newMode)
        {
            this.Locked(() =>
            {
                _ = this.RevertLastSession();

                // 0.15.1: a card's badge depends on the mode too, even when no reveal changed.
                this.revealsDirty = true;
                this.RetryPendingReverts();

                switch (newMode)
                {
                    case PackItemsMode.Off:
                        foreach (var id in this.enabledNamespacesByAchievementId.Keys.ToList())
                        {
                            this.RevertForAchievement(id, this.enabledNamespacesByAchievementId);
                        }

                        break;

                    case PackItemsMode.Tracked:
                        if (this.held)
                        {
                            this.trackedOwed.UnionWith(this.achievementTrackerService.ActiveAchievements);
                            break;
                        }

                        foreach (var id in this.achievementTrackerService.ActiveAchievements.ToList())
                        {
                            this.ApplyForAchievement(id);
                        }

                        break;

                    case PackItemsMode.LeaveAlone:
                        this.RevertAll();
                        break;
                }
            });
        }

        public IReadOnlyCollection<string> HeldNamespaces
        {
            get
            {
                lock (this.stateLock)
                {
                    return new HashSet<string>(
                        this.enabledNamespacesByAchievementId.Values.Concat(this.peekNamespacesByAchievementId.Values).SelectMany(v => v),
                        StringComparer.OrdinalIgnoreCase);
                }
            }
        }

        // 0.13.0 (docs/NO-SPOILERS-DESIGN.md): a hide pass just turned every category in its scope off, Wisp's routes
        // included. Turn open reveals and, in Tracked mode, tracked routes back on. What this turns on joins the record,
        // so hiding the route later turns it off again (the snapshot has it as "was off" or Restore drops it).
        public void ReapplyAfterHide()
        {
            if (!this.pathingBridge.IsAvailable || this.mode() == PackItemsMode.LeaveAlone)
            {
                return;
            }

            this.Locked(() =>
            {
                _ = this.RevertLastSession();

                // The hide may have turned off what these need; the ones that are on get theirs back below.
                foreach (var id in this.enabledNamespacesByAchievementId.Where(kv => kv.Value.Count == 0).Select(kv => kv.Key).ToList())
                {
                    _ = this.enabledNamespacesByAchievementId.Remove(id);
                }

                foreach (var id in this.peekNamespacesByAchievementId.Keys.ToList())
                {
                    if (!this.pendingHides.Contains(id))
                    {
                        this.peekNamespacesByAchievementId[id] = this.peekNamespacesByAchievementId[id].Concat(this.EnableRoute(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    }
                }

                if (this.mode() != PackItemsMode.Tracked)
                {
                    return;
                }

                foreach (var id in this.achievementTrackerService.ActiveAchievements.ToList())
                {
                    if (this.peekNamespacesByAchievementId.ContainsKey(id) || this.finished.Contains(id))
                    {
                        continue;
                    }

                    this.EnableTrackedRoute(id);
                }
            });
        }

        // Turns on whatever is off now and adds it to what Wisp already holds for the route. Caller holds stateLock.
        private void EnableTrackedRoute(int achievementId)
        {
            var flipped = this.EnableRoute(achievementId);
            if (flipped.Count == 0)
            {
                // 0.22.0: an empty record says the route was on already, so there was nothing to turn on. Without it the next start would turn
                // on what they've turned off in Pathing since.
                if (!this.enabledNamespacesByAchievementId.ContainsKey(achievementId) && this.IsWholeRouteOn(achievementId))
                {
                    this.enabledNamespacesByAchievementId[achievementId] = flipped;
                    this.revealsDirty = true;
                }

                return;
            }

            this.enabledNamespacesByAchievementId[achievementId] = this.enabledNamespacesByAchievementId.TryGetValue(achievementId, out var held)
                ? held.Concat(flipped).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                : flipped;
            this.revealsDirty = true;
        }

        public void DropFromRecords(ICollection<string> namespaces)
        {
            if (namespaces is null || namespaces.Count == 0)
            {
                return;
            }

            var drop = new HashSet<string>(namespaces, StringComparer.OrdinalIgnoreCase);

            this.Locked(() =>
            {
                foreach (var dict in new[] { this.enabledNamespacesByAchievementId, this.peekNamespacesByAchievementId })
                {
                    foreach (var id in dict.Keys.ToList())
                    {
                        // An empty record still says the route was turned on or shown.
                        dict[id] = dict[id].Where(ns => !drop.Contains(ns)).ToList();
                    }
                }

                foreach (var id in this.unticked.Keys.ToList())
                {
                    this.unticked[id].ExceptWith(drop);
                    this.DropIfEmpty(id);
                }
            });
        }

        private void RevertAll()
        {
            this.trackedOwed.Clear();
            this.revealsOwed.Clear();

            foreach (var id in this.enabledNamespacesByAchievementId.Keys.ToList())
            {
                this.RevertForAchievement(id, this.enabledNamespacesByAchievementId, Keep.Nothing);
            }

            foreach (var id in this.peekNamespacesByAchievementId.Keys.ToList())
            {
                this.RevertReveal(id, Keep.Nothing);
            }
        }

        private void OnAchievementTracked(int achievementId)
        {
            this.Locked(() =>
            {
                if (this.held || (this.achievementTrackerService.IsReplacing && (this.MustWaitToRevert() || !this.CanShowRoutes)))
                {
                    _ = this.trackedOwed.Add(achievementId);
                    return;
                }

                this.EnsureInitialApply();

                if (this.mode() == PackItemsMode.Tracked)
                {
                    this.ApplyForAchievement(achievementId);
                }
            });
        }

        private void OnAchievementUntracked(int achievementId)
        {
            // 0.19.10: a route the player showed goes too (operator, 2026-12-23); before that it stayed until hidden.
            this.Locked(() =>
            {
                _ = this.finished.Remove(achievementId);
                _ = this.revealsOwed.Remove(achievementId);
                this.RevertForAchievement(achievementId, this.enabledNamespacesByAchievementId);
                this.RevertReveal(achievementId);
            });
        }

        private void OnMapChanged()
        {
            this.Locked(() =>
            {
                this.RetryPendingReverts();
                this.EnsureInitialApply();
            });
        }

        private void OnPackIndexChanged()
        {
            this.Locked(this.EnsureInitialApply);
        }

        // Caller holds stateLock.
        private void EnsureInitialApply()
        {
            _ = this.RevertLastSession();

            if (this.held || this.initialApplyDone || !this.CanShowRoutes)
            {
                return;
            }

            this.initialApplyDone = true;

            if (this.mode() != PackItemsMode.Tracked)
            {
                return;
            }

            foreach (var id in this.achievementTrackerService.ActiveAchievements.ToList())
            {
                this.ApplyForAchievement(id);
            }

            this.revealsDirty = true;
        }

        private bool IsRevealedLocked(int achievementId)
            => this.peekNamespacesByAchievementId.ContainsKey(achievementId) && !this.pendingHides.Contains(achievementId);

        // Tracking an achievement that's currently revealed takes over the reveal's record (moves it to the tracked
        // one) instead of re-evaluating from scratch -- a re-evaluation would find those namespaces already active and
        // (correctly, per the rule) not record them, which would leave them stuck on once it's later untracked. An id
        // that already has a tracked record keeps it.
        private void ApplyForAchievement(int achievementId)
        {
            if (!this.pathingBridge.IsAvailable || this.finished.Contains(achievementId))
            {
                return;
            }

            if (this.enabledNamespacesByAchievementId.ContainsKey(achievementId))
            {
                if (this.handedOver.Remove(achievementId))
                {
                    this.EnableTrackedRoute(achievementId);
                }

                return;
            }

            if (this.peekNamespacesByAchievementId.TryGetValue(achievementId, out var peeked))
            {
                if (peeked.Count > 0)
                {
                    this.enabledNamespacesByAchievementId[achievementId] = peeked;
                }

                _ = this.peekNamespacesByAchievementId.Remove(achievementId);
                _ = this.pendingHides.Remove(achievementId);
                this.revealsDirty = true;

                if (peeked.Count > 0)
                {
                    return;
                }
            }

            this.EnableTrackedRoute(achievementId);
        }

        // Caller holds stateLock. Every category the route needs is on, by its own state.
        private bool IsWholeRouteOn(int achievementId)
        {
            var needs = this.NeedsOf(achievementId);
            return needs != null && needs.Known && needs.Categories.All(ns => this.pathingBridge.TryGetRawInactive(ns, out var inactive) && !inactive);
        }

        // Turns on all the route needs, parents first, also what the player unticked before; returns what Wisp actually flipped.
        private List<string> EnableRoute(int achievementId)
        {
            var needs = this.NeedsOf(achievementId);

            if (needs is null)
            {
                return new List<string>();
            }

            var last = new LastNeeds();
            var flipped = this.TurnOn(achievementId, needs, last, all: true, out var failed);

            if (flipped.Count > 0)
            {
                this.logDebug($"Pack items: on {achievementId} — enabled {flipped.Count} categories ({string.Join(", ", flipped.Take(3))}{(flipped.Count > 3 ? "…" : "")}).");
            }

            this.NoteResting(achievementId, needs, last, Array.Empty<string>());

            // Not settled: what it already held may be more than it needs.
            this.lastNeeds[achievementId] = new LastNeeds { Needs = null, Needed = Without(needs.Categories, failed), Resting = Without(needs.Resting.Where(this.IsInPathing), failed) };
            return flipped;
        }

        // Caller holds stateLock. What wasn't needed before goes on, parents first. What was, or rested without Wisp having unticked it, and is
        // off now is the player's choice, unless all. failed is what couldn't be written or read.
        private List<string> TurnOn(int achievementId, RouteNeeds needs, LastNeeds last, bool all, out HashSet<string> failed)
        {
            var flipped = new List<string>();
            failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var ns in needs.Categories)
            {
                if (last.Needed.Contains(ns))
                {
                    continue;
                }

                // 0.13.0: the category's own state, not Pathing's evaluated view. The evaluated view lags a burst
                // of writes (a hide pass) by up to 100 ms, and it reads a leaf as off when only its parent is, which
                // made Wisp record (and later turn off) a leaf the player had on. Every inactive ancestor is walked
                // anyway, so the raw state is enough to make the leaf visible.
                if (!this.pathingBridge.TryGetRawInactive(ns, out var inactive))
                {
                    _ = failed.Add(ns);
                }
                else if (!inactive)
                {
                    _ = last.LeftOff.Remove(ns);
                }
                else if (all || !(last.LeftOff.Contains(ns) || (last.Resting.Contains(ns) && !this.IsUnticked(achievementId, ns))))
                {
                    if (this.pathingBridge.TrySetInactive(ns, false))
                    {
                        flipped.Add(ns);
                        _ = this.turnedOff.Remove(ns);
                        _ = last.LeftOff.Remove(ns);
                        this.ForgetUnticked(ns);
                    }
                    else
                    {
                        _ = failed.Add(ns);
                    }
                }
            }

            return flipped;
        }

        // Caller holds stateLock. A route can have stopped needing it without having been looked at since: that it's off isn't the player's
        // doing then.
        private bool TurnOff(string ns)
        {
            // The player did already.
            if (this.pathingBridge.TryGetRawInactive(ns, out var inactive) && inactive)
            {
                return true;
            }

            if (!this.pathingBridge.TrySetInactive(ns, true))
            {
                return false;
            }

            _ = this.turnedOff.Add(ns);

            foreach (var last in this.lastNeeds)
            {
                if (last.Value.Needed.Remove(ns))
                {
                    last.Value.Needs = null;
                }

                if (last.Value.Resting.Contains(ns))
                {
                    _ = this.UntickedOf(last.Key).Add(ns);
                }
            }

            return true;
        }

        private void ForgetUnticked(string ns)
        {
            foreach (var id in this.unticked.Where(kv => kv.Value.Contains(ns)).Select(kv => kv.Key).ToList())
            {
                _ = this.unticked[id].Remove(ns);
                this.DropIfEmpty(id);
            }
        }

        private HashSet<string> UntickedOf(int achievementId)
        {
            if (!this.unticked.TryGetValue(achievementId, out var own))
            {
                this.unticked[achievementId] = own = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }

            return own;
        }

        private bool IsInPathing(string ns) => this.pathingBridge.TryGetRawInactive(ns, out _);

        private static HashSet<string> Without(IEnumerable<string> categories, HashSet<string> left)
            => new HashSet<string>(categories.Where(ns => !left.Contains(ns)), StringComparer.OrdinalIgnoreCase);

        private bool IsUnticked(int achievementId, string ns) => this.unticked.TryGetValue(achievementId, out var own) && own.Contains(ns);

        private bool IsHeld(string ns)
            => this.enabledNamespacesByAchievementId.Values.Concat(this.peekNamespacesByAchievementId.Values).Any(r => r.Contains(ns, StringComparer.OrdinalIgnoreCase));

        public IReadOnlyDictionary<int, List<string>> UntickedAsDone
        {
            get
            {
                lock (this.stateLock)
                {
                    return this.unticked.ToDictionary(kv => kv.Key, kv => kv.Value.ToList());
                }
            }
        }

        // Caller holds stateLock. Which of the categories whose maps are done go back on with the map: what Wisp turned off now, and what was
        // never on because the map was done already. What's still on for another route is added when Wisp turns it off (TurnOff).
        private void NoteResting(int achievementId, RouteNeeds needs, LastNeeds last, ICollection<string> wentOff)
        {
            var own = this.UntickedOf(achievementId);

            // What Pathing doesn't know right now is kept: its pack may come back.
            _ = own.RemoveWhere(ns => !needs.Resting.Contains(ns) && this.IsInPathing(ns));
            own.UnionWith(wentOff.Where(needs.Resting.Contains));
            own.UnionWith(needs.Resting.Where(ns => !last.Resting.Contains(ns) && !last.Needed.Contains(ns) && !last.LeftOff.Contains(ns)
                && this.pathingBridge.TryGetRawInactive(ns, out var inactive) && inactive));

            this.DropIfEmpty(achievementId);
        }

        private void DropIfEmpty(int achievementId)
        {
            if (this.unticked.TryGetValue(achievementId, out var own) && own.Count == 0)
            {
                _ = this.unticked.Remove(achievementId);
            }
        }

        // Caller holds stateLock. Shown again later, a route starts from scratch.
        private void ForgetHiddenRoutes()
        {
            if (this.lastNeeds.Count == 0 && this.unticked.Count == 0)
            {
                return;
            }

            var shown = this.ShownIds(this.mode() == PackItemsMode.Tracked);

            foreach (var id in this.lastNeeds.Keys.Concat(this.unticked.Keys).Where(id => !shown.Contains(id)).ToList())
            {
                _ = this.lastNeeds.Remove(id);
                _ = this.unticked.Remove(id);
            }
        }

        // Caller holds stateLock. The records the route's is in, or null while it can't be changed or is still to be turned on.
        private Dictionary<int, List<string>> RecordsToReconcile(int achievementId)
        {
            if (this.held || this.MustWaitToRevert() || !this.CanPeek || !this.CanShowRoutes)
            {
                return null;
            }

            var records = this.IsRevealedLocked(achievementId) ? this.peekNamespacesByAchievementId
                : this.IsTrackedRoute(achievementId) && !this.finished.Contains(achievementId) && !this.trackedOwed.Contains(achievementId) ? this.enabledNamespacesByAchievementId
                : null;

            return records != null && (records.ContainsKey(achievementId) || this.lastNeeds.ContainsKey(achievementId)) ? records : null;
        }

        public bool IsFirstLook(int achievementId)
        {
            lock (this.stateLock)
            {
                return !this.lastNeeds.ContainsKey(achievementId) && this.RecordsToReconcile(achievementId) != null;
            }
        }

        public bool IsOffByPlayer(string categoryNamespace)
        {
            lock (this.stateLock)
            {
                return RouteNeeds.WithParents(categoryNamespace).Any(ns => this.pathingBridge.TryGetRawInactive(ns, out var inactive) && inactive
                    && !this.turnedOff.Contains(ns) && !this.unticked.Values.Any(own => own.Contains(ns)));
            }
        }

        public RouteChange Reconcile(int achievementId, bool clicked = false)
        {
            var change = new RouteChange();

            this.Locked(() =>
            {
                var records = this.RecordsToReconcile(achievementId);
                var needs = records is null ? null : this.NeedsOf(achievementId);

                if (needs is null)
                {
                    return;
                }

                change.Looked = true;

                // After a start it's taken to be on as it should be: what isn't was unticked by the player. Not what Wisp turned off for
                // another route since the start, or what it had unticked because the maps were done, when one has opened since.
                if (!this.lastNeeds.TryGetValue(achievementId, out var last))
                {
                    // Nor what's from another pack than the ones it had on, when one of those is gone.
                    var had = (records.TryGetValue(achievementId, out var saved) ? saved : Enumerable.Empty<string>())
                        .Concat(this.unticked.TryGetValue(achievementId, out var off) ? off : Enumerable.Empty<string>())
                        .ToList();
                    var packs = had.All(this.IsInPathing) ? null : new HashSet<string>(had.Select(RoutePacks.PackOf), StringComparer.OrdinalIgnoreCase);
                    bool WasThere(string ns) => packs is null || packs.Contains(RoutePacks.PackOf(ns));

                    last = new LastNeeds
                    {
                        Needed = Without(needs.Categories.Where(ns => WasThere(ns) && !this.IsUnticked(achievementId, ns)), this.turnedOff),
                        Resting = Without(needs.Resting.Where(WasThere), this.turnedOff),
                    };
                }

                this.FindTickedAgain(achievementId, needs, change.TickedAgain);

                if (ReferenceEquals(needs, last.Needs))
                {
                    return;
                }

                var hasRecord = records.TryGetValue(achievementId, out var record);
                var before = this.unticked.TryGetValue(achievementId, out var own) ? own.ToList() : new List<string>();
                var leftOff = last.Needed.Where(ns => !needs.Has(ns) && this.pathingBridge.TryGetRawInactive(ns, out var inactive) && inactive).ToList();
                var flipped = this.TurnOn(achievementId, needs, last, clicked, out var failed);
                last.LeftOff.UnionWith(leftOff);

                var kept = (record ?? new List<string>()).Where(needs.Has).Concat(flipped).ToList();
                var wentOff = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var pending = false;
                var others = this.NeedsOfOtherShownRoutes(achievementId, Keep.Shown);

                foreach (var ns in (record ?? new List<string>()).Where(ns => !needs.Has(ns)).ToList())
                {
                    if (!this.pathingBridge.TryGetRawInactive(ns, out var inactive))
                    {
                        // Its pack isn't loaded: nothing of it shows, and there's no box to untick.
                        kept.Add(ns);
                    }
                    else if (inactive)
                    {
                        // The player unticked it.
                    }
                    else if (this.IsNamespaceStillNeeded(ns, achievementId, others))
                    {
                        // The other route has it from here on.
                    }
                    else if (this.TurnOff(ns))
                    {
                        _ = wentOff.Add(ns);
                    }
                    else
                    {
                        kept.Add(ns);
                        pending = true;
                    }
                }

                if (hasRecord || flipped.Count > 0 || this.IsWholeRouteOn(achievementId))
                {
                    records[achievementId] = kept.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                }

                if (wentOff.Count > 0)
                {
                    this.DropEmptyRecords(wentOff);
                }

                this.NoteResting(achievementId, needs, last, wentOff);

                // What Pathing doesn't know right now stays as it was: its pack may come back.
                var needed = Without(needs.Categories, failed);
                needed.UnionWith(last.Needed.Where(ns => !needs.Has(ns) && !this.IsInPathing(ns)));
                var resting = Without(needs.Resting.Where(this.IsInPathing), failed);
                resting.UnionWith(last.Resting.Where(ns => !needs.Has(ns) && !this.IsInPathing(ns)));

                // Without Needs the next look tries again.
                this.lastNeeds[achievementId] = new LastNeeds { Needs = pending || failed.Count > 0 ? null : needs, Needed = needed, Resting = resting, LeftOff = last.LeftOff };
                change.TurnedOn = flipped.Count;
                change.TurnedOff = wentOff.Count;

                // To be saved.
                if (flipped.Count > 0 || wentOff.Count > 0
                    || hasRecord != records.TryGetValue(achievementId, out var after) || after?.Count != record?.Count
                    || !new HashSet<string>(before).SetEquals(this.unticked.TryGetValue(achievementId, out own) ? own : Enumerable.Empty<string>()))
                {
                    this.revealsDirty = true;
                }
            });

            return change;
        }

        // Caller holds stateLock. On though Wisp turned it off and no route holds it: that's the player.
        private void FindTickedAgain(int achievementId, RouteNeeds needs, List<string> found)
        {
            if (!this.unticked.TryGetValue(achievementId, out var own))
            {
                return;
            }

            foreach (var ns in own.Where(ns => this.pathingBridge.TryGetRawInactive(ns, out var inactive) && !inactive && !this.IsHeld(ns)).ToList())
            {
                if (needs.RestingLeaves.Contains(ns))
                {
                    found.Add(ns);
                }

                _ = own.Remove(ns);
                this.revealsDirty = true;
            }

            this.DropIfEmpty(achievementId);
        }

        // Caller holds stateLock.
        private void RevertReveal(int achievementId, Keep keep = Keep.Shown)
        {
            if (!this.peekNamespacesByAchievementId.ContainsKey(achievementId))
            {
                return;
            }

            var wasShown = !this.pendingHides.Contains(achievementId);
            this.RevertForAchievement(achievementId, this.peekNamespacesByAchievementId, keep);

            if (this.peekNamespacesByAchievementId.ContainsKey(achievementId))
            {
                _ = this.pendingHides.Add(achievementId);
            }
            else
            {
                _ = this.pendingHides.Remove(achievementId);
            }

            if (wasShown)
            {
                this.revealsDirty = true;
            }
        }

        // Phase 56 (review item 8): a namespace only leaves the record once Pathing actually turned it off; what's
        // left is retried by RetryPendingReverts on the next map change or mode change.
        private void RevertForAchievement(int achievementId, Dictionary<int, List<string>> source, Keep keep = Keep.Shown)
        {
            if (!source.TryGetValue(achievementId, out var namespaces))
            {
                return;
            }

            // An empty record has nothing to turn off, so it needn't wait.
            if (namespaces.Count > 0 && this.MustWaitToRevert())
            {
                this.revertDeferred = true;
                return;
            }

            var stillPending = new List<string>();
            var wentOff = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var shownRoutes = this.NeedsOfOtherShownRoutes(achievementId, keep);

            foreach (var ns in namespaces)
            {
                if (this.IsNamespaceStillNeeded(ns, achievementId, shownRoutes))
                {
                    continue;
                }

                if (this.TurnOff(ns))
                {
                    _ = wentOff.Add(ns);
                }
                else
                {
                    stillPending.Add(ns);
                }
            }

            if (wentOff.Count > 0)
            {
                this.DropEmptyRecords(wentOff);
            }

            if (stillPending.Count == 0)
            {
                _ = source.Remove(achievementId);

                if (source == this.enabledNamespacesByAchievementId)
                {
                    _ = this.handedOver.Remove(achievementId);
                }
            }
            else
            {
                source[achievementId] = stillPending;
                this.logDebug($"Pack items: {stillPending.Count} categorie(s) for {achievementId} couldn't be turned off (Pathing unavailable); will retry.");
            }
        }

        // Caller holds stateLock. A tracked route with an empty record was on already when it was applied. Once Wisp turns off
        // something it needs, that no longer holds: without the record the next apply pass turns it on again. When the route
        // isn't known (its pack isn't indexed), it might need it.
        private void DropEmptyRecords(HashSet<string> wentOff)
        {
            foreach (var id in this.enabledNamespacesByAchievementId.Where(kv => kv.Value.Count == 0).Select(kv => kv.Key).ToList())
            {
                if (this.NeedsOf(id)?.Categories.Any(wentOff.Contains) ?? true)
                {
                    _ = this.enabledNamespacesByAchievementId.Remove(id);
                }
            }
        }

        // A change made while Pathing loads its packs can be lost, and so would the record of it.
        private bool MustWaitToRevert() => this.lastSessionOwed || this.pathingBridge.IsLoading;

        // Every category the other shown routes need, parents included, by achievement id. A record alone can't tell: a route
        // shown second finds a shared category already on and doesn't record it (0.19.10).
        private Dictionary<int, RouteNeeds> NeedsOfOtherShownRoutes(int excludingAchievementId, Keep keep)
        {
            var ids = keep == Keep.Nothing ? new HashSet<int>() : this.ShownIds(keep == Keep.Shown && this.mode() == PackItemsMode.Tracked);
            _ = ids.Remove(excludingAchievementId);
            return this.NeedsOfShownRoutes(ids);
        }

        private Dictionary<int, RouteNeeds> NeedsOfShownRoutes(IEnumerable<int> ids)
            => ids.Select(id => (Id: id, Needs: this.NeedsOf(id))).Where(r => r.Needs != null).ToDictionary(r => r.Id, r => r.Needs);

        // Caller holds stateLock. A tracked record is a revert still owed when its id isn't tracked or the mode isn't
        // Tracked; a reveal is owed when it was hidden (pendingHides) or the mode is Leave alone.
        private void RetryPendingReverts()
        {
            if (!this.pathingBridge.IsAvailable || !this.RevertLastSession())
            {
                return;
            }

            var tracked = this.mode() == PackItemsMode.Tracked;

            foreach (var id in this.enabledNamespacesByAchievementId.Keys.ToList())
            {
                if (!tracked || this.finished.Contains(id) || !this.achievementTrackerService.IsBeingTracked(id))
                {
                    this.RevertForAchievement(id, this.enabledNamespacesByAchievementId);
                }
            }

            var leaveAlone = this.mode() == PackItemsMode.LeaveAlone;

            foreach (var id in this.peekNamespacesByAchievementId.Keys.ToList())
            {
                if (leaveAlone || this.pendingHides.Contains(id))
                {
                    this.RevertReveal(id);
                }
            }
        }

        // True when another record still needs ns. 0.12.25: that includes a record holding something under ns. A route
        // enabled later finds the shared ancestor already on and doesn't record it, so reverting the first route used to
        // hide the second. The ancestor is handed to that record instead, so it's turned off once nothing needs it.
        private bool IsNamespaceStillNeeded(string ns, int excludingAchievementId, Dictionary<int, RouteNeeds> shownRoutes)
        {
            bool Same(string x) => string.Equals(x, ns, StringComparison.OrdinalIgnoreCase);
            bool Under(string x) => x.StartsWith(ns + ".", StringComparison.OrdinalIgnoreCase);

            var dicts = new[] { this.enabledNamespacesByAchievementId, this.peekNamespacesByAchievementId };

            if (dicts.Any(d => d.Any(kv => kv.Key != excludingAchievementId && kv.Value.Any(Same))))
            {
                return true;
            }

            foreach (var dict in dicts)
            {
                foreach (var kv in dict)
                {
                    if (kv.Key != excludingAchievementId && kv.Value.Any(Under))
                    {
                        kv.Value.Add(ns);

                        // It may not need it: then it has one more to turn off.
                        if (this.lastNeeds.TryGetValue(kv.Key, out var last))
                        {
                            last.Needs = null;
                        }

                        return true;
                    }
                }
            }

            foreach (var shown in shownRoutes)
            {
                if (shown.Value.Has(ns))
                {
                    // A reveal always has a record; a tracked route that found everything on has none yet.
                    var dict = this.peekNamespacesByAchievementId.ContainsKey(shown.Key) ? this.peekNamespacesByAchievementId : this.enabledNamespacesByAchievementId;
                    if (!dict.TryGetValue(shown.Key, out var record))
                    {
                        dict[shown.Key] = record = new List<string>();

                        if (dict == this.enabledNamespacesByAchievementId)
                        {
                            _ = this.handedOver.Add(shown.Key);
                        }
                    }

                    record.Add(ns);
                    return true;
                }
            }

            return false;
        }

        private sealed class LastNeeds
        {
            // Null while something is left to do.
            public RouteNeeds Needs { get; set; }

            // Parents included, as in Resting.
            public HashSet<string> Needed { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public HashSet<string> Resting { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Off when it stopped being needed: the player unticked it.
            public HashSet<string> LeftOff { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        public void Dispose()
        {
            this.achievementTrackerService.AchievementTracked -= this.OnAchievementTracked;
            this.achievementTrackerService.AchievementUntracked -= this.OnAchievementUntracked;
            this.mapChangedSource.Changed -= this.OnMapChanged;
            this.markerPackIndexService.Changed -= this.OnPackIndexChanged;
        }
    }
}
