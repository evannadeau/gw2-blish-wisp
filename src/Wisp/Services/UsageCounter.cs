// 0.31.0 (docs/USAGE-STATS.md): counts one hour of play for a usage report. No Blish in it, so the tests compile it. Not thread-safe:
// UsageStats has the lock.
using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Models;

namespace Wisp.Services
{
    public enum UsageAction
    {
        PointsShown,
        RouteByHand,
        HideAll,
        HideStory,
        Restore,
        CardEye,
    }

    public enum UsageWisp
    {
        None,
        Flat,
        World,
    }

    // How things are at one moment. Only looked at; what has a name or an id in it here goes no further than UsageCounter.
    public sealed class UsageSample
    {
        // In the game world: not character select, a loading screen or a cutscene.
        public bool InGame { get; set; }

        public string Character { get; set; }

        public int TrackedStory { get; set; }

        public int TrackedOther { get; set; }

        public int TrackedPackItems { get; set; }

        public bool TargetList { get; set; }

        public UsageWisp Wisp { get; set; }

        public bool Arrows { get; set; }

        // The achievements the wisp or an arrow leads to.
        public IReadOnlyCollection<int> GuidedTo { get; set; } = Array.Empty<int>();

        public bool BhudLens { get; set; }

        public bool Pathing { get; set; }

        public PackItemsMode PackItems { get; set; }

        // One of MainWindowTabs, while the Wisp window shows it.
        public string Tab { get; set; }

        public bool Inspector { get; set; }

        public int PathingProfiles { get; set; }

        // The bits of UsageFeatures that are on.
        public int On { get; set; }

        // UsageCounter.Share, or null when it can't be known.
        public int? AchievementsDone { get; set; }

        public int? StoryDone { get; set; }
    }

    // What's counted so far, as it's saved. No names and no ids.
    public sealed class UsageHour
    {
        // The Wisp it was counted with: the last part of an hour is only sent at the next start, maybe by a newer one.
        public string Wisp { get; set; }

        public double Seconds { get; set; }

        public int TrackedStory { get; set; }

        public int TrackedOther { get; set; }

        public int TrackedPackItems { get; set; }

        public bool TargetList { get; set; }

        public double FlatSeconds { get; set; }

        public double WorldSeconds { get; set; }

        public double ArrowSeconds { get; set; }

        public bool BhudLens { get; set; }

        public int PointsShown { get; set; }

        public int RoutesByHand { get; set; }

        public bool Pathing { get; set; }

        public PackItemsMode PackItems { get; set; }

        public int HideAll { get; set; }

        public int HideStory { get; set; }

        public int Restore { get; set; }

        public int CardEyes { get; set; }

        public int StepsGuided { get; set; }

        public int StepsUnguided { get; set; }

        public int AchievementsGuided { get; set; }

        public int AchievementsUnguided { get; set; }

        public double StorySeconds { get; set; }

        public double HereSeconds { get; set; }

        public double ClosestSeconds { get; set; }

        public double AllSeconds { get; set; }

        public double InspectorSeconds { get; set; }

        public int Characters { get; set; }

        public int On { get; set; }

        public int PathingProfiles { get; set; }

        public int TurnedOff { get; set; }

        public int? AchievementsDone { get; set; }

        public int? StoryDone { get; set; }

        // Everything inside the server's limits, whatever is in here: it refuses a whole report for one number that's too high.
        public UsageReport ToReport(string id, int number)
        {
            // Rounded up, and the others down, so none of them is ever more than this one.
            var minutes = Math.Max(1, (int)Math.Ceiling(Within(this.Seconds, 3600) / 60));
            int Minutes(double seconds) => Math.Min(minutes, (int)(Within(seconds, 3600) / 60));
            int Uses(int count) => Limit(count, 1000);

            return new UsageReport
            {
                Id = id,
                Format = UsageReport.CurrentFormat,
                Wisp = UsageReport.VersionOf(this.Wisp),
                Report = number,
                Minutes = minutes,
                TrackedStory = Limit(this.TrackedStory, 500),
                TrackedOther = Limit(this.TrackedOther, 500),
                TrackedPackItems = Limit(this.TrackedPackItems, 500),
                TargetList = this.TargetList,
                Guided2d = Minutes(this.FlatSeconds),
                Guided3d = Minutes(this.WorldSeconds),
                GuidedArrows = Minutes(this.ArrowSeconds),
                BhudLens = this.BhudLens,
                PointsShown = Uses(this.PointsShown),
                RoutesByHand = Uses(this.RoutesByHand),
                Pathing = this.Pathing,
                PackItems = this.PackItems == PackItemsMode.Tracked ? "tracked" : this.PackItems == PackItemsMode.LeaveAlone ? "leaveAlone" : "off",
                HideAll = Uses(this.HideAll),
                HideStory = Uses(this.HideStory),
                Restore = Uses(this.Restore),
                CardEyes = Uses(this.CardEyes),
                StepsGuided = Uses(this.StepsGuided),
                StepsUnguided = Uses(this.StepsUnguided),
                AchievementsGuided = Uses(this.AchievementsGuided),
                AchievementsUnguided = Uses(this.AchievementsUnguided),
                TabStory = Minutes(this.StorySeconds),
                TabHere = Minutes(this.HereSeconds),
                TabClosest = Minutes(this.ClosestSeconds),
                TabAll = Minutes(this.AllSeconds),
                Inspector = Minutes(this.InspectorSeconds),
                Characters = Math.Max(1, Limit(this.Characters, 100)),
                TargetListPerCharacter = (this.On & UsageFeatures.Bit(UsageFeatures.TargetListPerCharacter)) != 0,
                PathingPerCharacter = (this.On & UsageFeatures.Bit(UsageFeatures.PathingPerCharacter)) != 0,
                PathingProfiles = this.Pathing ? Limit(this.PathingProfiles, 100) : 0,
                TurnedOff = UsageFeatures.Names(this.TurnedOff),
                AchievementsDone = Step(this.AchievementsDone),
                StoryDone = Step(this.StoryDone),
            };
        }

