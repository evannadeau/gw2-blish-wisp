using System.Collections.Generic;
using Wisp.Models.Markers;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class RouteTallyTests
    {
        private const int Map = 50;

        private static AchievementObjective Pin(int bit = -1, int map = Map, bool trail = false, string guid = null)
            => new AchievementObjective { Bit = bit, MapId = map, IsTrail = trail, Guid = guid };

        private static RouteTally.Result Tally(IEnumerable<AchievementObjective> objectives, System.Func<AchievementObjective, bool> pinDone, params int[] finishedBits)
        {
            var route = new AchievementRoute();
            route.Objectives.AddRange(objectives);
            var rule = new UntaggedRule { MapFinished = _ => false, Areas = _ => StepAreas.None, AnyDismissed = true, PinDone = pinDone, TrailDropped = _ => false };
            return RouteTally.Count(objectives, Map, bit => System.Array.IndexOf(finishedBits, bit) >= 0, RouteShape.Of(route).UntaggedLeft(Map, rule));
        }

        [Fact]
        public void AnOpenUntaggedPinIsARoute()
        {
            var result = Tally(new[] { Pin() }, _ => false);
            Assert.True(result.HasRoute);
            Assert.False(result.HasTrail);
        }

        [Fact]
        public void AFullyCleanedUntaggedTrailIsNoRoute()
        {
            // Every pin dismissed or gathered: nothing left to walk, so no "~ Route" badge.
            var result = Tally(new[] { Pin(guid: "a"), Pin(guid: "b"), Pin(trail: true) }, _ => true);
            Assert.False(result.HasRoute);
            Assert.False(result.HasTrail);
        }

        [Fact]
        public void OneOpenPinAmongDoneOnesKeepsTheRoute()
        {
            var open = Pin(guid: "open");
            var result = Tally(new[] { Pin(guid: "a"), open, Pin(guid: "b") }, o => o != open);
            Assert.True(result.HasRoute);
        }

        [Fact]
        public void HasTrailComesOnlyFromAnOpenTrail()
        {
            var trail = Pin(trail: true);
            var pin = Pin(guid: "a");
            var trailDone = Tally(new[] { trail, pin }, o => o == trail);
            Assert.True(trailDone.HasRoute);
            Assert.False(trailDone.HasTrail);

            var trailOpen = Tally(new[] { trail, pin }, o => o == pin);
            Assert.True(trailOpen.HasRoute);
            Assert.True(trailOpen.HasTrail);
        }

        [Fact]
        public void PinsOnOtherMapsDoNotCount()
        {
            var result = Tally(new[] { Pin(map: 99), Pin(bit: 3, map: 99) }, _ => false);
            Assert.False(result.HasRoute);
            Assert.Equal(0, result.RemainingTagged);
        }

        [Fact]
        public void TaggedObjectivesCountUntilTheirBitIsDone()
        {
            var result = Tally(new[] { Pin(bit: 1), Pin(bit: 2), Pin(bit: 3) }, _ => true, 2);
            Assert.Equal(2, result.RemainingTagged);
            Assert.False(result.HasRoute);
        }

        [Fact]
        public void PinDoneIsNotAskedAboutTaggedObjectives()
        {
            // Tagged objectives go by achievement bits only; the dismissed/gathered check is for untagged pins.
            var asked = new List<AchievementObjective>();
            Tally(new[] { Pin(bit: 1) }, o => { asked.Add(o); return true; });
            Assert.Empty(asked);
        }
    }
}
