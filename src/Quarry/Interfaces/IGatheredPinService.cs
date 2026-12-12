namespace Quarry.Interfaces
{
    // Pathing's own saved "gathered" state (data/states/timers.txt in the markers directory), read-only.
    public interface IGatheredPinService
    {
        // True when this pin guid (hyphenated, as AchievementObjective.Guid holds it) is saved as hidden
        // with an expiry still in the future. Null or empty is false.
        bool IsGathered(string guid);
    }
}
