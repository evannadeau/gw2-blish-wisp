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
            => RouteAt.Here(new Vector3(x, y, 9), Left(pieces));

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
            var farTrail = Trail("a.x", 3000);

            Assert.Same(trail, RouteAt.Nearest(new Vector3(260, 0, 9), Left(farTrail, trail)));
            Assert.Null(RouteAt.Nearest(default, Left()));

            // As the Next line does: the pin, while there is one.
            Assert.Same(pin, RouteAt.Nearest(new Vector3(260, 0, 9), Left(farTrail, pin, trail)));
        }

        // A long section has its points further apart than the reach is wide.
        [Theory]
        [InlineData(200, 24, 1)]
        [InlineData(200, 26, 0)]
        [InlineData(-10, 0, 1)]
        [InlineData(-30, 0, 0)]
        [InlineData(425, 0, 1)]
        public void TheReachIsToTheLineBetweenTwoPoints(float x, float y, int pieces)
        {
            var trail = new RoutePiece(new AchievementObjective { Bit = -1, IsTrail = true, Z = 9 });
            trail.Add(new AchievementObjective { Bit = -1, IsTrail = true, X = 400, Z = 9 });

            Assert.Equal(pieces, Here(x, y, trail).Count());
            Assert.Equal(pieces == 1, RouteAt.IsAt(new Vector3(x, y, 9), trail));
        }

        private static AchievementObjective Point(int bit, bool trail, float x) => new AchievementObjective { Bit = bit, IsTrail = trail, X = x };

        // Dive Master in Lion's Arch: the trail begins at the waypoint, the goggles are 460 m on.
        [Fact]
        public void TheWayLeadsToTheGogglesNotToTheTrailNearby()
        {
            var left = Enumerable.Range(0, 20).Select(i => Point(-1, true, i * 24)).Append(Point(-1, false, 458)).ToList();

            Assert.Equal(new[] { 458f }, RouteAt.PinsFirst(left).Select(p => p.X));
        }

        [Fact]
        public void WithoutAPinTheTrailCounts()
        {
            var left = new List<AchievementObjective> { Point(-1, true, 1), Point(-1, true, 2) };

            Assert.Equal(left, RouteAt.PinsFirst(left));
        }

        // Step 2's pin doesn't take away step 1's trail.
        [Fact]
        public void EachStepGoesByItsOwnPins()
        {
            var left = new List<AchievementObjective> { Point(1, true, 1), Point(2, true, 2), Point(2, false, 3), Point(-1, true, 4), Point(0, false, 5) };

            Assert.Equal(new[] { 1f, 3f, 4f, 5f }, RouteAt.PinsFirst(left).Select(p => p.X));
        }

        [Fact]
        public void APointThatIsNoLongerLeftIsNotClose()
        {
            var trail = Trail("a.x", 0);

            Assert.Empty(RouteAt.Here(new Vector3(200, 0, 9), new[] { (trail, (IReadOnlyList<AchievementObjective>)trail.Points.Take(3).ToList()) }));
        }
    }
}
