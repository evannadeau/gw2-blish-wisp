using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Wisp.Models.Markers;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class RouteAtTests
    {
        // A trail along the ground to x = length, 9 m up.
        private static RoutePiece Trail(string category, float y, float length = 200)
        {
            var piece = new RoutePiece(new AchievementObjective { Bit = -1, IsTrail = true, Namespace = category, X = 0, Y = y, Z = 9 });

            for (var x = 25f; x <= length; x += 25)
            {
                piece.Add(new AchievementObjective { Bit = -1, IsTrail = true, Namespace = category, X = x, Y = y, Z = 9 });
            }

            return piece;
        }

        private static RoutePiece Pin(string category, float x, float y) => new RoutePiece(new AchievementObjective { Bit = -1, Namespace = category, X = x, Y = 9, Z = y });

        private static IEnumerable<(RoutePiece, IReadOnlyList<AchievementObjective>)> Left(params RoutePiece[] pieces) => pieces.Select(p => (p, p.Points));

        private static IEnumerable<RoutePiece> Here(float x, float y, params RoutePiece[] pieces)
            => RouteAt.Here(new Vector3(x, y, 9), Left(pieces)).Select(p => p.Piece);

        [Fact]
        public void TheClosestTrailIsTheOneThePlayerIsAt()
        {
            var (near, far) = (Trail("a.x", 0), Trail("a.x", 20));

            Assert.Equal(new[] { near }, Here(110, 5, far, near));
        }

        // So ticking an old step from afar doesn't drop an open step's trail.
        [Theory]
        [InlineData(25, 1)]
        [InlineData(26, 0)]
        public void OutOfReachThereIsNothing(float away, int pieces)
            => Assert.Equal(pieces, Here(100, away, Trail("a.x", 0)).Count());

        [Fact]
        public void HeightCountsToo()
            => Assert.Empty(RouteAt.Here(new Vector3(100, 0, 60), Left(Trail("a.x", 0))));

        // Dive Master: one pack draws the way there, another marks the spot. With only one of them gone the wisp leads straight back.
        [Fact]
        public void TheWayAndTheMarkerAtItsEndGoTogetherAlsoFromTwoPacks()
        {
            var (trail, own, other) = (Trail("a.goggles.map", 0), Pin("a.goggles.spot", 203, 0), Pin("b.dive", 196, 3));

            Assert.Equal(new[] { trail, own, other }.ToHashSet(), Here(200, 0, trail, own, other).ToHashSet());
        }

        // The one next to it belongs to another step.
        [Fact]
        public void OfOnePacksMarkersOnlyTheClosestGoes()
        {
            var (here, next) = (Pin("a.books", 0, 0), Pin("a.books", 10, 0));

            Assert.Equal(new[] { here }, Here(2, 0, next, here));
        }

        [Fact]
        public void TheClosestOfAllHasNoLimit()
        {
            var (trail, pin) = (Trail("a.x", 0), Pin("b.y", 900, 0));
            var nearest = RouteAt.Nearest(new Vector3(260, 0, 9), Left(pin, trail)).Value;

            Assert.Same(trail, nearest.Piece);
            Assert.Equal(200, nearest.Point.X);
            Assert.Null(RouteAt.Nearest(default, Left()));
        }

        [Fact]
        public void APointThatIsNoLongerLeftIsNotClose()
        {
            var trail = Trail("a.x", 0);

            Assert.Empty(RouteAt.Here(new Vector3(200, 0, 9), new[] { (trail, (IReadOnlyList<AchievementObjective>)trail.Points.Take(3).ToList()) }));
        }
    }
}
