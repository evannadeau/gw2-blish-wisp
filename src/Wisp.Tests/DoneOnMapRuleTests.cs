using Wisp.Models;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class DoneOnMapRuleTests
    {
        private static DoneOnMapRule Nothing() => new DoneOnMapRule
        {
            HasRouteHere = true,
            HasWikiSteps = true,
            StepOrderKnown = true,
            MapKnown = true,
            Guidance = () => GuidanceTier.None,
        };

        [Fact]
        public void NothingLeftIsDone() => Assert.True(Nothing().IsDone);

        [Theory]
        [InlineData(GuidanceTier.Area)]
        [InlineData(GuidanceTier.Route)]
        [InlineData(GuidanceTier.Coordinate)]
        [InlineData(GuidanceTier.Tagged)]
        public void AnythingLeftIsNot(GuidanceTier tier)
        {
            var rule = Nothing();
            rule.Guidance = () => tier;
            Assert.False(rule.IsDone);
        }

        // Before the map's data is in, or when it never comes, a step only the wiki knows can't be placed.
        [Theory]
        [InlineData(false, true)]
        [InlineData(true, false)]
        [InlineData(false, false)]
        public void WikiStepsThatCannotBePlacedYetAreNotDone(bool stepOrder, bool map)
        {
            var rule = Nothing();
            rule.StepOrderKnown = stepOrder;
            rule.MapKnown = map;
            Assert.False(rule.IsDone);

            rule.HasWikiSteps = false;
            Assert.True(rule.IsDone);
        }

        // 0.35.0: a map that was done before isn't taken to be open again only because Wisp has just started.
        [Fact]
        public void WhatCannotBeToldYetIsNoAnswer()
        {
            Assert.True(Nothing().Answer);

            var rule = Nothing();
            rule.Guidance = () => GuidanceTier.Route;
            Assert.False(rule.Answer);
            rule.ProgressKnown = false;
            Assert.Null(rule.Answer);

            rule = Nothing();
            rule.MapKnown = false;
            Assert.Null(rule.Answer);
            rule.EveryStepDone = true;
            Assert.True(rule.Answer);
            rule.AchievementDone = true;
            Assert.False(rule.Answer);
        }

        [Fact]
        public void EveryStepTickedIsDoneWhateverElseIsKnown()
        {
            var rule = new DoneOnMapRule { HasRouteHere = true, EveryStepDone = true, HasWikiSteps = true, Guidance = () => GuidanceTier.Route };
            Assert.True(rule.IsDone);
        }

        [Fact]
        public void AFinishedAchievementOrOneWithoutARouteHereIsLeftAlone()
        {
            var rule = Nothing();
            rule.AchievementDone = true;
            rule.EveryStepDone = true;
            Assert.False(rule.IsDone);

            rule = Nothing();
            rule.HasRouteHere = false;
            Assert.False(rule.IsDone);
        }
    }
}
