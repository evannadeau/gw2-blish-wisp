using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Wisp.Models.Markers;

namespace Wisp.Services
{
    // 0.25.0: a route sorted by map, once. A route can be hundreds of points over several maps, and the Target List went through all of
    // them three times per item on every refresh, most of the time to find that none is on this map. The pack index never changes a
    // route once it's loaded, so what's kept here stays right; which steps and pins are done is asked every time. Free of Blish types.
    public sealed class RouteShape
    {
        private static readonly ConditionalWeakTable<AchievementRoute, RouteShape> Shapes = new ConditionalWeakTable<AchievementRoute, RouteShape>();

        private readonly Dictionary<int, List<AchievementObjective>> byMap = new Dictionary<int, List<AchievementObjective>>();
        private readonly List<(int MapId, int Bit)> steps = new List<(int, int)>();
        private readonly Dictionary<int, List<RoutePiece>> untagged = new Dictionary<int, List<RoutePiece>>();

        private RouteShape(AchievementRoute route)
        {
            var seen = new HashSet<(int, int)>();
            var lastTrails = new Dictionary<(int, string), RoutePiece>();

            foreach (var objective in route.Objectives)
            {
                if (!this.byMap.TryGetValue(objective.MapId, out var here))
                {
                    this.byMap[objective.MapId] = here = new List<AchievementObjective>();
                }

                here.Add(objective);

                if (objective.Bit >= 0)
                {
                    if (seen.Add((objective.MapId, objective.Bit)))
                    {
                        this.steps.Add((objective.MapId, objective.Bit));
                    }

                    continue;
                }

                if (!this.untagged.TryGetValue(objective.MapId, out var pieces))
                {
                    this.untagged[objective.MapId] = pieces = new List<RoutePiece>();
                }

                // A trail's points come in a row, one trail of a category after the other.
                if (objective.IsTrail && lastTrails.TryGetValue((objective.MapId, objective.Namespace), out var trail) && trail.Continues(objective))
                {
                    trail.Add(objective);
                    continue;
                }

                var piece = new RoutePiece(objective);
                pieces.Add(piece);

                if (objective.IsTrail)
                {
                    lastTrails[(objective.MapId, objective.Namespace)] = piece;
                }
            }
        }

        public static RouteShape Of(AchievementRoute route) => Shapes.GetValue(route, r => new RouteShape(r));

        // This map's points, in the route's own order.
        public IReadOnlyList<AchievementObjective> On(int mapId)
            => this.byMap.TryGetValue(mapId, out var here) ? here : (IReadOnlyList<AchievementObjective>)Array.Empty<AchievementObjective>();

        // This map's unlabelled points that still count as left, piece by piece: the one rule for the Next line, the arrows, the wisp,
        // the waypoint, a card's line and Here.
        public IEnumerable<(RoutePiece Piece, IReadOnlyList<AchievementObjective> Left)> UntaggedLeft(int mapId, UntaggedRule rule)
        {
            if (!this.untagged.TryGetValue(mapId, out var pieces) || rule.MapFinished(mapId))
            {
                yield break;
            }

            var areas = rule.Areas(mapId);

            foreach (var piece in pieces)
            {
                if (areas.Covers(piece) || (piece.IsTrail && rule.AnyDismissed && rule.TrailDropped(piece)))
                {
                    continue;
                }

                var left = LeftOf(piece, rule);

                if (left.Count > 0)
                {
                    yield return (piece, left);
                }
            }
        }

        // The piece's own list unless some of its points are done.
        private static IReadOnlyList<AchievementObjective> LeftOf(RoutePiece piece, UntaggedRule rule)
        {
            List<AchievementObjective> left = null;

            // A trail's points have no guid.
            if (piece.IsTrail && !rule.AnyDismissed)
            {
                return piece.Points;
            }

            for (var i = 0; i < piece.Points.Count; i++)
            {
                var point = piece.Points[i];

                if ((rule.AnyDismissed || !string.IsNullOrEmpty(point.Guid)) && rule.PinDone(point))
                {
                    left = left ?? piece.Points.Take(i).ToList();
                }
                else
                {
                    left?.Add(point);
                }
            }

            return left ?? piece.Points;
        }

        // Every unlabelled piece, left or not.
        public IEnumerable<RoutePiece> Untagged => this.untagged.Values.SelectMany(p => p);

        // What's left on every map: a step once for each map it's on, and a map's unlabelled points together with how many they are.
        public IEnumerable<(int MapId, int Bit, bool Strong, int Count)> Left(Func<int, bool> bitFinished, UntaggedRule rule)
        {
            foreach (var (mapId, bit) in this.steps)
            {
                if (!bitFinished(bit))
                {
                    yield return (mapId, bit, true, 1);
                }
            }

            foreach (var mapId in this.untagged.Keys)
            {
                var count = 0;

                foreach (var (_, left) in this.UntaggedLeft(mapId, rule))
                {
                    count += left.Count;
                }

                if (count > 0)
                {
                    yield return (mapId, -1, false, count);
                }
            }
        }
    }
}
