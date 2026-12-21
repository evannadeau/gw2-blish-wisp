using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Wisp.Models;

namespace Wisp.Services
{
    // 0.13.0: the outcome of one burst of category writes.
    public sealed class PassResult
    {
        public PassResult(int done, IReadOnlyList<string> failed, int chunks)
        {
            this.Done = done;
            this.Failed = failed;
            this.Chunks = chunks;
        }

        // Writes Pathing accepted.
        public int Done { get; }

        // Namespaces whose write failed (or never ran because the pass was cancelled).
        public IReadOnlyList<string> Failed { get; }

        // Frames the pass took (one chunk per frame).
        public int Chunks { get; }
    }

    // 0.13.0 (docs/NO-SPOILERS-DESIGN.md, "Is one pass of 30,000 writes safe?"): a burst of SetInactive calls cut into
    // chunks, one chunk per Step. The bridge steps it once per frame from Module.Update, on Blish's main thread, because
    // Pathing's open category tree listens to every write. (Re-queueing with QueueMainThreadUpdate wouldn't spread it:
    // Blish drains that queue in a loop, so a re-queued call runs in the same frame.) Pure, so the test project links it.
    //
    // Completion is completed inline on the stepping thread, so an awaiting caller carries on on the main thread.
    public sealed class ChunkedPass
    {
        private readonly IReadOnlyList<PathingCategoryInfo> items;
        private readonly Func<PathingCategoryInfo, bool> set;
        private readonly int chunkSize;
        private readonly List<string> failed = new List<string>();
        private readonly TaskCompletionSource<PassResult> completion = new TaskCompletionSource<PassResult>();
        private int next;
        private int done;
        private int chunks;

        public ChunkedPass(IReadOnlyList<PathingCategoryInfo> items, Func<PathingCategoryInfo, bool> set, int chunkSize)
        {
            this.items = items ?? Array.Empty<PathingCategoryInfo>();
            this.set = set;
            this.chunkSize = Math.Max(1, chunkSize);
        }

        public Task<PassResult> Completion => this.completion.Task;

        // Runs the next chunk; true once the pass is finished (Completion is then completed).
        public bool Step()
        {
            if (this.completion.Task.IsCompleted)
            {
                return true;
            }

            var end = Math.Min(this.next + this.chunkSize, this.items.Count);
            this.chunks++;

            for (; this.next < end; this.next++)
            {
                var item = this.items[this.next];
                bool ok;

                try
                {
                    ok = this.set(item);
                }
                catch (Exception)
                {
                    ok = false;
                }

                if (ok)
                {
                    this.done++;
                }
                else
                {
                    this.failed.Add(item.Namespace);
                }
            }

            if (this.next < this.items.Count)
            {
                return false;
            }

            _ = this.completion.TrySetResult(new PassResult(this.done, this.failed, this.chunks));
            return true;
        }

        // Ends the pass now (Pathing went away, or the module is unloading); what didn't run counts as failed.
        public void Cancel()
        {
            if (this.completion.Task.IsCompleted)
            {
                return;
            }

            for (; this.next < this.items.Count; this.next++)
            {
                this.failed.Add(this.items[this.next].Namespace);
            }

            _ = this.completion.TrySetResult(new PassResult(this.done, this.failed, this.chunks));
        }
    }
}
