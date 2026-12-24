using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // 0.21.0: swapping the whole Target List, for AchievementTrackerService.Replace. Blish-free, so the test project links it.
    public static class TrackedList
    {
        // Drops what isn't in next, adds what's missing, tells the listeners about each, and ends in next's order. A
        // listener that throws doesn't stop the swap or the other listeners: half a list must never be saved as a whole one.
        public static void Replace(List<int> active, IReadOnlyCollection<int> next, Action<int> untracked, Action<int> tracked, Action<Exception> failed)
        {
            foreach (var gone in active.Except(next).ToList())
            {
                _ = active.Remove(gone);
                Raise(untracked, gone, failed);
            }

            foreach (var added in next.Except(active).ToList())
            {
                active.Add(added);
                Raise(tracked, added, failed);
            }

            // Only what's still there: a listener may have dropped one.
            var ordered = next.Where(active.Contains).Distinct().ToList();
            active.Clear();
            active.AddRange(ordered);
        }

        private static void Raise(Action<int> listeners, int achievementId, Action<Exception> failed)
        {
            foreach (var listener in listeners?.GetInvocationList() ?? Array.Empty<Delegate>())
            {
                try
                {
                    ((Action<int>)listener)(achievementId);
                }
                catch (Exception ex)
                {
                    failed?.Invoke(ex);
                }
            }
        }
    }
}
