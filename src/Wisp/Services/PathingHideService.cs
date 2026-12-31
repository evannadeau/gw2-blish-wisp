using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Wisp.Interfaces;
using Wisp.Models;

namespace Wisp.Services
{
    // 0.13.0 (docs/NO-SPOILERS-DESIGN.md): the No Spoilers buttons. Blish-free, so the test project links it.
    //
    // Hide all / Hide story items: read Pathing's tree once, record each in-scope category's own state in the snapshot,
    // write the snapshot, and only then give every in-scope category that's on an explicit off (per category, not just
    // the top folders: a reveal turns ancestors back on, and an ancestor coming back on would bring its siblings with
    // it). Then Wisp's open reveals and tracked routes are turned back on. Restore turns on what the snapshot says was on
    // and is still off, and never turns anything off. Switching Pack items to Leave alone restores.
    //
    // Runs on Blish's main thread: each operation first hops there (toMainThread), and the bridge's pass completes there.
    // One operation at a time (Busy).
    public class PathingHideService : IPathingHideService
    {
        private readonly IPathingBridge pathingBridge;
        private readonly IHuntService huntService;
        private readonly IPathingSnapshotStore store;
        private readonly Func<Task<ICollection<int>>> storyJournalIds;
        private readonly Func<PackItemsMode> mode;
        private readonly Func<Task> toMainThread;
        private readonly Action<string> logInfo;
        private readonly object stateLock = new object();

        private PathingSnapshot snapshot;
        private bool snapshotLoaded;
        private bool busy;
        private bool restoreOwed;
        private string lastResult;
        private Task current = Task.CompletedTask;

        public PathingHideService(IPathingBridge pathingBridge, IHuntService huntService, IPathingSnapshotStore store, Func<Task<ICollection<int>>> storyJournalIds, Func<PackItemsMode> mode, Func<Task> toMainThread, Action<string> logInfo)
        {
            this.pathingBridge = pathingBridge;
            this.huntService = huntService;
            this.store = store;
            this.storyJournalIds = storyJournalIds ?? (() => Task.FromResult<ICollection<int>>(null));
            this.mode = mode;
            this.toMainThread = toMainThread ?? (() => Task.CompletedTask);
            this.logInfo = logInfo ?? (_ => { });
        }

        public event Action StateChanged;

        // 0.31.0: one of the buttons was used (UsageStats).
        public event Action<UsageAction> Used;

        public bool Busy
        {
            get
            {
                lock (this.stateLock)
                {
                    return this.busy;
                }
            }
        }

        public bool HasSnapshot
        {
            get
            {
                lock (this.stateLock)
                {
                    return !(this.LoadedSnapshot()?.IsEmpty ?? true);
                }
            }
        }

        public string LastResult
        {
            get
            {
                lock (this.stateLock)
                {
                    return this.lastResult;
                }
            }
        }

        public string Unavailable
            => this.mode() == PackItemsMode.LeaveAlone ? "Pack items is set to Leave alone, so Wisp doesn't touch Pathing."
            : !this.pathingBridge.IsAvailable ? "Needs the Pathing module."
            : !this.pathingBridge.IsTreeReady ? "Pathing is still loading its marker packs."
            : this.Busy ? "Working..."
            : null;

        public Task<string> HideAllAsync() => this.Press(UsageAction.HideAll, () => this.HideAsync(storyOnly: false));

        public Task<string> HideStoryAsync() => this.Press(UsageAction.HideStory, () => this.HideAsync(storyOnly: true));

        public Task<string> RestoreAsync() => this.Press(UsageAction.Restore, this.RestoreCoreAsync);

        private Task<string> Press(UsageAction button, Func<Task<string>> body)
        {
            if (this.Unavailable is null)
            {
                this.Used?.Invoke(button);
            }

            return this.Run(body, force: false);
        }

