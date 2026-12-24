using System.Collections.Generic;
using System.Threading.Tasks;
using Wisp.Models;
using Wisp.Services;

namespace Wisp.Interfaces
{
    /// <summary>
    /// Owns the only reflection into Pathing in the module. Every member returns false (and logs once per session)
    /// when Pathing isn't installed, isn't enabled, or its CategoryStates shape changed underneath us -- never throws.
    /// </summary>
    public interface IPathingBridge
    {
        bool IsAvailable { get; }

        // Pathing's evaluated view: true when the category or an ancestor is off. Rebuilt at most every 100 ms, so it
        // lags a burst of writes.
        bool TryGetInactive(string categoryNamespace, out bool inactive);

        // 0.13.0: the category's own state (its explicit override, else the pack default), read live. False when the
        // category isn't in Pathing's tree (its pack isn't loaded) or the tree can't be read.
        bool TryGetRawInactive(string categoryNamespace, out bool inactive);

        bool TrySetInactive(string categoryNamespace, bool inactive);

        // True when Pathing's category tree could be read; exists says whether it holds categoryNamespace
        // (false = the pack that defines it isn't loaded). False when Pathing, its tree or the reflection
        // isn't usable -- callers must treat that as "unknown", not as "missing".
        bool TryHasCategory(string categoryNamespace, out bool exists);

        // 0.13.0: true when Pathing is up, its tree has categories and it isn't loading packs. Cheap (no tree walk).
        bool IsTreeReady { get; }

        // 0.19.10: true while Pathing is loading packs. It rereads its categories from disk then, which can drop a change
        // made in the middle. False when it can't be read.
        bool IsLoading { get; }

        // 0.22.0: a number that changes some time after any category does (Pathing's InactiveVersion), or null when this
        // Pathing doesn't have one.
        int? ChangeVersion { get; }

        // 0.20.0: the markers and trails loaded for this map, or null when they can't be read. Main thread only.
        PathableSnapshot GetPathables();

        // 0.13.0: every category under Pathing's root, a parent before its children. False (categories null) when the
        // tree isn't ready: an empty tree is never "nothing to hide".
        bool TryGetCategories(out IReadOnlyList<PathingCategoryInfo> categories);

        // 0.13.0: sets every item on or off with the PathingCategory overload, in chunks, one per frame on the main
        // thread. Completes on the main thread.
        Task<PassResult> SetInactiveManyAsync(IReadOnlyList<PathingCategoryInfo> items, bool inactive);
    }
}
