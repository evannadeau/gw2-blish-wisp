using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Wisp.Models;
using Wisp.Models.Markers;

namespace Wisp.Services
{
    // 0.33.2: what belongs together among a route's unlabelled points on a map: one marker, or one connected trail. Made once by
    // RouteShape.
    public sealed class RoutePiece
    {
        // The pack index keeps a trail's points 25 m apart, or further where the pack's own points are, and not where one trail ends and
        // the next begins. Measured on four packs (57,000 gaps within a trail, 7,500 between two): 93 % of the gaps within one are at most
        // 50 m. With it, every map of Dive Master gets a trail for each of its diving points.
        public const float TrailGapMetres = 50f;

        // Half of that: whoever stands on a trail is this close to one of its points.
        public const float ReachMetres = 25f;

        private readonly List<AchievementObjective> points = new List<AchievementObjective>();

        // Which areas it passes through; they don't change. Areas are kept for the session.
        private readonly Dictionary<MapSector, bool> touches = new Dictionary<MapSector, bool>();

        public RoutePiece(AchievementObjective first)
        {
            this.points.Add(first);
        }

        public bool IsTrail => this.points[0].IsTrail;

        // The pack: the first part of the category name.
        public string Pack
        {
            get
            {
                var category = this.points[0].Namespace ?? string.Empty;
                var dot = category.IndexOf('.');
                return dot < 0 ? category : category.Substring(0, dot);
            }
        }

        public IReadOnlyList<AchievementObjective> Points => this.points;

        // next: the one after this piece's last in the pack's own order, of the same category and map.
        public bool Continues(AchievementObjective next)
            => this.IsTrail && next.IsTrail && Vector3.Distance(ObjectiveGeometry.ToWorld(this.points[this.points.Count - 1]), ObjectiveGeometry.ToWorld(next)) <= TrailGapMetres;

        public void Add(AchievementObjective point) => this.points.Add(point);

        // Worked out once for each area: a trail can have hundreds of points, and this is asked several times a second.
        public bool Touches(MapSector area)
        {
            lock (this.touches)
            {
                if (!this.touches.TryGetValue(area, out var touches))
                {
                    this.touches[area] = touches = this.points.Exists(p => area.Contains(ObjectiveGeometry.Ground(p)));
                }

                return touches;
            }
        }
    }
}
