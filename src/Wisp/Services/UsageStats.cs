// 0.31.0 (docs/USAGE-STATS.md): the usage stats: the player's answer, counting, the waiting reports, sending and deleting. It lives as long
// as the module. No Blish in it, so the tests compile it.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.Services
{
    public sealed class UsageStats
    {
        public const int MostWaiting = 48;

        // So a queue doesn't look like a burst.
        public static readonly TimeSpan BetweenReports = TimeSpan.FromSeconds(5);

        // Many players get the same answer, lose the server or start to play at the same moment (a game update, the daily reset). So every wait
        // is longer by a random part of one of these, or they'd all send at once.
        public static readonly TimeSpan SpreadAfterMidnight = TimeSpan.FromHours(2);
        public static readonly TimeSpan SpreadAfterFailure = TimeSpan.FromHours(1);
        public static readonly TimeSpan SpreadAfterBurst = TimeSpan.FromMinutes(5);
        public static readonly TimeSpan SpreadOfNewReport = TimeSpan.FromMinutes(10);

        // What a crash can lose.
        private const double SaveSeconds = 300;

        // For what couldn't be saved, and for the lock another Wisp has.
        private const double RetrySeconds = 60;

        private const double LookSeconds = 1;

        // 1.1.0: a search counts once its text has been left alone this long. Both search boxes look for something at nearly every letter.
        private const double SearchSeconds = 2;

        // Putting up the results can hold up a frame.
        private const double MostSearchSeconds = 0.5;

        // After a hitch: a second look isn't minutes of play.
        private const double MostLookSeconds = 5;

        // The buttons come from the main thread; progress, saves and the sending from any. Files are written with it held, so what the drawing
        // thread does every frame (Update, Now, Count) never waits for it.
        private readonly object sync = new object();
        private readonly SemaphoreSlim oneRequest = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource stop = new CancellationTokenSource();
        private readonly UsageFiles files;
        private readonly UsageSender sender;
        private readonly UsageCounter counter;
        private readonly string version;
        private readonly Func<UsageSample> look;
        private readonly Action<string> logInfo;
        private readonly Func<DateTime> utcNow;
        private readonly Func<string> newId;
        private readonly Func<double> chance;
        private readonly Action<Action> away;
        private readonly ConcurrentQueue<UsageAction> used = new ConcurrentQueue<UsageAction>();

        // Without the lock there's no asking, counting, sending or writing.
        private volatile UsageLock held = UsageLock.Failed;

        // The answer can't be read, so the same until Blish starts again.
        private bool unreadable;
        private UsageChoice choice = new UsageChoice();
        private volatile bool choiceUnsaved;
        private UsageCounts counts = new UsageCounts();
        private State last = new State { Message = string.Empty };
        private double sinceWork;
        private bool working;
        private bool closeFailed;
        private double sinceLook;
        private bool lookFailed;

        // A search that was carried out and isn't counted yet.
        private volatile bool searchWaits;
        private double sinceSearch;
        private bool progressSeen;
        private bool sending;
        private bool deleting;
        private volatile bool stopped;
        private string message = string.Empty;

        // Read each frame without the lock.
        private volatile bool counting;

        // There's something to do in Update: counting, saving again, or waiting for the lock. Worked out from the fields themselves, so nothing
        // that sets one of them can forget it.
        private bool IsTicking => !this.stopped && (this.counting || this.choiceUnsaved || this.held != UsageLock.Held);

        // look: how things are now; called on the main thread, once a second and only after a yes. The rest is for the tests: chance (0 to 1),
        // and away, which runs what writes files off the main thread.
        public UsageStats(UsageFiles files, WispServer server, string version, Func<UsageSample> look, Action<string> logInfo, Func<DateTime> utcNow = null, Func<string> newId = null, Func<double> chance = null, Action<Action> away = null)
        {
            this.files = files;
            this.version = UsageReport.VersionOf(version);
            this.look = look;
            this.logInfo = logInfo;
            this.utcNow = utcNow ?? (() => DateTime.UtcNow);
            this.newId = newId ?? (() => Guid.NewGuid().ToString());

            // Not from the clock, which is what players who start together share.
            this.chance = chance ?? new Random(Guid.NewGuid().GetHashCode()).NextDouble;
            this.away = away ?? (work => _ = Task.Run(work));
            this.sender = new UsageSender(server, this.MaySend, this.MayDelete);
            this.counter = new UsageCounter(this.version);

            lock (this.sync)
            {
                this.Open();
            }
        }

        // At the start, and again each minute while another Wisp has the lock.
        private void Open()
        {
            this.held = this.files.Take();
            if (this.held != UsageLock.Held)
            {
                this.SetCounting();
                return;
            }

            var loaded = this.files.LoadChoice();
            this.unreadable = loaded is null;
            this.choice = loaded ?? new UsageChoice();
            this.progressSeen = this.Sharing;

            if (this.Sharing)
            {
                this.counts = this.LoadCounts();
                this.counter.Continue(this.counts.Hour);

                // The last part-hour of the session before.
                this.closeFailed = !this.Close();

                // Not at once: after a game update everybody starts together.
                this.WaitAtLeast(this.Part(SpreadOfNewReport));
            }
            else if (!this.unreadable && !this.AsksAgain)
            {
                _ = this.files.DeleteCounts();
            }

            // With a yes to a shorter list, what was counted under it stays in its file, untouched, until there's an answer.
            this.SetCounting();
        }

        // Only what's under this id.
        private UsageCounts LoadCounts()
        {
            var saved = this.files.LoadCounts();
            _ = saved.Waiting.RemoveAll(r => r?.Id != this.choice.Id);
            saved.LastSent = saved.LastSent?.Id == this.choice.Id ? saved.LastSent : null;
            return saved;
        }

        // Asked each frame while it's on the screen. The one of the frame before while a file is being written.
        public State Now
        {
            get
            {
                if (Monitor.TryEnter(this.sync))
                {
                    try
                    {
                        this.last = new State
                        {
                            Asking = this.Asking,
                            AsksAgain = this.Asking && this.AsksAgain,
                            Sharing = this.Sharing,
                            CanAnswer = this.IsOpen && !this.deleting,
                            CanDelete = this.IsOpen && this.choice.Id != null && !this.deleting,
                            Message = this.message.Length > 0 ? this.message
                                : this.held == UsageLock.Busy ? UsageText.OtherCopy
                                : !this.IsOpen ? UsageText.Unreadable
                                : this.Sharing && this.IsGone ? UsageText.Gone
                                : this.Sharing ? string.Empty
                                : this.AsksAgain ? UsageText.AsksAgain
                                : this.choice.Id != null ? UsageText.StillStored
                                : UsageText.Off,
                        };
                    }
                    finally
                    {
                        Monitor.Exit(this.sync);
                    }
                }

                return this.last;
            }
        }

        public bool IsAsking => this.Now.Asking;

        private bool IsOpen => this.held == UsageLock.Held && !this.unreadable;

        // A no holds for a longer list too; a yes doesn't.
        private bool Asking => this.IsOpen && !this.deleting && this.choice.Answer != UsageChoice.No && !this.Sharing;

        private bool Sharing => this.choice.Answer == UsageChoice.Yes && this.choice.Format == UsageReport.CurrentFormat;

        // 1.1.0: a yes to a shorter list, from an older Wisp.
        private bool AsksAgain => this.choice.Answer == UsageChoice.Yes && this.choice.Format > 0 && this.choice.Format < UsageReport.CurrentFormat;

        private bool IsGone => this.choice.GoneFor == this.version;

        // For the "See what's sent" window.
        public string WhatsSent()
        {
            lock (this.sync)
            {
                this.CountUsed();
                var hour = this.Sharing && this.counter.Hour.Seconds > 0 ? this.counter.Hour.ToReport(this.choice.Id, this.choice.LastReport + 1) : null;
                return UsageText.WhatsSent(this.Sharing, this.counts.LastSent, this.counts.Waiting.Count, hour);
            }
        }

        // The question's buttons and the checkbox. A no after a yes stops it and deletes what's counted; the id stays, for deleting.
        public void Answer(bool share)
        {
            lock (this.sync)
            {
                if (!this.IsOpen || this.deleting || this.stopped || (share ? this.Sharing : this.choice.Answer == UsageChoice.No))
                {
                    return;
                }

                this.KeepNumber(this.files.LoadChoice());
                var older = share && this.AsksAgain ? this.LoadCounts() : null;
                var next = this.choice.Clone();
                next.Answer = share ? UsageChoice.Yes : UsageChoice.No;
                next.Format = UsageReport.CurrentFormat;

                if (share && next.Id is null)
                {
                    next.Id = this.newId();
                    next.LastReport = 0;
                }

                // The last part-hour of the older Wisp becomes a report of its own list. Its number is saved along with the yes.
                if (older?.Hour?.Seconds > 0)
                {
                    next.LastReport++;
                    AddWaiting(older, older.Hour.ToReport(next.Id, next.LastReport));
                }

                var saved = this.files.Save(next);

                if (share && !saved)
                {
                    this.message = UsageText.YesNotSaved;
                    return;
                }

                this.message = saved || this.files.MarkOff() ? string.Empty : UsageText.NoNotSaved;

                // A no holds from here on, saved or not.
                this.choice = next;
                this.choiceUnsaved = !saved;
                this.progressSeen = false;
                this.Forget();

                // What the older Wisp still had to send goes now, as it is.
                if (older != null)
                {
                    this.counts = older;
                    this.WaitAtLeast(this.Part(SpreadOfNewReport));
                    this.SaveCounts();
                }
            }
        }

        // Every frame, on the main thread. Next to nothing except once a second.
        public void Update(double seconds)
        {
            if (!this.IsTicking)
            {
                return;
            }

            if (this.searchWaits)
            {
                this.sinceSearch += Math.Min(seconds, MostSearchSeconds);
                if (this.sinceSearch >= SearchSeconds)
                {
                    this.searchWaits = false;
                    this.Count(UsageAction.Search);
                }
            }

            this.sinceLook += seconds;
            if (this.sinceLook < LookSeconds)
            {
                return;
            }

            try
            {
                // Without the lock: it asks other services, which have their own.
                var sample = this.counting ? this.look() : null;

                // A file is being written. The next frame is soon enough, and the time isn't lost.
                if (!Monitor.TryEnter(this.sync))
                {
                    return;
                }

                try
                {
                    var elapsed = Math.Min(this.sinceLook, MostLookSeconds);
                    this.sinceLook = 0;
                    this.sinceWork += elapsed;

                    if (this.counting && sample != null)
                    {
                        this.CountUsed();

                        // Full, and it isn't closed yet.
                        if (!this.counter.IsFull)
                        {
                            this.counter.Look(sample, elapsed, this.utcNow());
                        }
                    }

                    this.WorkWhenDue();

                    if (this.counting)
                    {
                        this.SendNext(this.utcNow());
                    }
                }
                finally
                {
                    Monitor.Exit(this.sync);
                }
            }
            catch (Exception ex)
            {
                this.sinceLook = 0;
                if (!this.lookFailed)
                {
                    this.lookFailed = true;
                    this.logInfo($"Usage stats: a look failed ({ex.GetType().Name}); said once.");
                }
            }
        }

        private void WorkWhenDue()
        {
            var again = this.held != UsageLock.Held || this.choiceUnsaved || this.closeFailed;
            var isFull = this.counting && this.counter.IsFull && !this.closeFailed;

            if (!this.working && (isFull || this.sinceWork >= (again ? RetrySeconds : SaveSeconds)))
            {
                this.working = true;
                this.sinceWork = 0;
                this.away(this.Work);
            }
        }

        // Everything that writes files while playing. Not on the main thread.
        private void Work()
        {
            lock (this.sync)
            {
                try
                {
                    if (this.stopped)
                    {
                    }
                    else if (this.held != UsageLock.Held)
                    {
                        this.Open();
                    }
                    else if (this.counting && this.counter.IsFull)
                    {
                        this.closeFailed = !this.Close();
                    }
                    else
                    {
                        this.Save();
                    }
                }
                catch (Exception ex)
                {
                    this.logInfo($"Usage stats: saving failed ({ex.GetType().Name}).");
                }
                finally
                {
                    this.working = false;
                    this.SetCounting();
                }
            }
        }

        // On the main thread, so it doesn't wait for the lock.
        public void Count(UsageAction action)
        {
            if (this.counting)
            {
                this.used.Enqueue(action);
            }
        }

        // On the main thread, as Count. carriedOut: false when the player typed on or emptied the box.
        public void Search(bool carriedOut)
        {
            this.sinceSearch = 0;
            this.searchWaits = carriedOut && this.counting;
        }

        private void CountUsed()
        {
            while (this.used.TryDequeue(out var action))
            {
                this.counter.Count(action);
            }
        }

        // Every answer of the game's API, also one with nothing new. The first after a yes can have what was done before it, so that's skipped.
        public void ProgressCame(IReadOnlyCollection<(int AchievementId, int Steps, bool Finished)> news)
        {
            lock (this.sync)
            {
                if (!this.counting)
                {
                    return;
                }

                if (!this.progressSeen)
                {
                    this.progressSeen = true;
                    return;
                }

                foreach (var (id, steps, finished) in news)
                {
                    this.counter.Progressed(id, steps, finished, this.utcNow());
                }
            }
        }

        // Every few minutes, and at the end. Writes nothing without an answer.
        public void Save()
        {
            lock (this.sync)
            {
                if (!this.IsOpen || this.stopped)
                {
                    return;
                }

                if (this.choiceUnsaved && this.SaveChoice())
                {
                    // It said that it couldn't.
                    this.message = this.message == UsageText.IdNotForgotten ? UsageText.DeleteResult(UsageOutcome.Deleted)
                        : this.message == UsageText.NoNotSaved || this.message == UsageText.DeleteNotSaved ? string.Empty
                        : this.message;
                }

                if (this.Sharing)
                {
                    this.CountUsed();
                    this.SaveCounts();
                }
            }
        }

        // For everything but an answer the player just gave: a yes only goes over the same yes.
        private bool SaveChoice()
        {
            if (this.choice.Answer == UsageChoice.Yes && !this.IsStillYes())
            {
                return false;
            }

            if (this.choice.Answer != UsageChoice.Yes)
            {
                this.KeepNumber(this.files.LoadChoice());
            }

            this.choiceUnsaved = !this.files.Save(this.choice);
            return !this.choiceUnsaved;
        }

        // The data folder can be synced, and another PC may have sent reports under this id meanwhile.
        private void KeepNumber(UsageChoice saved)
        {
            if (saved?.Id != null && saved.Id == this.choice.Id)
            {
                this.choice.LastReport = Math.Max(this.choice.LastReport, saved.LastReport);
            }
        }

        // What's saved has the last word: if it isn't this yes any more, whatever changed it, that's taken over and what was counted is dropped.
        private bool IsStillYes()
        {
            var saved = this.files.LoadChoice();
            if (saved is null)
            {
                return false;
            }

            if (saved.Answer == UsageChoice.Yes && saved.Id == this.choice.Id && saved.Format == this.choice.Format)
            {
                this.KeepNumber(saved);
                return true;
            }

            // Gone or damaged isn't an answer. The id stays, so what's on the server can still be deleted.
            if (saved.Answer is null && saved.Id is null)
            {
                saved.Id = this.choice.Id;
                saved.LastReport = this.choice.LastReport;
            }

            this.choice = saved;
            this.choiceUnsaved = false;
            this.message = string.Empty;
            this.Forget();
            return false;
        }

        // Stops the sharing and drops what's counted and waiting, saves that it's off, has the server delete everything under the id, then forgets
        // the id. When one of these fails it stops there and says so; the id stays, to try again. Doesn't throw.
        public async Task DeleteAsync()
        {
            string id;

            lock (this.sync)
            {
                if (!this.IsOpen || this.choice.Id is null || this.deleting || this.stopped)
                {
                    return;
                }

                id = this.choice.Id;
                this.choice.Answer = UsageChoice.No;
                this.choice.Format = UsageReport.CurrentFormat;
                this.Forget();

                // Off for good before anything is deleted, or a restart could share again under an id the server has let go.
                if (!this.SaveChoice() && !this.files.MarkOff())
                {
                    this.message = UsageText.DeleteNotSaved;
                    return;
                }

                this.deleting = true;
                this.message = UsageText.Deleting;
            }

            var outcome = UsageOutcome.Stopped;

            try
            {
                // After a report that's on its way: one that comes in after the delete would be stored again.
                await this.oneRequest.WaitAsync(this.stop.Token).ConfigureAwait(false);

                try
                {
                    var result = await Task.Run(() => this.sender.DeleteAsync(id, this.stop.Token)).ConfigureAwait(false);
                    outcome = result.Outcome;
                    this.logInfo($"Usage stats: deleting: {outcome} ({result.Detail}).");
                }
                finally
                {
                    _ = this.oneRequest.Release();
                }
            }
            catch (OperationCanceledException)
            {
            }

            lock (this.sync)
            {
                this.deleting = false;
                this.message = UsageText.DeleteResult(outcome);

                // Not after the end: the files may be another Wisp's by now. The id is still there, so it can be deleted again.
                if (outcome == UsageOutcome.Deleted && !this.stopped)
                {
                    this.choice.Id = null;
                    this.choice.LastReport = 0;

                    if (!this.SaveChoice())
                    {
                        this.message = UsageText.IdNotForgotten;
                    }
                }
            }
        }

        // The module unloads. What's counted is saved, and sent at the next start.
        public void Stop()
        {
            this.stop.Cancel();

            lock (this.sync)
            {
                this.Save();
                this.stopped = true;
                this.SetCounting();
                this.files.Release();
            }
        }

        // All of the rest: with the lock held.
        private void SetCounting() => this.counting = this.IsOpen && this.Sharing && !this.IsGone && !this.stopped;

        private TimeSpan Part(TimeSpan spread) => TimeSpan.FromTicks((long)(spread.Ticks * this.chance()));

        private void WaitAtLeast(TimeSpan wait)
        {
            var until = this.utcNow() + wait;
            this.counts.NextSendUtc = this.counts.NextSendUtc > until ? this.counts.NextSendUtc : until;
        }

        private void Forget()
        {
            this.counts = new UsageCounts();
            this.counter.Restart();
            while (this.used.TryDequeue(out _))
            {
            }

            this.searchWaits = false;
            this.sinceLook = 0;
            this.closeFailed = false;
            _ = this.files.DeleteCounts();
            this.SetCounting();
        }

        private void SaveCounts()
        {
            this.counts.Hour = this.counter.Hour;
            _ = this.files.Save(this.counts);
        }

        // Turns what's counted into a waiting report. The number is saved first: used twice, the second report would be lost.
        // False when it can't be.
        private bool Close()
        {
            if (!(this.counter.Hour.Seconds > 0))
            {
                this.counter.NextHour();
                return true;
            }

            if (!this.IsStillYes())
            {
                return false;
            }

            // After it: it can have found a higher number.
            var next = this.choice.Clone();
            next.LastReport++;

            if (!this.files.Save(next))
            {
                return false;
            }

            this.choice = next;
            this.choiceUnsaved = false;

            // Players who started together have a full hour together. Reports that wait already have their time.
            if (this.counts.Waiting.Count == 0)
            {
                this.WaitAtLeast(this.Part(SpreadOfNewReport));
            }

            AddWaiting(this.counts, this.counter.Hour.ToReport(this.choice.Id, this.choice.LastReport));
            this.counter.NextHour();
            this.SaveCounts();
            return true;
        }

        private static void AddWaiting(UsageCounts to, UsageReport report)
        {
            to.Waiting.Add(report);
            to.Waiting.RemoveRange(0, Math.Max(0, to.Waiting.Count - MostWaiting));
        }

        private void SendNext(DateTime now)
        {
            // The longest wait is until tomorrow. More than that is a clock that was wrong.
            if (this.counts.NextSendUtc > now.AddHours(27))
            {
                this.counts.NextSendUtc = now;
            }

            if (this.sending || this.counts.Waiting.Count == 0 || now < this.counts.NextSendUtc)
            {
                return;
            }

            this.sending = true;
            _ = Task.Run(this.SendOneAsync);
        }

        private async Task SendOneAsync()
        {
            try
            {
                await this.oneRequest.WaitAsync(this.stop.Token).ConfigureAwait(false);

                try
                {
                    UsageReport report;
                    lock (this.sync)
                    {
                        report = this.counts.Waiting.FirstOrDefault();
                    }

                    if (report != null)
                    {
                        var result = await this.sender.SendAsync(report, this.stop.Token).ConfigureAwait(false);
                        this.Take(report, result.Outcome, result.Detail);
                    }
                }
                finally
                {
                    _ = this.oneRequest.Release();
                }
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                lock (this.sync)
                {
                    this.sending = false;
                }
            }
        }

        private void Take(UsageReport report, UsageOutcome outcome, string detail)
        {
            lock (this.sync)
            {
                // Not when the player said no meanwhile, or Wisp is on its way out.
                if (this.stopped || outcome == UsageOutcome.Stopped || !this.counts.Waiting.Contains(report))
                {
                    return;
                }

                var now = this.utcNow();

                // The saved answer can't be read just now.
                if (outcome == UsageOutcome.NotAllowed)
                {
                    this.counts.NextSendUtc = now.AddMinutes(1);
                    return;
                }

                // The log goes along with a problem report. Without the report's number, so nobody can look up whose stats go with it.
                if (outcome != UsageOutcome.Stored)
                {
                    this.logInfo($"Usage stats: a report wasn't taken: {outcome} ({detail}).");
                }

                switch (outcome)
                {
                    case UsageOutcome.Stored:
                    case UsageOutcome.Refused:
                        _ = this.counts.Waiting.Remove(report);
                        this.counts.LastSent = report;
                        this.counts.NextSendUtc = now + BetweenReports + this.Part(BetweenReports);
                        break;
                    case UsageOutcome.Gone:
                        this.choice.GoneFor = this.version;
                        this.choiceUnsaved = true;
                        _ = this.SaveChoice();
                        this.SetCounting();
                        break;
                    case UsageOutcome.TooManyToday:
                        this.counts.NextSendUtc = now.Date.AddDays(1).AddMinutes(1) + this.Part(SpreadAfterMidnight);
                        break;
                    case UsageOutcome.TooFast:
                        this.counts.NextSendUtc = now.AddMinutes(1) + this.Part(SpreadAfterBurst);
                        break;
                    default:
                        this.counts.NextSendUtc = now.AddHours(1) + this.Part(SpreadAfterFailure);
                        break;
                }

                if (this.Sharing)
                {
                    this.SaveCounts();
                }
            }
        }

        // Called by the sender, right before a request, so not on the main thread: it reads the file.
        private bool MaySend(string id)
        {
            lock (this.sync)
            {
                return this.counting && !this.deleting && this.choice.Id == id && this.IsStillYes();
            }
        }

        private bool MayDelete(string id)
        {
            lock (this.sync)
            {
                return this.deleting && this.choice.Id == id;
            }
        }

        public sealed class State
        {
            public bool Asking { get; set; }

            // Asking, after a yes to a shorter list.
            public bool AsksAgain { get; set; }

            public bool Sharing { get; set; }

            public bool CanAnswer { get; set; }

            public bool CanDelete { get; set; }

            public string Message { get; set; }
        }
    }
}
