using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Wisp.Models;
using Wisp.Models.Markers;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class RouteShapeTests
    {
        private static AchievementRoute Route(Random random, int points)
        {
            var route = new AchievementRoute();

            for (var i = 0; i < points; i++)
            {
                route.Objectives.Add(new AchievementObjective { MapId = random.Next(1, 5), Bit = random.Next(-1, 4), X = i, Guid = random.Next(2) == 0 ? "pin" + i : null });
            }

            return route;
        }

        [Fact]
        public void A_map_has_its_own_points_in_the_routes_order()
        {
            var route = Route(new Random(2), 60);

            for (var map = 1; map <= 5; map++)
            {
                Assert.Equal(route.Objectives.Where(o => o.MapId == map), RouteShape.Of(route).On(map));
            }
        }

        private static UntaggedRule Rule(Func<AchievementObjective, bool> pinDone = null, bool anyDismissed = false, Func<RoutePiece, bool> trailDropped = null, StepAreas areas = null, int finishedMap = -1)
            => new UntaggedRule
            {
                MapFinished = map => map == finishedMap,
                Areas = _ => areas ?? StepAreas.None,
                AnyDismissed = anyDismissed || trailDropped != null,
                PinDone = pinDone ?? (_ => false),
                TrailDropped = trailDropped ?? (_ => false),
            };

        // Dive Master's shape: on map 50 a trail of 40 points and another pack's marker at its end, on map 24 three trails, one after
        // the other in the list, and a marker at the end of each.
        private static AchievementRoute Goggles()
        {
            var route = new AchievementRoute();

            void Trail(int map, float x, float y, int points)
            {
                for (var i = 0; i < points; i++)
                {
                    route.Objectives.Add(new AchievementObjective { MapId = map, Bit = -1, IsTrail = true, Namespace = "pack.goggles.map" + map, X = x + (i * 24), Y = y, Z = 9 });
                }
            }

            void Pin(int map, float x, float y)
                => route.Objectives.Add(new AchievementObjective { MapId = map, Bit = -1, Namespace = "other.dive", X = x, Y = 9, Z = y, Guid = $"{map}/{x}/{y}" });

            Trail(50, 0, 0, 40);
            Trail(24, 0, 0, 7);
            Trail(24, 400, 0, 17);
            Trail(24, 0, 700, 64);
            Pin(50, 940, 3);
            Pin(24, 150, 3);
            Pin(24, 790, 3);
            Pin(24, 1520, 703);
            return route;
        }

        private static List<AchievementObjective> Left(AchievementRoute route, int map, UntaggedRule rule)
            => RouteShape.Of(route).UntaggedLeft(map, rule).SelectMany(p => p.Left).ToList();

        [Fact]
        public void ACategorysTrailsAreSplitWhereTheGapIsTooWide()
        {
            var pieces = RouteShape.Of(Goggles()).UntaggedLeft(24, Rule()).Select(p => p.Piece).ToList();

            Assert.Equal(new[] { 7, 17, 64 }, pieces.Where(p => p.IsTrail).Select(p => p.Points.Count));
            Assert.Equal(3, pieces.Count(p => !p.IsTrail));
        }

        [Theory]
        [InlineData(50, 1)]
        [InlineData(51, 2)]
        public void AGapOfTwiceTheSpacingStillConnects(float gap, int pieces)
        {
            var route = new AchievementRoute();
            route.Objectives.Add(new AchievementObjective { MapId = 1, Bit = -1, IsTrail = true });
            route.Objectives.Add(new AchievementObjective { MapId = 1, Bit = -1, IsTrail = true, X = gap });

            Assert.Equal(pieces, RouteShape.Of(route).UntaggedLeft(1, Rule()).Count());
        }

        [Fact]
        public void TwoCategoriesAreNeverOneTrailNorAreTwoMarkers()
        {
            var route = new AchievementRoute();
            route.Objectives.Add(new AchievementObjective { MapId = 1, Bit = -1, IsTrail = true, Namespace = "a" });
            route.Objectives.Add(new AchievementObjective { MapId = 1, Bit = -1, IsTrail = true, Namespace = "b" });
            route.Objectives.Add(new AchievementObjective { MapId = 1, Bit = -1, Namespace = "b" });
            route.Objectives.Add(new AchievementObjective { MapId = 1, Bit = -1, Namespace = "b" });

            Assert.Equal(4, RouteShape.Of(route).UntaggedLeft(1, Rule()).Count());
        }

        [Fact]
        public void NothingUnlabelledIsLeftOnAFinishedMap()
        {
            var route = Goggles();

            Assert.Equal(41, Left(route, 50, Rule()).Count);
            Assert.Empty(Left(route, 50, Rule(finishedMap: 50)));
            Assert.Equal(91, Left(route, 24, Rule(finishedMap: 50)).Count);
        }

        [Fact]
        public void ADroppedTrailGoesWithAllItsPoints()
        {
            var route = Goggles();
            var second = RouteShape.Of(route).UntaggedLeft(24, Rule()).ElementAt(1).Piece;

            Assert.Equal(91 - 17, Left(route, 24, Rule(trailDropped: p => p == second)).Count);
        }

        // Dismissed by an older version: that one point of the trail.
        [Fact]
        public void APointDismissedByItselfLeavesTheRestOfTheTrail()
        {
            var route = Goggles();

            Assert.Equal(40, Left(route, 50, Rule(p => p.IsTrail && p.X == 0, anyDismissed: true)).Count);
        }

        [Fact]
        public void ATrailToAFinishedStepsAreaIsNotLeft()
        {
            var route = Goggles();
            var around = new MapSector { Outline = new[] { new Vector2(700, -50), new Vector2(900, -50), new Vector2(900, 50), new Vector2(700, 50) } };
            var areas = new StepAreas(new[] { (around, true) }, false);

            Assert.Equal(91 - 17 - 1, Left(route, 24, Rule(areas: areas)).Count);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void What_is_left_is_what_a_walk_over_every_point_finds(bool anyDismissed)
        {
            var random = new Random(3);

            for (var round = 0; round < 100; round++)
            {
                var route = Route(random, random.Next(0, 40));
                Func<int, bool> finished = bit => bit % 2 == round % 2;
                // Without a dismissed pin, only a pin with a guid can be done.
                Func<AchievementObjective, bool> done = pin => (int)pin.X % 3 == 0 && (anyDismissed || pin.Guid != null);
                var left = RouteShape.Of(route).Left(finished, Rule(done, anyDismissed)).ToList();

                Assert.Equal(
                    route.Objectives.Where(o => o.Bit >= 0 && !finished(o.Bit)).Select(o => (o.MapId, o.Bit)).Distinct(),
                    left.Where(l => l.Strong).Select(l => (l.MapId, l.Bit)));
                Assert.Equal(
                    route.Objectives.Where(o => o.Bit < 0 && !done(o)).GroupBy(o => o.MapId).Select(g => (g.Key, g.Count())).OrderBy(g => g.Key),
                    left.Where(l => !l.Strong).Select(l => (l.MapId, l.Count)).OrderBy(l => l.MapId));
            }
        }

        // Here's count, a card's line and the Next line go by one answer.
        [Fact]
        public void EverythingThatAsksWhatIsLeftGetsOneAnswer()
        {
            var route = Goggles();
            var shape = RouteShape.Of(route);
            var all = shape.UntaggedLeft(24, Rule()).Select(p => p.Piece).ToList();
            var rules = new[]
            {
                Rule(),
                Rule(finishedMap: 24),
                Rule(trailDropped: p => p == all[0]),
                Rule(p => p.Guid != null),
                Rule(p => p.Guid != null, trailDropped: p => p.IsTrail),
            };

            foreach (var rule in rules)
            {
                var left = Left(route, 24, rule);
                var tally = RouteTally.Count(shape.On(24), 24, _ => false, shape.UntaggedLeft(24, rule));

                Assert.Equal(left.Count, shape.Left(_ => false, rule).Where(l => l.MapId == 24).Sum(l => l.Count));
                Assert.Equal(left.Count > 0, tally.HasRoute);
                Assert.Equal(left.Any(p => p.IsTrail), tally.HasTrail);
            }
        }
    }
}
