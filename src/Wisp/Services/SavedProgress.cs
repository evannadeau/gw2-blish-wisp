using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // 0.27.0: the account's achievement progress as Wisp keeps it between sessions, so the guide works before Blish hands over the
    // API key. Blish-free, so the test project links it.
    public sealed class SavedProgress
    {
        public SavedProgress(DateTime savedUtc, IEnumerable<SavedAchievement> achievements, IReadOnlyDictionary<int, string> resets, string account = null, bool severalAccounts = false)
        {
            this.Account = account;
            this.SeveralAccounts = severalAccounts;
            this.SavedUtc = savedUtc;
            this.Achievements = achievements.ToList();
            this.Resets = resets;
        }

        // 1.1.0: whose it is (AccountKey), and whether this PC has had more than one (ProgressOwner). Null and false in older files.
        public string Account { get; }

        public bool SeveralAccounts { get; }

        // When the game's API was asked for it.
        public DateTime SavedUtc { get; }

        public IReadOnlyList<SavedAchievement> Achievements { get; }

        // GameReset.Daily or Weekly, by achievement. Every one Wisp has ever seen the API record of, also when the account's answer leaves
        // it out: that answer doesn't say what resets, and at the next start the records aren't in yet either.
        public IReadOnlyDictionary<int, string> Resets { get; }

        // What has reset since the save. learned: the same for records that came in this session, or null.
        public ISet<int> ResetBy(DateTime nowUtc, Func<int, string> learned)
            => new HashSet<int>(this.Achievements
                .Select(a => a.Id)
                .Where(id => GameReset.Passed(this.Resets.TryGetValue(id, out var saved) ? saved : learned(id), this.SavedUtc, nowUtc)));

        // As it counts once these have reset: back at nothing done. They keep Unlocked, or they would show a lock.
        public IReadOnlyList<SavedAchievement> Without(ISet<int> reset)
            => this.Achievements
                .Select(a => !reset.Contains(a.Id) ? a : new SavedAchievement
                {
                    Id = a.Id,
                    Max = a.Max,
                    Repeated = a.Repeated,
                    Unlocked = a.Unlocked,
                })
                .ToList();
    }

    // One achievement in the file. The same fields as the API's account record.
    public sealed class SavedAchievement
    {
        public int Id { get; set; }

        public List<int> Bits { get; set; }

        public int Current { get; set; }

        public int Max { get; set; }

        public bool Done { get; set; }

        public int? Repeated { get; set; }

        public bool? Unlocked { get; set; }
    }

    // The game's reset times: every day at 00:00 UTC, every week on Monday at 07:30 UTC.
    public static class GameReset
    {
        public const string Daily = "daily";
        public const string Weekly = "weekly";

        private static readonly TimeSpan WeeklyTime = new TimeSpan(7, 30, 0);

        public static DateTime LastDaily(DateTime nowUtc) => nowUtc.Date;

        public static DateTime LastWeekly(DateTime nowUtc)
        {
            var day = (nowUtc - WeeklyTime).Date;
            var sinceMonday = ((int)day.DayOfWeek + 6) % 7;
            return day.AddDays(-sinceMonday) + WeeklyTime;
        }

        // A save from the future means the PC's clock was changed, so nobody knows: it counts as reset.
        public static bool Passed(string resets, DateTime savedUtc, DateTime nowUtc)
            => resets == Daily ? savedUtc < LastDaily(nowUtc) || savedUtc > nowUtc
                : resets == Weekly && (savedUtc < LastWeekly(nowUtc) || savedUtc > nowUtc);
    }
}
