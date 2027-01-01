using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Wisp.Models;
using Wisp.Models.Markers;

namespace Wisp.Services
{
    // 0.33.2: what belongs together among a route's unlabelled points on a map: one marker, or one path of a trail (TrailPaths). Made once by
    // RouteShape.
    public sealed class RoutePiece
    {
        // Who stands on a trail is this close to the line between its points: in a real install the line is at most 23 m off the way the
        // pack draws.
        public const float ReachMetres = 25f;

        private const float AlongMetres = 10f;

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

        // How long the trail is.
        public float Metres { get; private set; }

        public void Add(AchievementObjective point)
        {
            this.Metres += Vector3.Distance(ObjectiveGeometry.ToWorld(this.points[this.points.Count - 1]), ObjectiveGeometry.ToWorld(point));
            this.points.Add(point);
        }

        // Worked out once for each area: a trail can have hundreds of points, and this is asked several times a second.
        public bool Touches(MapSector area)
        {
            lock (this.touches)
            {
                if (!this.touches.TryGetValue(area, out var touches))
                {
                    this.touches[area] = touches = this.Along().Any(area.Contains);
                }

                return touches;
            }
        }

        // The ground it covers, also between its points: an area can be narrower than the way from one to the next.
        private IEnumerable<Vector2> Along()
        {
            var last = ObjectiveGeometry.Ground(this.points[0]);
            yield return last;

            for (var i = 1; i < this.points.Count; i++)
            {
                var next = ObjectiveGeometry.Ground(this.points[i]);
                var (dx, dy) = (next.X - last.X, next.Y - last.Y);
                var steps = (int)Math.Ceiling(Math.Sqrt((dx * dx) + (dy * dy)) / AlongMetres);

                for (var step = 1; step < steps; step++)
                {
                    yield return new Vector2(last.X + (dx * step / steps), last.Y + (dy * step / steps));
                }

                yield return next;
                last = next;
            }
        }
    }
}
