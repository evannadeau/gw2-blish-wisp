using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Wisp.Models.Markers;

namespace Wisp.Services
{
    // 0.33.2: what the player is at, for "stop guiding me here". Plain geometry over what RouteShape.UntaggedLeft says is left.
    public static class RouteAt
    {
        // Where to lead: for each step, and for the unlabelled points together, to its markers if it has any, and only without one to a
        // trail. The wisp doesn't follow trails: it would stop at the nearest bit of one. Says nothing about what's left.
        // A trail with no marker near it waits too, until no unlabelled marker is left. In a real install 397 trails on 153 of 879 maps
        // are like that, but many of those are only a stretch of the way to a marker (in Dive Master all are), so leading to them would
        // go wrong more often than waiting.
        public static List<AchievementObjective> PinsFirst(List<AchievementObjective> left)
        {
            if (!left.Exists(o => o.IsTrail))
            {
                return left;
            }

            var withPin = new HashSet<int>(left.Where(o => !o.IsTrail).Select(o => o.Bit));
            return withPin.Count == 0 ? left : left.Where(o => !o.IsTrail || !withPin.Contains(o.Bit)).ToList();
        }

        // What the Next line leads to when that's an unlabelled one: pins first, then the nearest, however far. By the points and not the
        // line between them, as the Next line does.
        public static RoutePiece Nearest(Vector3 player, IEnumerable<(RoutePiece Piece, IReadOnlyList<AchievementObjective> Left)> left)
            => left
                .OrderBy(l => l.Piece.IsTrail)
                .ThenBy(l => l.Left.Min(p => ObjectiveGeometry.DistanceMetres(player, p)))
                .FirstOrDefault().Piece;

        // From every pack the closest trail and the closest marker within RoutePiece.ReachMetres. Not just the closest of all: packs draw
        // the way to a spot and mark the spot itself, and two packs mark the same spot (in a real install 644 of 2,411 maps have an
        // achievement's unlabelled points from two packs or more), so the wisp would lead straight back to the next of them. Of one pack's
        // markers only the closest: the one beside it is another step's.
        public static IReadOnlyList<RoutePiece> Here(Vector3 player, IEnumerable<(RoutePiece Piece, IReadOnlyList<AchievementObjective> Left)> left)
            => left
                .Select(l => (l.Piece, Distance: DistanceTo(player, l.Piece, l.Left)))
                .Where(l => l.Distance <= RoutePiece.ReachMetres)
                .GroupBy(l => (l.Piece.Pack, l.Piece.IsTrail))
                .Select(g => g.OrderBy(l => l.Distance).First())
                .OrderBy(l => l.Distance)
                .Select(l => l.Piece)
                .ToList();

        // Within reach of it, left or not.
        public static bool IsAt(Vector3 player, RoutePiece piece) => DistanceTo(player, piece, piece.Points) <= RoutePiece.ReachMetres;

        // What to call it: a trail if there is one.
        public static RouteKind KindOf(IReadOnlyList<RoutePiece> here)
            => here.Count == 0 ? RouteKind.None : here.Any(h => h.IsTrail) ? RouteKind.Trail : RouteKind.Pin;

        private static float DistanceTo(Vector3 player, RoutePiece piece, IReadOnlyList<AchievementObjective> left)
        {
            var distance = float.MaxValue;

            // Some of its points were dismissed one by one (before 0.33.2): then there's no line from one to the next.
            var whole = left.Count == piece.Points.Count;

            for (var i = 0; i < left.Count; i++)
            {
                distance = Math.Min(distance, whole && i > 0 ? ObjectiveGeometry.DistanceMetres(player, left[i - 1], left[i]) : ObjectiveGeometry.DistanceMetres(player, left[i]));
            }

            return distance;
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
