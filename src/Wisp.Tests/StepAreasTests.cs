using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Wisp.Models;
using Wisp.Models.Markers;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class StepAreasTests
    {
        // Three areas side by side, 100 m wide each.
        private static readonly MapSector West = Area("West", 0);
        private static readonly MapSector Middle = Area("Middle", 100);
        private static readonly MapSector East = Area("East", 200);

        private static MapSector Area(string name, float left)
            => new MapSector { Name = name, Outline = new[] { new Vector2(left, 0), new Vector2(left + 100, 0), new Vector2(left + 100, 100), new Vector2(left, 100) } };

        // A trail holds its height last, a marker in the middle (ObjectiveGeometry).
        private static RoutePiece Trail(params float[] x)
        {
            var points = x.Select(at => new AchievementObjective { Bit = -1, IsTrail = true, X = at, Y = 50, Z = -900 }).ToList();
            var piece = new RoutePiece(points[0]);
            points.Skip(1).ToList().ForEach(piece.Add);
            return piece;
        }

        private static RoutePiece Pin(float x) => new RoutePiece(new AchievementObjective { Bit = -1, X = x, Y = -900, Z = 50 });

        [Fact]
        public void APinInAFinishedStepsAreaGoes()
        {
            var areas = new StepAreas(new[] { (West, true), (East, false) }, unplacedOpenStep: true);

            Assert.True(areas.Covers(Pin(50)));
            Assert.False(areas.Covers(Pin(150)));
            Assert.False(areas.Covers(Pin(250)));
        }

        [Fact]
        public void AnAreaTwoStepsNameIsFinishedOnceBothAre()
        {
            Assert.False(new StepAreas(new[] { (West, true), (West, false) }, false).Covers(Pin(50)));
            Assert.True(new StepAreas(new[] { (West, true), (West, true) }, false).Covers(Pin(50)));
        }

        // The start of the trail is outside the area. It goes as one, or the wisp leads to what's left of it.
        [Fact]
        public void ATrailToAFinishedStepGoesAsAWhole()
            => Assert.True(new StepAreas(new[] { (West, true), (East, false) }, false).Covers(Trail(190, 140, 90)));

        [Fact]
        public void ATrailThatAlsoComesByAnOpenStepStays()
        {
            Assert.False(new StepAreas(new[] { (West, true), (East, false) }, false).Covers(Trail(210, 140, 90)));
            Assert.False(new StepAreas(new[] { (West, false), (East, false) }, false).Covers(Trail(50, 90)));
        }

        // Its points are further apart than the area is wide: still the way to that one.
        [Fact]
        public void ATrailComesByAnAreaBetweenItsPointsToo()
        {
            Assert.False(new StepAreas(new[] { (West, true), (Middle, false) }, false).Covers(Trail(50, 250)));
            Assert.True(new StepAreas(new[] { (Middle, true) }, false).Covers(Trail(50, 250)));
        }

        [Fact]
        public void ATrailThroughNoStepsAreaStays()
            => Assert.False(new StepAreas(new[] { (West, true) }, false).Covers(Trail(140, 190)));

        // It could be the way to that one.
        [Fact]
        public void ATrailStaysWhileAnOpenStepsPlaceIsUnknown()
            => Assert.False(new StepAreas(new[] { (West, true) }, unplacedOpenStep: true).Covers(Trail(50, 90)));

        [Fact]
        public void WithoutAreasNothingGoes()
        {
            Assert.False(StepAreas.None.Covers(Pin(50)));
            Assert.False(StepAreas.None.Covers(Trail(50)));
        }

        // Pathing's own library hands over a trail's points with the height last; a marker's file has it in the middle.
        [Fact]
        public void ATrailAndAMarkerAtOneSpotAreInOnePlace()
        {
            var marker = ObjectiveGeometry.ToWorld(new AchievementObjective { X = -314, Y = 160, Z = -375 });
            var trail = ObjectiveGeometry.ToWorld(new AchievementObjective { X = -314, Y = -375, Z = 160, IsTrail = true });

            Assert.Equal((-314f, -375f, 160f), (marker.X, marker.Y, marker.Z));
            Assert.Equal((marker.X, marker.Y, marker.Z), (trail.X, trail.Y, trail.Z));
        }
    }
}
