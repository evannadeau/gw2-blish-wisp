using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Models;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class PlayerActionsTests
    {
        private readonly PlayerActions actions = new PlayerActions();
        private readonly List<UsageAction> used = new List<UsageAction>();

        public PlayerActionsTests()
        {
            this.actions.Used += this.used.Add;
        }

        [Fact]
        public void AFilterCountsForItsOwnTab_AndGoingBackToEverythingDoesnt()
        {
            var filters = new BadgeFilterChoice();
            filters.Picked += this.actions.Filtered;

            filters.Pick(BadgeFilterPlace.AllAchievements, BadgeFilter.Title);
            filters.Pick(BadgeFilterPlace.AllAchievements, BadgeFilter.Title); // no change
            filters.Pick(BadgeFilterPlace.AllAchievements, BadgeFilter.Everything);
            filters.Pick(BadgeFilterPlace.Here, BadgeFilter.MasteryPoint);
            filters.Pick(BadgeFilterPlace.Here, BadgeFilter.ItemToKeep);
            filters.Pick(BadgeFilterPlace.Here, BadgeFilter.Everything);
            Assert.Equal(new[] { UsageAction.BadgeFilterAll, UsageAction.BadgeFilterHere, UsageAction.BadgeFilterHere }, this.used);
        }

        [Fact]
        public void EverySettingsPageHasItsOwnCount()
        {
            var pages = SettingGroups.Order.Append(SettingGroups.SupportGroup).ToList();
            pages.ForEach(this.actions.OpenedSettings);
            Assert.Equal(
                new[]
                {
                    UsageAction.SettingsGuide, UsageAction.SettingsTargetList, UsageAction.SettingsInspector, UsageAction.SettingsGeneral,
                    UsageAction.SettingsHuntEsc, UsageAction.SettingsProfiles, UsageAction.SettingsSupport,
                },
                this.used);

            this.actions.OpenedSettings(null);
            this.actions.OpenedSettings("Another page");
            Assert.Equal(pages.Count, this.used.Count);
        }

        // Only what becomes done: not unticking, and not stopping the guiding to a step the game confirms.
        [Fact]
        public void AStepCountsWhenItsTicked()
        {
            foreach (StepProgress.Click click in Enum.GetValues(typeof(StepProgress.Click)))
            {
                this.used.Clear();
                this.actions.ClickedStep(click);
                Assert.Equal(click == StepProgress.Click.Tick || click == StepProgress.Click.TickAndDrop ? new[] { UsageAction.StepByHand } : new UsageAction[0], this.used);
            }
        }

        // The wiki's text has codes for waypoints, points of interest and vistas, all of the same type. Only the name tells them apart.
        [Theory]
        [InlineData("map", "Shaemoor Waypoint", true)]
        [InlineData("Map", " Fort Marriner waypoint ", true)]
        [InlineData("map", "Ring of Judgment", false)]
        [InlineData("map", null, false)]
        [InlineData("item", "Waypoint Unlock Box", false)]
        [InlineData(null, "Shaemoor Waypoint", false)]
        public void ACodeInTheTextCountsWhenItsAWaypoint(string type, string name, bool counts)
        {
            this.actions.CopiedCode(type, name);
            Assert.Equal(counts ? new[] { UsageAction.WaypointCopy } : new UsageAction[0], this.used);
        }

        [Theory]
        [InlineData("https://wiki.guildwars2.com/wiki/Zho%27qafa_Catacombs", true)]
        [InlineData("http://wiki.guildwars2.com/wiki/Vista", true)]
        [InlineData("https://WIKI.guildwars2.com/", true)]
        [InlineData("https://www.guildwars2.com/en/news/", false)]
        [InlineData("https://wiki.guildwars2.com.example.com/wiki/Vista", false)]
        [InlineData(null, false)]
        public void OnlyThePagesOfTheWikiCountAsTheWiki(string url, bool counts)
        {
            this.actions.OpenedLink(url);
            Assert.Equal(counts ? new[] { UsageAction.WikiLink } : new UsageAction[0], this.used);
        }

        [Fact]
        public void WithoutAListenerNothingHappens() => new PlayerActions().Did(UsageAction.WispClick);
    }
}
