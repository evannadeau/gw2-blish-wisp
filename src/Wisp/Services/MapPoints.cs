using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // 0.7.0: one of the game's maps, with its rectangle on the continent. Free of Blish types.
    public sealed class MapArea
    {
        public MapArea(int id, string name, bool isPublic, int continent, double left, double top, double right, double bottom)
        {
            this.Id = id;
            this.Name = name;
            this.IsPublic = isPublic;
            this.Continent = continent;
            this.Left = left;
            this.Top = top;
            this.Right = right;
            this.Bottom = bottom;
        }

        public int Id { get; }

        public string Name { get; }

        public bool IsPublic { get; }

        public int Continent { get; }

        public double Left { get; }

        public double Top { get; }

        public double Right { get; }

        public double Bottom { get; }
    }

    public sealed class MapTally
    {
        public MapTally(string name, int count, bool isPublic, bool strong)
        {
            this.Name = name;
            this.Count = count;
            this.IsPublic = isPublic;
            this.Strong = strong;
        }

        public string Name { get; }

        public int Count { get; }

        public bool IsPublic { get; }

        // True when the map has steps the account is known not to have done, not only unlabelled pins.
        public bool Strong { get; }
    }

    // Where the remaining points are, for an achievement with none on the current map.
    public static class MapPoints
    {
        private const int TyriaContinent = 1;

        // Which open-world map a wiki continent coordinate belongs to. Rectangles overlap, so story and
        // festival copies ("... (Public)") are skipped and the smallest remaining rectangle wins, which
        // placed 95 % of marker-pack pins on their real map.
        public static MapArea Resolve(IEnumerable<MapArea> maps, double x, double y)
            => maps.Where(m => m.IsPublic && m.Continent == TyriaContinent && !m.Name.Contains("(")
                    && x >= m.Left && x <= m.Right && y >= m.Top && y <= m.Bottom)
                .OrderBy(m => (m.Right - m.Left) * (m.Bottom - m.Top))
                .ThenBy(m => m.Id)
                .FirstOrDefault();

        // Most left first. A step (Bit >= 0) counts once per map; unlabelled pins count one each but rank
        // behind any map with a known unfinished step, since they never tick off.
        public static IReadOnlyList<MapTally> Rank(IEnumerable<(int MapId, int Bit, bool Strong)> points, System.Func<int, MapArea> mapById, int currentMapId, string currentMapName)
            => points
                .Where(p => p.MapId != currentMapId)
                .Select(p => (Point: p, Map: mapById(p.MapId)))
                .Where(p => p.Map != null && p.Map.Name != currentMapName)
                .GroupBy(p => p.Map.Name)
                .Select(g =>
                {
                    var strong = g.Where(p => p.Point.Strong).Select(p => p.Point.Bit).Distinct().Count();
                    return new MapTally(g.Key, strong > 0 ? strong : g.Count(), g.Any(p => p.Map.IsPublic), strong > 0);
                })
                .OrderByDescending(t => t.IsPublic)
                .ThenByDescending(t => t.Strong)
                .ThenByDescending(t => t.Count)
                .ThenBy(t => t.Name, System.StringComparer.Ordinal)
                .ToList();

        public static string GoTo(IReadOnlyList<MapTally> ranked)
        {
            var more = ranked.Count - 1;
            var suffix = more == 0 ? string.Empty : more == 1 ? " +1 more map" : $" +{more} more maps";
            return $"Go to {ranked[0].Name}{suffix}";
        }

        public static string Tooltip(IReadOnlyList<MapTally> ranked)
            => string.Join("\n", ranked.Select(t => t.Strong ? $"{t.Name} ({t.Count} left)" : t.Name));
    }
}
