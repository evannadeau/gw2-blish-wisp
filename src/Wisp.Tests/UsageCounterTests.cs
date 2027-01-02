using System;
using System.Linq;
using Wisp.Models;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class UsageCounterTests
    {
        private static readonly DateTime Noon = new DateTime(2026, 1, 2, 12, 0, 0, DateTimeKind.Utc);

        private readonly UsageCounter counter = new UsageCounter("0.31.0");

        private UsageReport Report => this.counter.Hour.ToReport(UsageReportTests.Id, 1);

        private void Look(int seconds, UsageSample sample)
        {
            for (var i = 0; i < seconds; i++)
            {
                this.counter.Look(sample, 1, Noon);
            }
        }

        [Fact]
        public void OnlyTimeInTheGameWorldCounts()
        {
            this.Look(600, new UsageSample { InGame = false, Character = "Zara", TargetList = true, Wisp = UsageWisp.World, Tab = MainWindowTabs.Here, Inspector = true, TrackedOther = 9 });
            Assert.Equal(0, this.counter.Hour.Seconds);
            this.Look(60, new UsageSample { InGame = true });
            Assert.Equal((1, 0, 0, 0, false, 0), (this.Report.Minutes, this.Report.Guided3d, this.Report.TabHere, this.Report.Inspector, this.Report.TargetList, this.Report.TrackedOther));
        }

        [Fact]
        public void TimeGoesToWhatWasOnTheScreen()
        {
            this.Look(120, new UsageSample { InGame = true, Tab = MainWindowTabs.Story, Wisp = UsageWisp.Flat });
            this.Look(180, new UsageSample { InGame = true, Tab = MainWindowTabs.Here, Wisp = UsageWisp.World, Arrows = true });
            this.Look(240, new UsageSample { InGame = true, Tab = MainWindowTabs.ClosestToDone, Inspector = true });
            this.Look(300, new UsageSample { InGame = true, Tab = MainWindowTabs.AllAchievements });
            this.Look(360, new UsageSample { InGame = true, Tab = MainWindowTabs.Settings });
            var report = this.Report;
            Assert.Equal((20, 2, 3, 4, 5), (report.Minutes, report.TabStory, report.TabHere, report.TabClosest, report.TabAll));
            Assert.Equal((2, 3, 3, 4), (report.Guided2d, report.Guided3d, report.GuidedArrows, report.Inspector));
        }

        [Fact]
        public void TrackedIsTheMostAtOnce()
        {
            this.Look(1, new UsageSample { InGame = true, TrackedStory = 4, TrackedOther = 1, TrackedPackItems = 2 });
            this.Look(1, new UsageSample { InGame = true, TrackedStory = 1, TrackedOther = 3 });
            Assert.Equal((4, 3, 2), (this.Report.TrackedStory, this.Report.TrackedOther, this.Report.TrackedPackItems));
        }

        [Fact]
        public void PresentAtAnyMomentIsYes_AndTheChoicesAreThoseAtTheEnd()
        {
            var perCharacter = UsageFeatures.Bit(UsageFeatures.TargetListPerCharacter);
            this.Look(1, new UsageSample { InGame = true, TargetList = true, BhudLens = true, Pathing = true, PackItems = PackItemsMode.Tracked, PathingProfiles = 3, On = perCharacter });
            this.Look(1, new UsageSample { InGame = true, PackItems = PackItemsMode.LeaveAlone, PathingProfiles = 2, On = UsageFeatures.Bit(UsageFeatures.PathingPerCharacter) });
            var report = this.Report;
            Assert.True(report.TargetList && report.BhudLens && report.Pathing);
            Assert.Equal(("leaveAlone", 2, false, true), (report.PackItems, report.PathingProfiles, report.TargetListPerCharacter, report.PathingPerCharacter));
        }

        [Fact]
        public void CharactersAreCountedOnceAnHour_AndTheirNamesArentKept()
        {
            foreach (var name in new[] { "Zara", "Tarn", "Zara", "", null })
            {
                this.Look(1, new UsageSample { InGame = true, Character = name });
            }

            Assert.Equal(2, this.Report.Characters);
            Assert.DoesNotContain("Zara", System.Text.Json.JsonSerializer.Serialize(this.counter.Hour));
            this.counter.NextHour();
            this.Look(1, new UsageSample { InGame = true, Character = "Tarn" });
            Assert.Equal(1, this.Report.Characters);
        }

        [Fact]
        public void TurnedOffIsFromOnToOff()
        {
            var (guide, arrows, pack) = (UsageFeatures.Bit("guide"), UsageFeatures.Bit("listArrows"), UsageFeatures.Bit("packItems"));
            this.Look(1, new UsageSample { InGame = true, On = guide | pack });
            Assert.Empty(this.Report.TurnedOff); // off all along isn't turned off
            this.Look(1, new UsageSample { InGame = true, On = guide | arrows | pack });
            this.Look(1, new UsageSample { InGame = false, On = pack });
            this.Look(1, new UsageSample { InGame = true, On = 0 });
            this.Look(1, new UsageSample { InGame = true, On = guide });
            Assert.Equal(new[] { "guide", "listArrows", "packItems" }, this.Report.TurnedOff);

            // Once: the next hour starts without them, and still knows what's on.
            this.counter.NextHour();
            this.Look(1, new UsageSample { InGame = true, On = guide });
            Assert.Empty(this.Report.TurnedOff);
            this.Look(1, new UsageSample { InGame = true, On = 0 });
            Assert.Equal(new[] { "guide" }, this.Report.TurnedOff);
        }

        [Fact]
        public void GuidedIsWithinFiveMinutes()
        {
            this.counter.Look(new UsageSample { InGame = true, GuidedTo = new[] { 7 } }, 1, Noon);
            this.counter.Progressed(7, 2, false, Noon.AddMinutes(5));
            this.counter.Progressed(7, 0, true, Noon.AddMinutes(4));
            this.counter.Progressed(7, 3, true, Noon.AddMinutes(5).AddSeconds(1));
            this.counter.Progressed(8, 1, true, Noon);
            Assert.Equal((2, 4, 1, 2), (this.Report.StepsGuided, this.Report.StepsUnguided, this.Report.AchievementsGuided, this.Report.AchievementsUnguided));
        }

        [Fact]
        public void EachUseHasItsOwnCount()
        {
            var actions = Enum.GetValues(typeof(UsageAction)).Cast<UsageAction>().ToList();
            foreach (var action in actions)
            {
                for (var i = 0; i <= (int)action; i++)
                {
                    this.counter.Count(action);
                }
            }

            var report = this.Report;
            Assert.Equal(
                Enumerable.Range(1, actions.Count).Select(n => (int?)n),
                new[]
                {
                    report.PointsShown, report.RoutesByHand, report.HideAll, report.HideStory, report.Restore, report.CardEyes,
                    report.Searches, report.BadgeFilterAll, report.BadgeFilterHere, report.WispClicks, report.WaypointCopies, report.WikiLinks,
                    report.StepsByHand, report.InspectorOpened, report.HelpOpened,
                    report.SettingsGuide, report.SettingsTargetList, report.SettingsInspector, report.SettingsGeneral, report.SettingsHuntEsc, report.SettingsProfiles, report.SettingsSupport,
                });
        }

        [Theory]
        [InlineData(0, 0, null)]
        [InlineData(5, 0, null)]
        [InlineData(0, 10, 0)]
        [InlineData(399, 1000, 35)]
        [InlineData(400, 1000, 40)]
        [InlineData(999, 1000, 95)]
        [InlineData(1000, 1000, 100)]
        [InlineData(2000, 1000, 100)]
        [InlineData(100_000_000, 200_000_000, 50)]
        public void SharesAreRoundedDownToFive(int done, int all, int? expected) => Assert.Equal(expected, UsageCounter.Share(done, all));
    }
}
