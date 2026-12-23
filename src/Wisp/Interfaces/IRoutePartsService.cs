using System;
using System.Collections.Generic;
using Wisp.Models;

namespace Wisp.Interfaces
{
    /// <summary>
    /// 0.20.0: whether a shown route draws its points, its paths or both. One setting for every route, and a choice per
    /// achievement that overrides it.
    /// </summary>
    public interface IRoutePartsService
    {
        // The achievements with their own choice -- what PersistenceService.Save() writes to Storage.RouteParts.
        IReadOnlyDictionary<int, RouteParts> Choices { get; }

        // Raised when a choice changes, so the module saves soon after.
        event Action Changed;

        // True when the achievement's route has both points and paths. With one kind there's nothing to choose, and the
        // route always shows whole.
        bool HasBoth(int achievementId);

        // The achievement's own choice, else the setting.
        RouteParts Get(int achievementId);

        // The same as the setting clears the achievement's own choice, so it follows the setting again.
        void Set(int achievementId, RouteParts parts);
    }
}