        private static int Limit(int value, int most) => Math.Max(0, Math.Min(most, value));

        // Not a number counts as nothing.
        private static double Within(double value, double most) => value > 0 ? Math.Min(most, value) : 0;

        private static int? Step(int? share) => share is int s ? Limit(s, 100) / 5 * 5 : (int?)null;
    }

    public sealed class UsageCounter
    {
        public const double HourSeconds = 3600;

        // "While guided to it": Wisp was leading there at most this long ago.
        public static readonly TimeSpan GuidedFor = TimeSpan.FromMinutes(5);

        private readonly string version;

        // Only in memory. How many characters there were is what's counted.
        private readonly HashSet<string> characters = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<int, DateTime> guided = new Dictionary<int, DateTime>();

        // What was on at the last look; null before the first one.
        private int? on;

        public UsageCounter(string version)
        {
            this.version = version;
            this.Restart();
        }

        public UsageHour Hour { get; private set; }

        public bool IsFull => this.Hour.Seconds >= HourSeconds;

        // Starts from nothing, as after a yes.
        public void Restart()
        {
            this.on = null;
            this.guided.Clear();
            this.NextHour();
        }

        // What the session before had counted.
        public void Continue(UsageHour saved) => this.Hour = saved ?? this.Hour;

        public void NextHour()
        {
            this.characters.Clear();
            this.Hour = new UsageHour { Wisp = this.version };
        }

        public void Look(UsageSample now, double seconds, DateTime utc)
        {
            var hour = this.Hour;

            // Also outside the game: a setting can be changed at character select.
            hour.TurnedOff |= (this.on ?? 0) & ~now.On;
            this.on = now.On;
            hour.On = now.On;
            hour.PackItems = now.PackItems;
            hour.PathingProfiles = now.PathingProfiles;
            hour.AchievementsDone = now.AchievementsDone ?? hour.AchievementsDone;
            hour.StoryDone = now.StoryDone ?? hour.StoryDone;

            if (!now.InGame)
            {
                return;
            }

            hour.Seconds += seconds;
            hour.TrackedStory = Math.Max(hour.TrackedStory, now.TrackedStory);
            hour.TrackedOther = Math.Max(hour.TrackedOther, now.TrackedOther);
            hour.TrackedPackItems = Math.Max(hour.TrackedPackItems, now.TrackedPackItems);
            hour.TargetList |= now.TargetList;
            hour.BhudLens |= now.BhudLens;
            hour.Pathing |= now.Pathing;
            hour.FlatSeconds += now.Wisp == UsageWisp.Flat ? seconds : 0;
            hour.WorldSeconds += now.Wisp == UsageWisp.World ? seconds : 0;
            hour.ArrowSeconds += now.Arrows ? seconds : 0;
            hour.InspectorSeconds += now.Inspector ? seconds : 0;

            switch (now.Tab)
            {
                case MainWindowTabs.Story: hour.StorySeconds += seconds; break;
                case MainWindowTabs.Here: hour.HereSeconds += seconds; break;
                case MainWindowTabs.ClosestToDone: hour.ClosestSeconds += seconds; break;
                case MainWindowTabs.AllAchievements: hour.AllSeconds += seconds; break;
            }

            if (!string.IsNullOrEmpty(now.Character) && this.characters.Add(now.Character))
            {
                hour.Characters = this.characters.Count;
            }

            foreach (var id in now.GuidedTo)
            {
                this.guided[id] = utc;
            }
        }

        public void Count(UsageAction action)
        {
            switch (action)
            {
                case UsageAction.PointsShown: this.Hour.PointsShown++; break;
                case UsageAction.RouteByHand: this.Hour.RoutesByHand++; break;
                case UsageAction.HideAll: this.Hour.HideAll++; break;
                case UsageAction.HideStory: this.Hour.HideStory++; break;
                case UsageAction.Restore: this.Hour.Restore++; break;
                case UsageAction.CardEye: this.Hour.CardEyes++; break;
            }
        }

        public void Progressed(int achievementId, int steps, bool finished, DateTime utc)
        {
            if (this.guided.TryGetValue(achievementId, out var last) && utc - last <= GuidedFor)
            {
                this.Hour.StepsGuided += steps;
                this.Hour.AchievementsGuided += finished ? 1 : 0;
            }
            else
            {
                this.Hour.StepsUnguided += steps;
                this.Hour.AchievementsUnguided += finished ? 1 : 0;
            }
        }

        // In steps of 5%, rounded down. Null without anything to compare with.
        public static int? Share(int done, int all) => all <= 0 ? (int?)null : (int)(Math.Max(0L, Math.Min(done, all)) * 100 / all / 5 * 5);
    }
}
