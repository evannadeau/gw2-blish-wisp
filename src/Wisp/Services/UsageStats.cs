// 0.31.0 (docs/USAGE-STATS.md): the usage stats: the player's answer, counting, the waiting reports, sending and deleting. It lives as long
// as the module. No Blish in it, so the tests compile it.
using System;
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

        private const double LookSeconds = 1;

        // After a hitch: a second look isn't minutes of play.
        private const double MostLookSeconds = 5;

        // Update, the buttons and the counts come from the main thread; progress, saves and the sending from any.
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

        // The answer can't be read, so there's no asking, counting or sending until Blish starts again.
        private readonly bool unreadable;
        private UsageChoice choice;
        private bool choiceUnsaved;
        private UsageCounts counts = new UsageCounts();
        private DateTime nextCloseUtc;
        private double sinceLook;
        private bool lookFailed;
        private bool progressSeen;
        private bool sending;
        private bool deleting;
        private bool stopped;
        private string message = string.Empty;

        // Read each frame without the lock.
        private volatile bool counting;

        // look: how things are now; called on the main thread, once a second and only after a yes. newId, utcNow: for the tests.
        public UsageStats(UsageFiles files, WispServer server, string version, Func<UsageSample> look, Action<string> logInfo, Func<DateTime> utcNow = null, Func<string> newId = null)
        {
            this.files = files;
            this.version = UsageReport.VersionOf(version);
            this.look = look;
            this.logInfo = logInfo;
            this.utcNow = utcNow ?? (() => DateTime.UtcNow);
            this.newId = newId ?? (() => Guid.NewGuid().ToString());
            this.sender = new UsageSender(server, this.MaySend, this.MayDelete);
            this.counter = new UsageCounter(this.version);

            var loaded = files.LoadChoice();
            this.unreadable = loaded is null;
            this.choice = loaded ?? new UsageChoice();
            this.progressSeen = this.Sharing;

            if (this.Sharing)
            {
                this.counts = files.LoadCounts();
                _ = this.counts.Waiting.RemoveAll(r => r?.Id != this.choice.Id);
                this.counts.LastSent = this.counts.LastSent?.Id == this.choice.Id ? this.counts.LastSent : null;
                this.counter.Continue(this.counts.Hour);

                // The last part-hour of the session before.
                _ = this.Close();
            }
            else if (!this.unreadable)
            {
                _ = files.DeleteCounts();
            }

            this.SetCounting();
        }

        public State Now
        {
            get
            {
                lock (this.sync)
                {
                    return new State
                    {
                        Asking = this.Asking,
                        Sharing = this.Sharing,
                        CanAnswer = !this.unreadable && !this.deleting,
                        CanDelete = this.choice.Id != null && !this.deleting,
                        Message = this.message.Length > 0 ? this.message
                            : this.unreadable ? UsageText.Unreadable
                            : this.Sharing && this.IsGone ? UsageText.Gone
                            : !this.Sharing && this.choice.Id != null ? UsageText.StillStored
                            : string.Empty,
                    };
                }
            }
        }

        // Asked each frame by the question.
        public bool IsAsking
        {
            get
            {
                lock (this.sync)
                {
                    return this.Asking;
                }
            }
        }

        // A no holds for a longer list too; a yes doesn't.
        private bool Asking => !this.unreadable && !this.deleting && this.choice.Answer != UsageChoice.No && !this.Sharing;

        private bool Sharing => this.choice.Answer == UsageChoice.Yes && this.choice.Format == UsageReport.CurrentFormat;

        private bool IsGone => this.choice.GoneFor == this.version;

        // For the "See what's sent" window.
        public string WhatsSent()
        {
            lock (this.sync)
            {
                var hour = this.Sharing && this.counter.Hour.Seconds > 0 ? this.counter.Hour.ToReport(this.choice.Id, this.choice.LastReport + 1) : null;
                return UsageText.WhatsSent(this.Sharing, this.counts.LastSent, this.counts.Waiting.Count, hour);
            }
        }

        // The question's buttons and the checkbox. A no after a yes stops it and deletes what's counted; the id stays, for deleting.
        public void Answer(bool share)
        {
            lock (this.sync)
            {
                if (this.unreadable || this.deleting || this.stopped || (share ? this.Sharing : this.choice.Answer == UsageChoice.No))
                {
                    return;
                }

                var next = this.choice.Clone();
                next.Answer = share ? UsageChoice.Yes : UsageChoice.No;
                next.Format = UsageReport.CurrentFormat;

                if (share && next.Id is null)
                {
                    next.Id = this.newId();
                    next.LastReport = 0;
                }

                var saved = this.files.Save(next);
                this.message = saved ? string.Empty : share ? UsageText.YesNotSaved : UsageText.NoNotSaved;

                if (share && !saved)
                {
                    return;
                }

                // A no holds from here on, saved or not.
                this.choice = next;
                this.choiceUnsaved = !saved;
                this.progressSeen = false;
                this.Forget();
            }
        }

        // Every frame, on the main thread. Next to nothing except once a second.
        public void Update(double seconds)
        {
            if (!this.counting)
            {
                return;
            }

            this.sinceLook += seconds;
            if (this.sinceLook < LookSeconds)
            {
                return;
            }

            var elapsed = Math.Min(this.sinceLook, MostLookSeconds);
            this.sinceLook = 0;

            try
            {
                var sample = this.look();
                var now = this.utcNow();

                lock (this.sync)
                {
                    if (!this.counting)
                    {
                        return;
                    }

                    // Full, and its number couldn't be saved yet.
                    if (!this.counter.IsFull)
                    {
                        this.counter.Look(sample, elapsed, now);
                    }

                    if (this.counter.IsFull && now >= this.nextCloseUtc && !this.Close())
                    {
                        this.nextCloseUtc = now.AddMinutes(1);
                    }

                    this.SendNext(now);
                }
            }
            catch (Exception ex)
            {
                if (!this.lookFailed)
                {
                    this.lookFailed = true;
                    this.logInfo($"Usage stats: a look failed ({ex.GetType().Name}); said once.");
                }
            }
        }

        public void Count(UsageAction action)
        {
            if (!this.counting)
            {
                return;
            }

            lock (this.sync)
            {
                if (this.counting)
                {
                    this.counter.Count(action);
                }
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

        // With Wisp's other saves. Writes nothing without a yes.
        public void Save()
        {
            lock (this.sync)
            {
                if (this.choiceUnsaved)
                {
                    this.choiceUnsaved = !this.files.Save(this.choice);
                }

                if (this.Sharing)
                {
                    this.SaveCounts();
                }
            }
        }

        // Stops the sharing, drops what's counted and waiting, has the server delete everything under the id, then forgets the id. When that
        // doesn't work the id stays, to try again. Doesn't throw.
        public async Task DeleteAsync()
        {
            string id;

            lock (this.sync)
            {
                if (this.choice.Id is null || this.deleting || this.stopped)
                {
                    return;
                }

                id = this.choice.Id;
                this.deleting = true;
                this.message = UsageText.Deleting;
                this.choice.Answer = UsageChoice.No;
                this.choice.Format = UsageReport.CurrentFormat;
                this.choiceUnsaved = !this.files.Save(this.choice);
                this.Forget();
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

                if (outcome == UsageOutcome.Deleted)
                {
                    this.choice.Id = null;
                    this.choice.LastReport = 0;
                    this.choiceUnsaved = !this.files.Save(this.choice);
                }
            }
        }

        // The module unloads. What's counted is saved, and sent at the next start.
        public void Stop()
        {
            this.stop.Cancel();
            this.Save();

            lock (this.sync)
            {
                this.stopped = true;
                this.SetCounting();
            }
        }

        // All of the rest: with the lock held.
        private void SetCounting() => this.counting = this.Sharing && !this.IsGone && !this.stopped;

        private void Forget()
        {
            this.counts = new UsageCounts();
            this.counter.Restart();
            this.sinceLook = 0;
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

            this.choice.LastReport++;
            if (!this.files.Save(this.choice))
            {
                this.choice.LastReport--;
                return false;
            }

            this.counts.Waiting.Add(this.counter.Hour.ToReport(this.choice.Id, this.choice.LastReport));
            this.counts.Waiting.RemoveRange(0, Math.Max(0, this.counts.Waiting.Count - MostWaiting));
            this.counter.NextHour();
            this.SaveCounts();
            return true;
        }

        private void SendNext(DateTime now)
        {
            // The longest wait is until tomorrow. More than that is a clock that was wrong.
            if (this.counts.NextSendUtc > now.AddHours(25))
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
                if (outcome == UsageOutcome.Stopped || outcome == UsageOutcome.NotAllowed || !this.counts.Waiting.Contains(report))
                {
                    return;
                }

                var now = this.utcNow();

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
                        this.counts.NextSendUtc = now + BetweenReports;
                        break;
                    case UsageOutcome.Gone:
                        this.choice.GoneFor = this.version;
                        this.choiceUnsaved = !this.files.Save(this.choice);
                        this.SetCounting();
                        break;
                    case UsageOutcome.TooManyToday:
                        this.counts.NextSendUtc = now.Date.AddDays(1).AddMinutes(1);
                        break;
                    case UsageOutcome.TooFast:
                        this.counts.NextSendUtc = now.AddMinutes(1);
                        break;
                    default:
                        this.counts.NextSendUtc = now.AddHours(1);
                        break;
                }

                this.SaveCounts();
            }
        }

        // Called by the sender, right before a request.
        private bool MaySend(string id)
        {
            lock (this.sync)
            {
                return this.counting && !this.deleting && this.choice.Id == id;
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

            public bool Sharing { get; set; }

            public bool CanAnswer { get; set; }

            public bool CanDelete { get; set; }

            public string Message { get; set; }
        }
    }
}
