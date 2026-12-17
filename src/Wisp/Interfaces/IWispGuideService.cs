using System;

namespace Wisp.Interfaces
{
    // The in-world wisp that leads the player to an objective. Two ways to switch it on: a Target List row's
    // guide icon (one item at a time), or the "Wisp guides to nearest tracked objective" setting. The row
    // choice wins while it is active.
    public interface IWispGuideService
    {
        // The achievement whose row icon is guiding, or null.
        int? ActiveAchievementId { get; }

        bool IsActive(int achievementId);

        // Starts guiding to this achievement's nearest remaining objective; switches from another row; stops
        // when it is already the active one.
        void Toggle(int achievementId);

        // Stops row guiding (the nearest-tracked setting is the user's, and is left alone).
        void Stop();

        // Raised when the active row changes, so the Target List can repaint its icons.
        event Action Changed;
    }
}
