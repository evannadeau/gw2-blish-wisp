using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class MapPointsTests
    {
        private static MapArea Map(int id, string name, bool isPublic = true, double left = 0, double size = 10)
            => new MapArea(id, name, isPublic, 1, left, 0, left + size, size);

        // How MapPoints.Rank counted until 0.24.0, with every point listed by itself.
        private static List<(string Name, int Count, bool IsPublic, bool Strong)> SlowRank(IEnumerable<(int MapId, int Bit, bool Strong)> points, Func<int, MapArea> mapById, int currentMapId, string currentMapName)
            => points
                .Where(p => p.MapId != currentMapId)
                .Select(p => (Point: p, Map: mapById(p.MapId)))
                .Where(p => p.Map != null && p.Map.Name != currentMapName)
                .GroupBy(p => p.Map.Name)
                .Select(g =>
                {
                    var strong = g.Where(p => p.Point.Strong).Select(p => p.Point.Bit).Distinct().Count();
                    return (Name: g.Key, Count: strong > 0 ? strong : g.Count(), IsPublic: g.Any(p => p.Map.IsPublic), Strong: strong > 0);
                })
                .OrderByDescending(t => t.IsPublic)
                .ThenByDescending(t => t.Strong)
                .ThenByDescending(t => t.Count)
                .ThenBy(t => t.Name, StringComparer.Ordinal)
                .ToList();

        [Fact]
        public void Rank_gives_what_it_gave_before()
        {
            var random = new Random(5);
            // Ids 7 and 8 share names with 1 and 2, 9 is unknown.
            var maps = Enumerable.Range(1, 8).ToDictionary(i => i, i => Map(i, "Map " + (i > 6 ? i - 6 : i), i % 3 != 0));

            for (var round = 0; round < 300; round++)
            {
                var points = Enumerable.Range(0, random.Next(0, 30))
                    .Select(_ => (MapId: random.Next(1, 10), Bit: random.Next(0, 4), Strong: random.Next(3) == 0))
                    .Select(p => (p.MapId, p.Strong ? p.Bit : -1, p.Strong))
                    .ToList();
                Func<int, MapArea> byId = id => maps.TryGetValue(id, out var map) ? map : null;

                // Unlabelled pins of one map come together with their number, steps can come more than once.
                var grouped = points.Where(p => p.Strong).Select(p => (p.MapId, p.Item2, true, 1))
                    .Concat(points.Where(p => !p.Strong).GroupBy(p => p.MapId).Select(g => (g.Key, -1, false, g.Count())));
                var ranked = MapPoints.Rank(grouped, byId, 3, "Map 4").Select(t => (t.Name, t.Count, t.IsPublic, t.Strong)).ToList();

                Assert.Equal(SlowRank(points, byId, 3, "Map 4"), ranked);
            }
        }

        [Fact]
        public void A_point_is_on_the_map_Resolve_gives_each_time_it_is_asked()
        {
            var maps = new List<MapArea> { Map(1, "Big", size: 100), Map(2, "Small", left: 20), Map(3, "Story (Public)", left: 20, size: 5) };
            var lookup = new MapLookup(maps);

            for (var i = 0; i < 2; i++)
            {
                foreach (var x in new[] { 5.0, 25.0, 60.0, 500.0 })
                {
                    Assert.Same(MapPoints.Resolve(maps, x, 4), lookup.At(x, 4));
                }
            }
        }

        [Fact]
        public void A_name_is_the_lowest_public_map_with_any_of_the_names()
        {
            var lookup = new MapLookup(new List<MapArea> { Map(9, "Lion's Arch"), Map(4, "Lion's Arch"), Map(2, "Lion's Arch", isPublic: false), Map(6, "Kessex Hills") });

            Assert.Equal(4, lookup.Named(new[] { "lion's arch" }).Id);
            Assert.Equal(4, lookup.Named(new[] { "Kessex Hills", "Lion's Arch" }).Id);
            Assert.Equal(6, lookup.Named(new[] { "Nowhere", null, "KESSEX HILLS" }).Id);
            Assert.Null(lookup.Named(new[] { "Nowhere" }));
            Assert.Null(lookup.Named(null));
        }
    }
}
