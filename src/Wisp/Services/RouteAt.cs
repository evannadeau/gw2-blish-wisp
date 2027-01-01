using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Wisp.Models.Markers;

namespace Wisp.Services
{
    // 0.33.2: what the player is at, for "stop guiding me here". Plain geometry over what RouteShape.UntaggedLeft says is left.
    public static class RouteAt
    {
        // The closest piece and its closest point, however far.
        public static (RoutePiece Piece, AchievementObjective Point)? Nearest(Vector3 player, IEnumerable<(RoutePiece Piece, IReadOnlyList<AchievementObjective> Left)> left)
        {
            (RoutePiece, AchievementObjective)? nearest = null;
            var nearestDistance = float.MaxValue;

            foreach (var (piece, points) in left)
            {
                var (point, distance) = Closest(player, points);

                if (distance < nearestDistance)
                {
                    nearest = (piece, point);
                    nearestDistance = distance;
                }
            }

            return nearest;
        }

        // From every pack the closest trail and the closest marker within RoutePiece.ReachMetres. Not just the closest of all: packs draw
        // the way to a spot and mark the spot itself, and two packs mark the same spot (in a real install 644 of 2,411 maps have an
        // achievement's unlabelled points from two packs or more), so the wisp would lead straight back to the next of them. Of one pack's markers only the closest: the one beside it is another
        // step's.
        public static IReadOnlyList<(RoutePiece Piece, AchievementObjective Point)> Here(Vector3 player, IEnumerable<(RoutePiece Piece, IReadOnlyList<AchievementObjective> Left)> left)
            => left
                .Select(l => (l.Piece, Closest: Closest(player, l.Left)))
                .Where(l => l.Closest.Distance <= RoutePiece.ReachMetres)
                .GroupBy(l => (l.Piece.Pack, l.Piece.IsTrail))
                .Select(g => g.OrderBy(l => l.Closest.Distance).First())
                .OrderBy(l => l.Closest.Distance)
                .Select(l => (l.Piece, l.Closest.Point))
                .ToList();

        // What to call it: a trail if there is one.
        public static RouteKind KindOf(IReadOnlyList<(RoutePiece Piece, AchievementObjective Point)> here)
            => here.Count == 0 ? RouteKind.None : here.Any(h => h.Piece.IsTrail) ? RouteKind.Trail : RouteKind.Pin;

        private static (AchievementObjective Point, float Distance) Closest(Vector3 player, IReadOnlyList<AchievementObjective> points)
        {
            AchievementObjective closest = null;
            var distance = float.MaxValue;

            foreach (var point in points)
            {
                var d = ObjectiveGeometry.DistanceMetres(player, point);

                if (d < distance)
                {
                    closest = point;
                    distance = d;
                }
            }

            return (closest, distance);
        }
    }

    // What a right-click on a step would drop.
    public enum RouteKind
    {
        None,
        Pin,
        Trail,
    }
}
