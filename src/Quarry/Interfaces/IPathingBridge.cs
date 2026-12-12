namespace Quarry.Interfaces
{
    /// <summary>
    /// Owns the only reflection into Pathing in the module. All four members return false (and log a
    /// Warn once per session) when Pathing isn't installed, isn't enabled, or its CategoryStates shape
    /// changed underneath us -- never throws.
    /// </summary>
    public interface IPathingBridge
    {
        bool IsAvailable { get; }

        bool TryGetInactive(string categoryNamespace, out bool inactive);

        bool TrySetInactive(string categoryNamespace, bool inactive);

        // True when Pathing's category tree could be read; exists says whether it holds categoryNamespace
        // (false = the pack that defines it isn't loaded). False when Pathing, its tree or the reflection
        // isn't usable -- callers must treat that as "unknown", not as "missing".
        bool TryHasCategory(string categoryNamespace, out bool exists);
    }
}
