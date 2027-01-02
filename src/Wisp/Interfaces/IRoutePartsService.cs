using System;
using System.Collections.Generic;
using Wisp.Models;

namespace Wisp.Interfaces
{
    /// <summary>
    /// 0.20.1: a route's points and its paths, each switched on or off by itself for one achievement.
    /// </summary>
    public interface IRoutePartsService
    {
        // The achievements with their own choice -- what PersistenceService.Save() writes to Storage.RouteParts.
        IReadOnlyDictionary<int, RouteParts> Choices { get; }

        // 0.35.0: by achievement, the maps where nothing of it was left when the player was last there -- Storage.DoneMaps.
        IReadOnlyDictionary<int, List<int>> DoneMaps { get; }

        // Raised when a choice changes, or a map is done or opens again, so the module saves soon after and the cards re-read what's lit.
        event Action Changed;

        // What the achievement's route has: points, paths or both; on one map when mapId is given. 0 without a route.
        RouteParts Kinds(int achievementId, int? mapId = null);

        // What shows on this map now, or would if the route has it here. 0 when nothing is on.
        RouteParts Lit(int achievementId);

        // What the route has on this map, if it's on and nothing of the achievement is left here (0.34.0). A switch for one of these only
        // changes this map.
        RouteParts DoneHere(int achievementId);

        // Switches the points or the paths. The first one on shows the route, the last one off hides it. A route that's on
        // because it's tracked stays Wisp's until it's untracked, with nothing drawn.
        void Toggle(int achievementId, RouteParts part);

        // 0.21.0: makes these all the choices there are, and the maps that are done (0.35.0) unless that's null.
        void Replace(IReadOnlyDictionary<int, RouteParts> choices, IReadOnlyDictionary<int, List<int>> doneMaps = null);
    }
}
