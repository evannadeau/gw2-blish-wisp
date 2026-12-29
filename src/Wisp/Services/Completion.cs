// 0.24.0 (docs/PROFILES-PAGE-DESIGN.md): what happens to a tracked achievement when it's done, now that one in All characters can start again
// at a reset. Blish-free, so the test project links it.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    public enum AfterCompletion
    {
        Keep,
        Untrack,

        // Only the game's API says whether it starts again, and its answer isn't in yet.
        AskTheApi,
    }

    public static class CompletionRule
    {
        // resets: the API marks it as daily or weekly; null while that isn't known. When in doubt it's kept.
        public static AfterCompletion Decide(bool untrackWhenCompleted, bool tracked, bool forAll, bool? resets)
        {
            if (!untrackWhenCompleted || !tracked)
            {
                return AfterCompletion.Keep;
            }

            return !forAll || resets == false ? AfterCompletion.Untrack
                : resets == true ? AfterCompletion.Keep
                : AfterCompletion.AskTheApi;
        }
    }

    // Reports each tracked achievement as done once, and again after a reset. Not thread-safe.
    public class CompletionLatch
    {
        private readonly HashSet<int> reported = new HashSet<int>();

        public void Reported(int achievementId) => this.reported.Add(achievementId);

        // Done: finished and not reported yet. StartedAgain: reported before, and not finished any more. Only for what resets:
        // anything else that reads as unfinished again is a hiccup in the API's answer.
        public (IReadOnlyList<int> Done, IReadOnlyList<int> StartedAgain) Sweep(IEnumerable<int> tracked, Func<int, bool> isFinished, Func<int, bool> resets)
        {
            var done = new List<int>();
            var startedAgain = new List<int>();

            foreach (var id in tracked.Distinct())
            {
                if (isFinished(id))
                {
                    if (this.reported.Add(id))
                    {
                        done.Add(id);
                    }
                }
                else if (this.reported.Contains(id) && resets(id))
                {
                    _ = this.reported.Remove(id);
                    startedAgain.Add(id);
                }
            }

            return (done, startedAgain);
        }
    }
}
