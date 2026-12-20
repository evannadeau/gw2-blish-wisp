using Wisp.Models.Persistence;
using System;

namespace Wisp.Interfaces
{
    public interface IPersistenceService : IDisposable
    {
        event Action AutoSave;

        Storage Get();

        void Save(int achievementTrackWindowLocationX, int achievementTrackWindowLocationY, bool showTrackWindow, int trackWindowCompactWidth, int trackWindowCompactHeight, int overviewWindowWidth = -1, int overviewWindowHeight = -1, Wisp.Services.PlacementFractions? placement = null);

        // 0.12.4: kept in memory until the next Save(); windowId is one of WindowIds.
        void SetWindowPlacement(string windowId, Wisp.Services.PlacementFractions placement);

        void Reload();
    }
}