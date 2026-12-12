using Microsoft.Xna.Framework;
using System.Collections.Generic;

namespace Quarry.Models
{
    // Phase 29: one map sector, from /v2/continents/.../maps/:id (the same fetch MapWaypoint comes from),
    // positioned the same way. Its Coord is a centroid, not a point an objective sits at -- callers using
    // it as a target must say so, not imply the precision of a real objective coordinate.
    public class MapSector
    {
        public string Name { get; set; }

        public Vector2 World { get; set; }

        // The sector's boundary polygon in the same world space as World (null when the API gave none).
        public IReadOnlyList<Vector2> Outline { get; set; }

        // Even-odd point-in-polygon test. False when there is no usable outline.
        public bool Contains(Vector2 point)
        {
            var outline = this.Outline;

            if (outline is null || outline.Count < 3)
            {
                return false;
            }

            var inside = false;

            for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
            {
                var a = outline[i];
                var b = outline[j];

                if ((a.Y > point.Y) != (b.Y > point.Y)
                    && point.X < ((b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y)) + a.X)
                {
                    inside = !inside;
                }
            }

            return inside;
        }
    }
}