        public Task<string> RunExclusiveAsync(Func<Task<string>> body, bool evenLeaveAlone = false) => this.Run(body, evenLeaveAlone, keepResult: false);

        public PathingSnapshot CurrentSnapshot()
        {
            lock (this.stateLock)
            {
                return this.LoadedSnapshot()?.Clone() ?? new PathingSnapshot();
            }
        }

        public async Task<bool> ReplaceSnapshotAsync(PathingSnapshot snapshot)
        {
            var next = snapshot?.Clone() ?? new PathingSnapshot();
            var written = await Task.Run(() => next.IsEmpty ? this.store.Delete() : this.store.Save(next));
            await this.toMainThread();

            if (!written)
            {
                return false;
            }

            lock (this.stateLock)
            {
                this.snapshot = next;
                this.snapshotLoaded = true;
                this.lastResult = null;
            }

            return true;
        }

        public void ModeChanged(PackItemsMode oldMode, PackItemsMode newMode)
        {
            if (newMode != PackItemsMode.LeaveAlone || oldMode == PackItemsMode.LeaveAlone)
            {
                return;
            }

            lock (this.stateLock)
            {
                this.restoreOwed = !(this.LoadedSnapshot()?.IsEmpty ?? true);
            }

            this.Update();
        }

        public void Update()
        {
            lock (this.stateLock)
            {
                if (!this.restoreOwed || this.busy)
                {
                    return;
                }
            }

            if (!this.pathingBridge.IsAvailable || !this.pathingBridge.IsTreeReady)
            {
                return;
            }

            lock (this.stateLock)
            {
                this.restoreOwed = false;
            }

            this.logInfo("Pathing hide: Pack items is now Leave alone; restoring what Wisp hid.");
            _ = this.Run(this.RestoreCoreAsync, force: true);
        }

        // For tests and shutdown: the operation in flight, if any.
        public Task WaitIdleAsync()
        {
            lock (this.stateLock)
            {
                return this.current;
            }
        }

        // Caller holds stateLock.
        private PathingSnapshot LoadedSnapshot()
        {
            if (!this.snapshotLoaded)
            {
                this.snapshotLoaded = true;
                this.snapshot = this.store.Load();
            }

            return this.snapshot;
        }

        private async Task<string> Run(Func<Task<string>> body, bool force, bool keepResult = true)
        {
            TaskCompletionSource<bool> done;

            lock (this.stateLock)
            {
                if (this.busy)
                {
                    return "Already working";
                }

                if (!force && this.mode() == PackItemsMode.LeaveAlone)
                {
                    return "Pack items is set to Leave alone";
                }

                this.busy = true;
                done = new TaskCompletionSource<bool>();
                this.current = done.Task;
            }

            this.StateChanged?.Invoke();
            string result;

            try
            {
                await this.toMainThread();
                result = await body();
            }
            catch (Exception ex)
            {
                this.logInfo($"Pathing hide: failed ({ex.GetType().Name}: {ex.Message}).");
                result = "Something went wrong; see the log";
            }

            lock (this.stateLock)
            {
                this.busy = false;

                if (keepResult)
                {
                    this.lastResult = result;
                }
            }

            this.StateChanged?.Invoke();
            done.TrySetResult(true);
            return result;
        }

