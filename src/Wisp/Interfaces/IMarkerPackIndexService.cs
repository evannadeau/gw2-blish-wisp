using Wisp.Models.Markers;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.Interfaces
{
    public interface IMarkerPackIndexService
    {
        bool Ready { get; }

        // 0.12.18: false when the markers folder holds no pack (no .taco/.zip and no unpacked pack with achievement data),
        // so the Here tab can say so instead of "only guided achievements shown here". Meaningful once Ready.
        bool HasPacks { get; }

        // Raised on a background thread (a pack file changed and the index rebuilt) -- consumers marshal
        // before touching controls, same as BitAlignmentService.AlignmentLoaded.
        event Action Changed;

        Task LoadAsync(CancellationToken cancellationToken = default);

        bool TryGet(int achievementId, out AchievementRoute route);

        IReadOnlyCollection<int> AchievementsOnMap(int mapId);
    }
}
