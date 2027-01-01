using System;
using Wisp.Services;

namespace Wisp.Interfaces
{
    // 0.33.2: the map and area of an achievement's steps, from the wiki's tables (StepPlaces).
    public interface IStepPlacesService
    {
        // The tables are in; raised on a background thread.
        event Action Loaded;

        // Null while the tables aren't in (the first question starts reading them), and for an achievement whose table says nothing.
        StepPlaces For(int achievementId);
    }
}
