using Blish_HUD;
using Wisp.Interfaces;
using Wisp.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.Services
{
    public class SessionSummaryService : ISessionSummaryService
    {
        private readonly IAchievementService achievementService;
        private readonly IBitAlignmentService bitAlignmentService;
        private readonly IAchievementTrackerService achievementTrackerService;
        private readonly Logger logger;

        // Accumulated across every poll for the session, not just the immediately-previous one: a poll
        // response that's ever missing an entry (Blish cache hiccup, partial response) must not make the
        // next poll see that id as "new" again and re-count it.
        // 1.1.0: a new one for another account, so a diff still running goes on with its own.
        private sealed class Baseline
        {
            public readonly HashSet<int> EverSeenDoneIds = new HashSet<int>();
            public readonly Dictionary<int, int> MaxBitCountById = new Dictionary<int, int>();
        }

        private Baseline baseline = new Baseline();

        // Phase 56 (review item 22): OnPlayerAchievementsLoaded runs on the main thread from a manual
        // tick and on the pool from the poll, and each one launches a diff task -- so the baseline and
        // sweep are under a lock, and the diffs (which read-modify-write Summary across an API await)
        // run one at a time.
        private readonly object baselineLock = new object();
        private readonly SemaphoreSlim diffGate = new SemaphoreSlim(1, 1);

        public SessionSummary Summary { get; private set; } = new SessionSummary();

        public event Action Changed;

        public event Action<int> AchievementCompleted;

        public event Action<int> AchievementStartedAgain;

        public event Action<IReadOnlyCollection<(int AchievementId, int Steps, bool Finished)>> ProgressCame;

        // Separate from EverSeenDoneIds: that one governs session stats (so AP isn't double counted),
        // this one only stops the "Done:" toast repeating for something already dealt with.
        private readonly CompletionLatch completionFired = new CompletionLatch();

        public SessionSummaryService(IAchievementService achievementService, IBitAlignmentService bitAlignmentService, IAchievementTrackerService achievementTrackerService, Logger logger)
        {
            this.achievementService = achievementService;
            this.bitAlignmentService = bitAlignmentService;
            this.achievementTrackerService = achievementTrackerService;
            this.logger = logger;

            this.achievementService.PlayerAchievementsLoaded += this.OnPlayerAchievementsLoaded;
        }

        public string GetSummaryLine()
        {
            var parts = new List<string>();

            if (this.Summary.ApGained > 0)
            {
                parts.Add($"+{this.Summary.ApGained} AP");
            }

            if (this.Summary.CompletedAchievementNames.Count > 0)
            {
                parts.Add($"{this.Summary.CompletedAchievementNames.Count} completed");
            }

            if (this.Summary.BitsTicked > 0)
            {
                parts.Add($"{this.Summary.BitsTicked} steps");
            }

            return parts.Count == 0 ? null : $"This session: {string.Join(" · ", parts)}";
        }

        public void TargetListLoaded()
        {
            lock (this.baselineLock)
            {
                this.completionFired.TargetListLoaded = true;
            }

            this.OnPlayerAchievementsLoaded();
        }

        private void OnPlayerAchievementsLoaded()
        {
            Baseline baseline;
            IReadOnlyList<int> fireCompleted;
            IReadOnlyList<int> startedAgain;
            Dictionary<int, (int Current, bool Done, int BitCount)> current;
            var runDiff = false;

            // Everything is read inside the lock too: two looks at once would otherwise be able to report in the wrong order.
            lock (this.baselineLock)
            {
                // 0.27.0: not for saved progress, which is neither a baseline nor news. A manual tick raises this event too, also before the
                // account's own progress is in. Asked before the snapshot, or one of saved progress could pass for the account's.
                var account = this.achievementService.AccountSwitches;
                var accountsOwn = this.achievementService.ApiStatus == AchievementApiStatus.Ok;
                current = this.BuildSnapshot();
                var tracked = this.achievementTrackerService.ActiveAchievements.ToList();
                var finished = new HashSet<int>(tracked.Where(this.achievementService.HasFinishedAchievement));
                var oldNews = new HashSet<int>(finished.Where(this.achievementService.IsOldNews));

                // Half of one account's and half of the other's. This event comes again with the new progress.
                if (account != this.achievementService.AccountSwitches)
                {
                    return;
                }

                // Independently of the stats diff below: anything still tracked that is now finished should leave the Track window.
                // This can't ride on EverSeenDoneIds, which is a one-way latch for session stats -- if an achievement is first seen
                // done at a moment when it isn't tracked (or while completion data is briefly incomplete), that latch is spent and
                // auto-untrack could never fire for it again. Its own latch, keyed on having actually acted, and only ever consulted
                // for achievements tracked right now.
                CompletionLook look;
                (look, fireCompleted, startedAgain) = this.completionFired.Look(
                    accountsOwn,
                    current.Where(kv => kv.Value.Done).Select(kv => kv.Key),
                    tracked,
                    finished.Contains,
                    id => this.bitAlignmentService.Resets(id) == true,
                    heard: this.AchievementCompleted != null,
                    account: account,
                    oldNews: oldNews.Contains);

                if (look == CompletionLook.None)
                {
                    return;
                }

                if (look == CompletionLook.First)
                {
                    // First real load is the session baseline, not a diff. Seed the ever-seen state from it
                    // so later polls diff against "have we ever seen this done / this many bits" rather than
                    // just the immediately-previous poll. What fires now isn't counted toward this session's stats.
                    this.baseline = new Baseline();

                    foreach (var entry in current)
                    {
                        if (entry.Value.Done)
                        {
                            _ = this.baseline.EverSeenDoneIds.Add(entry.Key);
                        }

                        this.baseline.MaxBitCountById[entry.Key] = entry.Value.BitCount;
                    }
                }

                runDiff = look == CompletionLook.Later;
                baseline = this.baseline;
            }

            // Subscribers (Module marshals to the main thread) are invoked outside the lock.
            foreach (var id in fireCompleted)
            {
                this.AchievementCompleted?.Invoke(id);
            }

            foreach (var id in startedAgain)
            {
                this.AchievementStartedAgain?.Invoke(id);
            }

            if (runDiff)
            {
                _ = Task.Run(() => this.DiffAndUpdateAsync(current, baseline));
            }
        }

        private Dictionary<int, (int Current, bool Done, int BitCount)> BuildSnapshot()
        {
            var result = new Dictionary<int, (int, bool, int)>();

            var achievements = this.achievementService.PlayerAchievements;

            if (achievements != null)
            {
                foreach (var achievement in achievements)
                {
                    // HasFinishedAchievement, not achievement.Done: a manually completed achievement is
                    // finished for our purposes the moment the last step is ticked, so the "Done:" toast
                    // and auto-untrack fire then rather than minutes later when the API agrees.
                    result[achievement.Id] = (achievement.Current, this.achievementService.HasFinishedAchievement(achievement.Id), achievement.Bits?.Count ?? 0);
                }
            }

            return result;
        }

        private async Task DiffAndUpdateAsync(Dictionary<int, (int Current, bool Done, int BitCount)> current, Baseline baseline)
        {
            await this.diffGate.WaitAsync();

            try
            {
                var newlyDoneIds = new List<int>();
                var bitsTicked = 0;
                var news = new List<(int, int, bool)>();

                foreach (var entry in current)
                {
                    var previousMaxBitCount = baseline.MaxBitCountById.TryGetValue(entry.Key, out var p) ? p : 0;

                    var newlyDone = entry.Value.Done && !baseline.EverSeenDoneIds.Contains(entry.Key);
                    var newSteps = Math.Max(0, entry.Value.BitCount - previousMaxBitCount);

                    if (newlyDone || newSteps > 0)
                    {
                        news.Add((entry.Key, newSteps, newlyDone));
                    }

                    if (newlyDone)
                    {
                        newlyDoneIds.Add(entry.Key);
                        _ = baseline.EverSeenDoneIds.Add(entry.Key);
                    }

                    if (newSteps > 0)
                    {
                        bitsTicked += newSteps;
                        baseline.MaxBitCountById[entry.Key] = entry.Value.BitCount;
                    }
                }

                this.ProgressCame?.Invoke(news);

                if (newlyDoneIds.Count == 0 && bitsTicked == 0)
                {
                    return;
                }

                var apGained = 0;
                var completedNames = new List<string>();

                if (newlyDoneIds.Count > 0)
                {
                    var apiAchievements = await this.FetchAchievementPointsAsync(newlyDoneIds);

                    foreach (var id in newlyDoneIds)
                    {
                        if (apiAchievements.TryGetValue(id, out var points))
                        {
                            apGained += points;
                        }

                        var name = this.achievementService.Achievements?.FirstOrDefault(a => a.Id == id)?.Name;
                        completedNames.Add(name ?? $"#{id}");
                    }
                }

                this.Summary = new SessionSummary
                {
                    ApGained = this.Summary.ApGained + apGained,
                    CompletedAchievementNames = this.Summary.CompletedAchievementNames.Concat(completedNames).ToList(),
                    BitsTicked = this.Summary.BitsTicked + bitsTicked,
                };

                this.Changed?.Invoke();

                foreach (var id in newlyDoneIds)
                {
                    this.AchievementCompleted?.Invoke(id);
                }
            }
            catch (Exception ex)
            {
                this.logger.Error(ex, "Session summary: failed to update.");
            }
            finally
            {
                _ = this.diffGate.Release();
            }
        }

        // Phase 23: shares BitAlignmentService's id->Achievement cache/fetch instead of its own.
        private async Task<Dictionary<int, int>> FetchAchievementPointsAsync(IReadOnlyList<int> ids)
        {
            var achievements = await this.bitAlignmentService.GetAchievementsAsync(ids);
            return achievements.ToDictionary(kv => kv.Key, kv => kv.Value.Tiers?.Sum(t => t.Points) ?? 0);
        }
    }
}
