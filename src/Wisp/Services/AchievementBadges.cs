// 1.1.0: which achievements give a mastery point, a title or an item to keep. From a file that ships with Wisp (tools/make_badges.py), so
// it's there at once and for all of them. Only an achievement newer than the file is looked up in the API. No Blish in it, so the tests
// compile it; BadgeSource has the API's side.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Wisp.Interfaces;
using Wisp.Models;

namespace Wisp.Services
{
    // A reward in an achievement's API record.
    public readonly struct BadgeReward
    {
        public BadgeReward(string type, int id, string region = null)
        {
            this.Type = type;
            this.Id = id;
            this.Region = region;
        }

        public string Type { get; }

        public int Id { get; }

        public string Region { get; }
    }

    // Keep the same as is_kept in tools/make_badges.py. The words as the API writes them.
    public static class KeptItems
    {
        private static readonly HashSet<string> Types = new HashSet<string> { "Weapon", "Armor", "Back", "MiniPet" };
        private static readonly HashSet<string> Unlocks = new HashSet<string> { "Ms", "GliderSkin", "Outfit", "Minipet", "JadeBotSkin", "MagicDoorSkin" };

        // Skins the API calls a plain consumable: Kryptis Skyscale.
        private static readonly HashSet<int> Ids = new HashSet<int> { 100245 };

        public static bool IsKept(int id, string type, string consumableType, string unlockType)
            => Types.Contains(type) || Ids.Contains(id) || (type == "Consumable" && (consumableType == "Transmutation" || (unlockType != null && Unlocks.Contains(unlockType))));
    }

    public sealed class AchievementBadges
    {
        public const string FileName = "achievement_badges.json";

        // A page of cards asks one by one.
        private static readonly TimeSpan GatherFor = TimeSpan.FromMilliseconds(300);

        private readonly Func<int, IReadOnlyList<BadgeReward>> rewardsOf;
        private readonly Action<IReadOnlyCollection<int>> askForRecords;
        private readonly Func<IReadOnlyCollection<int>, Task<IReadOnlyDictionary<int, string>>> titleNames;
        private readonly Func<IReadOnlyCollection<int>, Task<IReadOnlyDictionary<int, string>>> keptItemNames;
        private readonly IGameProgressSource progress;
        private readonly Action<string> logWarn;
        private readonly TimeSpan gatherFor;
        private readonly Func<DateTime> utcNow;

        private readonly RetryBackoff backoff = new RetryBackoff();
        private readonly ConcurrentDictionary<int, Badges> lookedUp = new ConcurrentDictionary<int, Badges>();
        private readonly object sync = new object();
        private readonly HashSet<int> wanted = new HashSet<int>();
        private bool scheduled;

        // Nothing is newer until the file is in: without it there are no badges, and no requests for thousands of achievements.
        private int newest = int.MaxValue;
        private IReadOnlyDictionary<int, Badges> shipped = new Dictionary<int, Badges>();

        // The ones in the file that share their mastery point, by that point.
        private ILookup<int, int> sharing = Enumerable.Empty<int>().ToLookup(id => id);

        // Whose mastery point another one gave, when Changed was last told.
        private HashSet<int> taken = new HashSet<int>();
        private readonly object takenSync = new object();

        // rewardsOf: null while there's no record. The two name functions leave out what the API doesn't know (or isn't kept), and throw when it
        // can't be reached.
        public AchievementBadges(
            Func<int, IReadOnlyList<BadgeReward>> rewardsOf,
            Action<IReadOnlyCollection<int>> askForRecords,
            Func<IReadOnlyCollection<int>, Task<IReadOnlyDictionary<int, string>>> titleNames,
            Func<IReadOnlyCollection<int>, Task<IReadOnlyDictionary<int, string>>> keptItemNames,
            IGameProgressSource progress,
            Action<string> logWarn,
            TimeSpan? gatherFor = null,
            Func<DateTime> utcNow = null)
        {
            this.rewardsOf = rewardsOf;
            this.askForRecords = askForRecords;
            this.titleNames = titleNames;
            this.keptItemNames = keptItemNames;
            this.progress = progress;
            this.logWarn = logWarn;
            this.gatherFor = gatherFor ?? GatherFor;
            this.utcNow = utcNow ?? (() => DateTime.UtcNow);
            progress.PlayerAchievementsLoaded += this.ProgressCame;
        }

        // A newer achievement turned out to have a badge, or progress took a shared mastery point away or brought it back. On any thread.
        public event Action Changed;

        // The look-up that's running, for the tests.
        public Task Idle { get; private set; } = Task.CompletedTask;

        public async Task LoadAsync(Func<Stream> open)
        {
            try
            {
                using (var stream = open())
                {
                    var file = await JsonSerializer.DeserializeAsync<BadgeFile>(stream).ConfigureAwait(false);
                    this.sharing = file.Achievements.Where(a => a.Value.Point != 0).ToLookup(a => a.Value.Point, a => a.Key);
                    this.shipped = file.Achievements;
                    this.newest = file.Newest;
                }
            }
            catch (Exception ex)
            {
                this.logWarn($"{FileName} can't be read, so there are no badges: {ex.Message}");
            }
        }

        public bool IsNewer(int achievementId) => achievementId > this.newest;

        // Whether its badges can become others while Wisp runs.
        public bool CanChange(int achievementId) => this.IsNewer(achievementId) || this.Given(achievementId).Point != 0;

        // What it gives this account. Never null.
        public Badges Of(int achievementId)
        {
            var badges = this.Given(achievementId);
            return this.IsTaken(achievementId, badges) ? badges.WithoutMastery() : badges;
        }

