using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // 0.27.0: the account's achievement progress as Wisp keeps it between sessions, so the guide works before Blish hands over the
    // API key. Blish-free, so the test project links it.
    public sealed class SavedProgress
    {
        public SavedProgress(DateTime savedUtc, IEnumerable<SavedAchievement> achievements)
        {
            this.SavedUtc = savedUtc;
            this.Achievements = achievements.ToList();
        }

        // When the game's API was asked for it.
        public DateTime SavedUtc { get; }

        public IReadOnlyList<SavedAchievement> Achievements { get; }

        // As it counts now: a daily or weekly that has reset since is back at nothing done. It keeps Unlocked, or it would show a lock.
        public IReadOnlyList<SavedAchievement> At(DateTime nowUtc)
            => this.Achievements
                .Select(a => !GameReset.Passed(a.Resets, this.SavedUtc, nowUtc) ? a : new SavedAchievement
                {
                    Id = a.Id,
                    Max = a.Max,
                    Repeated = a.Repeated,
                    Unlocked = a.Unlocked,
                    Resets = a.Resets,
                })
                .ToList();
    }

    // One achievement in the file. The same fields as the API's account record, plus Resets.
    public sealed class SavedAchievement
    {
        public int Id { get; set; }

        public List<int> Bits { get; set; }

        public int Current { get; set; }

        public int Max { get; set; }

        public bool Done { get; set; }

        public int? Repeated { get; set; }

        public bool? Unlocked { get; set; }

        // GameReset.Daily or Weekly. Null when it doesn't reset, or when Wisp hasn't seen its API record: the account's answer doesn't
        // say. It's saved because at the next start those records aren't in yet either.
        public string Resets { get; set; }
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
