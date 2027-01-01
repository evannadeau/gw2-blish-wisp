using System;
using System.Collections.Generic;
using System.Numerics;

namespace Wisp.Services
{
    // 0.33.2: turns the sections of a pack's trail file into paths of sampled points, for the marker index. Free of Blish and TmfLib.
    public static class TrailPaths
    {
        // A trail is a path, not a point, so "how far away is it" needs points along it. By distance, not a number per section: that
        // wastes two dozen on 10 m and leaves 500 m coarse.
        public const float SpacingMetres = 25f;

        // A longer section gets its points further apart, so that it's covered to its end. That's from 6.3 km on; the longest in four
        // packs is 5.6 km. Until 0.33.2 it was 64, and the far end of anything over 1.6 km was missing: 3% of all trail points.
        public const int MaxPointsPerSection = 256;

        // Packs cut one way into many sections: half of them are under 24 m long, and the next one of the same file goes on where the
        // last stopped. Measured at 5,500 such places on maps with markers of the achievement: up to 5 m apart, 6% of the first sections
        // end at a marker, up to 20 m 7%. From 20 m on it's a third, as many as between trails that have nothing to do with each other.
        // Points inside a section are up to 18 m apart.
        public const float JoinMetres = 20f;

        // A file's sections in their order. Every section keeps its own ends.
        public static List<List<Vector3>> Of(IEnumerable<Vector3[]> sections)
        {
            var paths = new List<List<Vector3>>();

            foreach (var section in sections)
            {
                var points = Sample(section);

                if (points.Count == 0)
                {
                    continue;
                }

                var path = paths.Count == 0 ? null : paths[paths.Count - 1];

                if (path != null && Vector3.Distance(path[path.Count - 1], points[0]) <= JoinMetres)
                {
                    path.AddRange(points);
                }
                else
                {
                    paths.Add(points);
                }
            }

            return paths;
        }

        // The first point, then one about every SpacingMetres along the way, then the last.
        public static List<Vector3> Sample(Vector3[] section)
        {
            var kept = new List<Vector3>();

            if (section.Length == 0)
            {
                return kept;
            }

            var length = 0f;

            for (var i = 1; i < section.Length; i++)
            {
                length += Vector3.Distance(section[i - 1], section[i]);
            }

            var spacing = Math.Max(SpacingMetres, length / (MaxPointsPerSection - 2));
            var sinceKept = 0f;
            kept.Add(section[0]);

            for (var i = 1; i < section.Length; i++)
            {
                sinceKept += Vector3.Distance(section[i - 1], section[i]);

                if (sinceKept >= spacing)
                {
                    kept.Add(section[i]);
                    sinceKept = 0f;
                }
            }

            if (sinceKept > 0f)
            {
                kept.Add(section[section.Length - 1]);
            }

            return kept;
        }
    }
}