        // The account's progress came in or changed.
        private void ProgressCame()
        {
            if (this.UpdateTaken())
            {
                this.Changed?.Invoke();
            }
        }

        // Asks for what's newer than the file and not known yet; the rest costs nothing. Changed says when there's something to show.
        public void LookUp(IEnumerable<int> achievementIds)
        {
            var ids = achievementIds.Where(id => this.IsNewer(id) && !this.lookedUp.ContainsKey(id)).Distinct().ToList();

            if (ids.Count == 0)
            {
                return;
            }

            lock (this.sync)
            {
                this.wanted.UnionWith(ids);
            }

            this.askForRecords(ids);
            this.RecordsCame();
        }

        // Records of achievements came in, maybe of some that are wanted here.
        public void RecordsCame()
        {
            List<int> waiting;

            lock (this.sync)
            {
                waiting = this.scheduled ? new List<int>() : this.wanted.ToList();
            }

            if (!waiting.Any(this.IsReady))
            {
                return;
            }

            lock (this.sync)
            {
                if (!this.scheduled)
                {
                    this.scheduled = true;
                    this.Idle = Task.Run(this.ResolveAsync);
                }
            }
        }

        private Badges Given(int achievementId)
            => this.shipped.TryGetValue(achievementId, out var badges) || this.lookedUp.TryGetValue(achievementId, out badges) ? badges : Badges.None;

        // A few achievements give the same mastery point, like the races' stories. The account gets it once, and then the game shows it only on
        // those that are done. (A newer one that shares the point of a single one in the file isn't noticed until the file is made again.)
        private bool IsTaken(int achievementId, Badges badges)
            => badges.Point != 0
                && !this.progress.IsDoneInGame(achievementId)
                && this.sharing[badges.Point].Concat(this.lookedUp.Where(a => a.Value.Point == badges.Point).Select(a => a.Key)).Any(this.progress.IsDoneInGame);

        private bool UpdateTaken()
        {
            // Worked out in here too, or an older answer could be stored after a newer one.
            lock (this.takenSync)
            {
                var now = new HashSet<int>(this.sharing.SelectMany(ids => ids).Concat(this.lookedUp.Keys).Where(id => this.IsTaken(id, this.Given(id))));
                var changed = !now.SetEquals(this.taken);
                this.taken = now;
                return changed;
            }
        }

        private bool IsReady(int achievementId) => !this.backoff.Blocked(achievementId, this.utcNow()) && this.rewardsOf(achievementId) != null;

        private async Task ResolveAsync()
        {
            await Task.Delay(this.gatherFor).ConfigureAwait(false);
            List<int> waiting;

            lock (this.sync)
            {
                this.scheduled = false;
                waiting = this.wanted.ToList();
            }

            var batch = waiting.Where(this.IsReady).ToDictionary(id => id, id => this.rewardsOf(id));

            lock (this.sync)
            {
                this.wanted.ExceptWith(batch.Keys);
            }

            try
            {
                var titles = await Names(batch, "Title", this.titleNames).ConfigureAwait(false);
                var items = await Names(batch, "Item", this.keptItemNames).ConfigureAwait(false);

                foreach (var achievement in batch)
                {
                    this.lookedUp[achievement.Key] = Read(achievement.Value, titles, items);
                }

                this.backoff.Succeeded(batch.Keys);
            }
            catch (Exception ex)
            {
                this.backoff.Failed(batch.Keys, this.utcNow());

                lock (this.sync)
                {
                    this.wanted.UnionWith(batch.Keys);
                }

                this.logWarn($"Couldn't look up the badges of {batch.Count} new achievement(s): {ex.Message}");
                return;
            }

            if (this.UpdateTaken() | batch.Keys.Any(id => this.Of(id).Shown.Count > 0))
            {
                this.Changed?.Invoke();
            }
        }

        private static async Task<IReadOnlyDictionary<int, string>> Names(Dictionary<int, IReadOnlyList<BadgeReward>> batch, string type, Func<IReadOnlyCollection<int>, Task<IReadOnlyDictionary<int, string>>> fetch)
        {
            var ids = batch.Values.SelectMany(r => r).Where(r => r.Type == type).Select(r => r.Id).Distinct().ToList();
            return ids.Count == 0 ? new Dictionary<int, string>() : await fetch(ids).ConfigureAwait(false);
        }

        private static Badges Read(IReadOnlyList<BadgeReward> rewards, IReadOnlyDictionary<int, string> titles, IReadOnlyDictionary<int, string> items)
        {
            var badges = new Badges();

            foreach (var reward in rewards)
            {
                if (reward.Type == "Mastery")
                {
                    badges.Mastery = reward.Region ?? string.Empty;
                    badges.Point = reward.Id;
                }
                else if (reward.Type == "Title")
                {
                    badges.Title = titles.TryGetValue(reward.Id, out var title) ? Plain(title) : string.Empty;
                }
                else if (reward.Type == "Item" && items.TryGetValue(reward.Id, out var item))
                {
                    badges.Item = Plain(item);
                }
            }

            return badges;
        }

        // Without the game's color tags, which a few titles have.
        private static string Plain(string name) => Regex.Replace(name ?? string.Empty, "</?c(=[^>]*)?>", string.Empty).Trim();

        private sealed class BadgeFile
        {
            [JsonPropertyName("newest")]
            public int Newest { get; set; }

            [JsonPropertyName("achievements")]
            public Dictionary<int, Badges> Achievements { get; set; }
        }
    }
}
