using System;
using System.Collections.Generic;
using Wisp.Services;

namespace Wisp.Interfaces
{
    public enum RouteStatus
    {
        // Pathing knows the route's categories (or there's no route to check) -- showing it can work.
        Ready,

        // Pathing is running but has never heard of the route's categories: the pack isn't enabled in
        // Blish's marker pack list.
        PackNotLoaded,

        // Pathing isn't installed, isn't enabled, or isn't ready yet.
        PathingUnavailable,
    }

    /// <summary>
    /// Phase 16, reworked in 0.12.25 (docs/PACK-ITEMS-DESIGN.md): the only thing that changes Pathing's categories.
    /// Pack items Tracked shows tracked achievements' routes; any mode but Leave alone offers a reveal for one route.
    /// Wisp only ever turns off what it turned on.
    /// </summary>
    public interface IHuntService : IDisposable
    {
        // Persisted mirror of the namespaces we've flipped active per tracked achievement id -- what
        // PersistenceService.Save() writes to Storage.HuntEnabledNamespaces.
        IReadOnlyDictionary<int, List<string>> HuntEnabledNamespaces { get; }

        // 0.12.25: the same for reveals -- Storage.PackItemsRevealed.
        IReadOnlyDictionary<int, List<string>> PackItemsRevealed { get; }

        // 0.20.0: every achievement whose route Wisp is showing: revealed, plus tracked in Tracked mode. Empty when Pack
        // items is Leave alone.
        IReadOnlyCollection<int> ShownRoutes { get; }

        // 0.21.0: the achievements whose routes are shown by hand, those still waiting for Pathing included and
        // those being turned off left out -- Storage.HandShown.
        IReadOnlyCollection<int> RevealedIds { get; }

        // 0.21.0: makes these the routes shown by hand. While Pathing is loading, they wait for SettleLastSession.
        void ReplaceReveals(IReadOnlyCollection<int> achievementIds);

        // 0.22.0 (PathingProfileService): from here until ReleaseRoutes Wisp turns nothing on in Pathing. What's tracked or shown
        // meanwhile waits.
        void HoldRoutes();

        // 0.22.0: a profile is about to decide how every category in loaded goes. Wisp's records are dropped and its routes
        // owed again, so ReleaseRoutes turns them back on over the new profile.
        // 0.24.0: turningOff is what the pass is about to turn off. What Wisp turned on there and a shown route still needs is
        // returned: the pass leaves it on, so the route doesn't go off and on again, and the records still have it.
        IReadOnlyCollection<string> ForgetRoutes(ICollection<string> loaded, IEnumerable<string> turningOff);

        void ReleaseRoutes();

        // 0.35.0: what a route needs on now, null without a route. Set by RoutePartsService; while it isn't, a route needs all its
        // categories. Called on any thread with the service's lock held, so it mustn't wait for a thread that calls this service.
        Func<int, RouteNeeds> Needs { get; set; }

        // 0.35.0: makes Pathing fit what a shown route needs now: what Wisp turned on and isn't needed any more goes off, what's newly needed
        // goes on. What the player switched in Pathing stays, except that a click turns on everything that's newly needed. Nothing happens
        // while Pathing is loading, or when needs is still the same object and nothing is left to do.
        RouteChange Reconcile(int achievementId, bool clicked = false);

        // The route was on before this start, and Reconcile would look at it for the first time.
        bool IsFirstLook(int achievementId);

        // The category or a parent is off in Pathing, and not because Wisp turned it off.
        bool IsOffByPlayer(string categoryNamespace);

        // By achievement, what's off in Pathing only because its maps are done -- Storage.UntickedAsDone.
        IReadOnlyDictionary<int, List<string>> UntickedAsDone { get; }

        // Raised (outside the service's lock, on whatever thread made the change) when a reveal starts or ends, or the
        // mode changes, so the module saves soon after and the cards' badges catch up.
        event Action RevealsChanged;

        // True when Pack items isn't Leave alone and Pathing is reachable.
        bool CanPeek { get; }

        // True when a reveal control should be offered for achievementId: CanPeek, and not a tracked achievement in
        // Tracked mode (its routes are already shown).
        bool CanReveal(int achievementId);

        // True while achievementId's route is revealed, or will be once Pathing is ready (and it isn't waiting on a failed hide).
        bool IsRevealed(int achievementId);

        // 0.15.1: true while achievementId is tracked in Tracked mode and Pathing shows at least part of its route. Tracking
        // alone isn't enough: Pathing may have been away, or the player turned the route off there. 0.35.0: also when it's off only
        // because Wisp has nothing to show: its maps are done, or its parts are switched off.
        bool IsShownByTracking(int achievementId);

        // Pack items is Tracked and it's tracked, whether or not its route is on right now.
        bool IsTrackedRoute(int achievementId);

        // Done but still on the list: Wisp has let go of its route, which only shows if its categories were on before.
        bool IsFinished(int achievementId);

        // Whether achievementId's route can actually be shown in Pathing. packName is the display name of
        // the pack(s) the route comes from, set when the status is PackNotLoaded.
        RouteStatus GetRouteStatus(int achievementId, out string packName);

        // Reveals achievementId's route: enables its namespaces under the reveal record, kept until Hide, untracking, completion
        // or Leave alone. Idempotent; no-op if CanPeek is false or the achievement has no route.
        void Peek(int achievementId);

        // Ends a reveal, turning off what it turned on.
        void Hide(int achievementId);

        // Reverts achievementId's namespaces (tracked or revealed) whatever the mode -- called on completion, since a
        // finished achievement has nothing left to show either way. One that stays tracked isn't shown again by tracking until
        // StartAgain, or a click on its route.
        void RevertForCompletion(int achievementId);

        // 0.24.0: a tracked daily or weekly was reset: its route comes back as when it was tracked.
        void StartAgain(int achievementId);

        // Reverts every namespace we've recorded (tracked + revealed) -- called from Module.Unload() only when
        // HuntRevertOnUnload is on and the module is being disabled (not when Blish closes).
        void RevertAllForUnload();

        // 0.19.9: turns off the routes left on when Blish last closed, once Pathing is ready, if Load was told to. Since
        // 0.19.10 also what was hidden or untracked while Pathing was loading.
        // Cheap to call when there's nothing to do.
        void SettleLastSession();

        // Called by the Pack items setting's owner when the mode changes.
        void ModeChanged(Wisp.Models.PackItemsMode oldMode, Wisp.Models.PackItemsMode newMode);

        // 0.13.0: every namespace in Wisp's records (tracked and revealed). The hide buttons snapshot these as "was off".
        IReadOnlyCollection<string> HeldNamespaces { get; }

        // 0.13.0: after a hide, turns open reveals (and tracked routes in Tracked mode) back on, reading each category's
        // own state so a stale evaluated view can't skip one.
        void ReapplyAfterHide();

        // 0.13.0: after a restore, forgets namespaces the snapshot says the player had on, so hiding a route later
        // doesn't turn them off.
        void DropFromRecords(ICollection<string> namespaces);
    }
}
