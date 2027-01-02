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

    public enum CompletionLook
    {
        // Not the account's own progress yet.
        None,

        // The session's baseline.
        First,

        Later,
    }

    // Reports each tracked achievement as done once, and again after a reset. Not thread-safe.
    public class CompletionLatch
    {
        private readonly HashSet<int> reported = new HashSet<int>();
        private bool started;
        private int account;

        // 1.1.0: the API can answer before the saved list is read, and a first look at an empty list would miss what was done before.
        public bool TargetListLoaded { get; set; }

        // 0.27.0: one look at the progress. Saved progress (accountsOwn false) reports nothing and is no baseline. The first look at the
        // account's own reports what's tracked and already done, so a stale list cleans itself up; later ones sweep.
        // heard: someone acts on the reports. If not, the next look has to report the same ones again.
        // 1.1.0: account goes up when the progress is another account's, which makes this a first look again. oldNews: done, and not to be
        // reported (ProgressOwner.OldNews).
        public (CompletionLook Look, IReadOnlyList<int> Done, IReadOnlyList<int> StartedAgain) Look(
            bool accountsOwn, IEnumerable<int> alreadyDone, IReadOnlyCollection<int> tracked, Func<int, bool> isFinished, Func<int, bool> resets, bool heard, int account = 0, Func<int, bool> oldNews = null)
        {
            // A look from before the switch can come in after it.
            if (!accountsOwn || !this.TargetListLoaded || account < this.account)
            {
                return (CompletionLook.None, Array.Empty<int>(), Array.Empty<int>());
            }

            if (account != this.account)
            {
                this.account = account;
                this.started = false;
                this.reported.Clear();
            }

            if (this.started)
            {
                var (done, startedAgain) = this.Sweep(tracked, isFinished, resets);
                return (CompletionLook.Later, done, startedAgain);
            }

            this.started = true;
            this.reported.UnionWith(tracked.Where(id => (oldNews?.Invoke(id) ?? false) && isFinished(id)));
            var stale = alreadyDone.Where(id => tracked.Contains(id) && !this.reported.Contains(id)).ToList();

            if (heard)
            {
                // A daily or weekly stays tracked, so without this the next look would report it again.
                this.reported.UnionWith(stale);
            }

            return (CompletionLook.First, stale, Array.Empty<int>());
        }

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
