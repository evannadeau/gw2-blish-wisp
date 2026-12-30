using System;
using System.Collections.Generic;
using System.Linq;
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
                var left = RouteShape.Of(route).Left(finished, anyDismissed, done).ToList();

                Assert.Equal(
                    route.Objectives.Where(o => o.Bit >= 0 && !finished(o.Bit)).Select(o => (o.MapId, o.Bit)).Distinct(),
                    left.Where(l => l.Strong).Select(l => (l.MapId, l.Bit)));
                Assert.Equal(
                    route.Objectives.Where(o => o.Bit < 0 && !done(o)).GroupBy(o => o.MapId).Select(g => (g.Key, g.Count())).OrderBy(g => g.Key),
                    left.Where(l => !l.Strong).Select(l => (l.MapId, l.Count)).OrderBy(l => l.MapId));
            }
        }
    }
}