        private async Task<string> HideAsync(bool storyOnly)
        {
            ICollection<int> journal = null;
            if (storyOnly)
            {
                journal = await this.storyJournalIds();
                await this.toMainThread();
            }

            if (!this.pathingBridge.TryGetCategories(out var categories) || categories.Count == 0)
            {
                return "Pathing isn't ready yet";
            }

            var scope = storyOnly ? StoryCategoryRule.Scope(categories, journal) : categories.ToList();

            PathingSnapshot working;
            lock (this.stateLock)
            {
                working = this.LoadedSnapshot()?.Clone() ?? new PathingSnapshot();
            }

            var toHide = working.RecordForHide(scope, new HashSet<string>(this.huntService.HeldNamespaces, StringComparer.OrdinalIgnoreCase));

            // The snapshot is written before anything is turned off: if that fails, nothing is hidden.
            var saved = await Task.Run(() => this.store.Save(working));
            await this.toMainThread();
            if (!saved)
            {
                return "Couldn't save the snapshot, so nothing was hidden";
            }

            lock (this.stateLock)
            {
                this.snapshot = working;
            }

            var stopwatch = Stopwatch.StartNew();
            var pass = await this.pathingBridge.SetInactiveManyAsync(toHide, true);
            stopwatch.Stop();

            this.huntService.ReapplyAfterHide();

            var what = storyOnly ? "story items" : "items";
            this.logInfo($"Pathing hide: {(storyOnly ? "story" : "all")}: {scope.Count} categories in scope of {categories.Count}, turned off {pass.Done} of {toHide.Count} in {stopwatch.ElapsedMilliseconds} ms over {pass.Chunks} frame(s){(pass.Failed.Count > 0 ? $", {pass.Failed.Count} failed" : string.Empty)}{(storyOnly && journal is null ? "; Story Journal list unavailable, folders only" : string.Empty)}.");

            var line = toHide.Count == 0 && pass.Done == 0
                ? $"Nothing to hide: those {what} are already off"
                : $"Hid {Count(pass.Done)} {what}";

            if (pass.Failed.Count > 0)
            {
                line += $" ({Count(pass.Failed.Count)} couldn't be changed)";
            }

            if (storyOnly && journal is null)
            {
                line += " (story list unavailable, story folders only)";
            }

            return line;
        }

        private async Task<string> RestoreCoreAsync()
        {
            PathingSnapshot working;
            lock (this.stateLock)
            {
                working = this.LoadedSnapshot()?.Clone();
            }

            if (working is null || working.IsEmpty)
            {
                return "Nothing to restore";
            }

            if (!this.pathingBridge.TryGetCategories(out var categories) || categories.Count == 0)
            {
                return "Pathing isn't ready yet";
            }

            var toTurnOn = working.PlanRestore(categories);

            var stopwatch = Stopwatch.StartNew();
            var pass = await this.pathingBridge.SetInactiveManyAsync(toTurnOn, false);
            stopwatch.Stop();

            var failed = new HashSet<string>(pass.Failed, StringComparer.OrdinalIgnoreCase);
            this.huntService.DropFromRecords(working.WasOn.Where(ns => !failed.Contains(ns)).ToList());

            var loaded = categories.Select(c => c.Namespace).ToList();
            working.CommitRestore(loaded, failed);
            var kept = working.WasOn.Count;

            var written = await Task.Run(() => working.IsEmpty ? this.store.Delete() : this.store.Save(working));
            await this.toMainThread();

            lock (this.stateLock)
            {
                this.snapshot = working;
            }

            this.logInfo($"Pathing hide: restore turned on {pass.Done} of {toTurnOn.Count} in {stopwatch.ElapsedMilliseconds} ms over {pass.Chunks} frame(s); {kept} in packs not loaded kept{(pass.Failed.Count > 0 ? $", {pass.Failed.Count} failed" : string.Empty)}{(written ? string.Empty : "; snapshot file not updated")}.");

            var line = $"Restored {Count(pass.Done)} items";
            var notes = new List<string>();
            if (pass.Failed.Count > 0)
            {
                notes.Add($"{Count(pass.Failed.Count)} couldn't be changed");
            }

            var unloaded = working.WasOn.Count(ns => !failed.Contains(ns));
            if (unloaded > 0)
            {
                notes.Add($"{Count(unloaded)} in packs not loaded kept for later");
            }

            return notes.Count == 0 ? line : $"{line} ({string.Join(", ", notes)})";
        }

        private static string Count(int n) => n.ToString("#,0", CultureInfo.InvariantCulture);
    }
}
