using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // 0.25.0: answers to "which map is this?" for one map list, kept once found. The Target List asks again for every item that has
    // nothing on the current map, up to four times a second, and each question used to walk the whole list of about a thousand maps.
    // A map's name and place don't change, so neither does the answer. Free of Blish types.
    public sealed class MapLookup
    {
        private readonly object gate = new object();
        private readonly Dictionary<(double X, double Y), MapArea> byPoint = new Dictionary<(double, double), MapArea>();
        private readonly Dictionary<string, MapArea> byName = new Dictionary<string, MapArea>(StringComparer.OrdinalIgnoreCase);

        public MapLookup(IReadOnlyList<MapArea> maps)
        {
            this.Maps = maps;

            foreach (var map in maps.Where(m => m.IsPublic && m.Name != null))
            {
                if (!this.byName.TryGetValue(map.Name, out var first) || map.Id < first.Id)
                {
                    this.byName[map.Name] = map;
                }
            }
        }

        public IReadOnlyList<MapArea> Maps { get; }

        // MapPoints.Resolve, worked out once for each point.
        public MapArea At(double x, double y)
        {
            lock (this.gate)
            {
                if (!this.byPoint.TryGetValue((x, y), out var map))
                {
                    map = MapPoints.Resolve(this.Maps, x, y);
                    this.byPoint[(x, y)] = map;
                }

                return map;
            }
        }

        // The public map that has one of these names, whatever the case; the lowest id when several do, null when none does.
        public MapArea Named(IReadOnlyList<string> names)
        {
            MapArea found = null;

            for (var i = 0; i < (names?.Count ?? 0); i++)
            {
                if (names[i] != null && this.byName.TryGetValue(names[i], out var map) && (found is null || map.Id < found.Id))
                {
                    found = map;
                }
            }

            return found;
        }
    }
}
