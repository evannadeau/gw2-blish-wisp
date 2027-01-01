using System;
using System.Collections.Generic;
using Wisp.Models.Markers;
using Wisp.Models.Persistence;
using Wisp.Services;

namespace Wisp.Interfaces
{
    /// <summary>
    /// The unlabelled pins and trails the player stopped the guiding to. They have no achievement bit, so nothing ever marks them
    /// done. Dropped with the Inspector's "Stop guiding" button, or with a right-click on a step and then kept with that step. One
    /// list per achievement, newest last, so UndoLast can take back the last click whichever it was.
    ///
    /// Owned by the service rather than <see cref="Models.Persistence.Storage"/> alone for the same
    /// reason as IHereExclusionService: PersistenceService.Save() rebuilds Storage from the services.
    /// </summary>
    public interface IDismissedPinService
    {
        // Raised after every change, so the module can request a debounced save and Here counts again.
        event Action Changed;

        // What one click dropped.
        void Dismiss(int achievementId, IReadOnlyList<DismissedPin> together);

        // Dropped by itself: same map and within one unit in X and Z of a dismissed pin.
        bool IsDismissed(int achievementId, AchievementObjective pin);

        bool IsTrailDropped(int achievementId, RoutePiece trail);

        // What was dropped for one step (API bit), whether or not that step is done now. Null: with the button.
        IReadOnlyList<DismissedPin> ForStep(int achievementId, int? step);

        // Brings back what the last click dropped for this achievement; false when there is nothing. Like Count, IsDismissed and
        // IsTrailDropped it passes over what was dropped for a step that's open now.
        bool UndoLast(int achievementId);

        // Brings back everything dropped for one step, when the player unticks it.
        bool UndoStep(int achievementId, int step);

        // Clicks, not pins.
        int Count(int achievementId);

        // Snapshot copy for PersistenceService.Save().
        Dictionary<int, List<DismissedPin>> Snapshot();

        void Load(IReadOnlyDictionary<int, List<DismissedPin>> saved);
    }
}
