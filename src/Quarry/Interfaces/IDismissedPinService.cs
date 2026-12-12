using Quarry.Models.Markers;
using System;
using System.Collections.Generic;

namespace Quarry.Interfaces
{
    /// <summary>
    /// The player's "I already finished this unlabelled pin" list. An untagged marker-pack pin has no
    /// achievement bit, so nothing ever marks it done -- this is the manual way to stop NEAREST pointing
    /// at it. Per achievement, newest last, so UndoLast can take back the most recent dismissal.
    ///
    /// Owned by the service rather than <see cref="Models.Persistence.Storage"/> alone for the same
    /// reason as IHereExclusionService: PersistenceService.Save() rebuilds Storage from the services.
    /// </summary>
    public interface IDismissedPinService
    {
        // Raised after Dismiss/UndoLast so the module can request a debounced save.
        event Action Changed;

        void Dismiss(int achievementId, int mapId, float x, float z);

        // Same map and within one unit in X and Z of a dismissed pin.
        bool IsDismissed(int achievementId, AchievementObjective pin);

        // Removes the most recent dismissal for this achievement; false when there was none.
        bool UndoLast(int achievementId);

        int Count(int achievementId);

        // Snapshot copy for PersistenceService.Save().
        Dictionary<int, List<Models.Persistence.DismissedPin>> Snapshot();

        void Load(IPersistenceService persistenceService);
    }
}
