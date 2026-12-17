using System;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // World: X east, Y north, Z up. Facing north is (0, 1).
    public class DirectionMathTests
    {
        private const float Pi = (float)Math.PI;

        private static Bearing From(float facingX, float facingY, float targetX, float targetY, float targetZ = 0f, bool heightKnown = false)
            => DirectionMath.Compute(0f, 0f, 0f, facingX, facingY, targetX, targetY, targetZ, heightKnown);

        [Fact]
        public void TargetAhead_IsZero()
            => Assert.Equal(0f, From(0, 1, 0, 50).RelativeRadians, 4);

        [Fact]
        public void TargetToTheRight_IsPositiveQuarterTurn()
            => Assert.Equal(Pi / 2f, From(0, 1, 50, 0).RelativeRadians, 4);

        [Fact]
        public void TargetToTheLeft_IsNegativeQuarterTurn()
            => Assert.Equal(-Pi / 2f, From(0, 1, -50, 0).RelativeRadians, 4);

        [Fact]
        public void TargetBehind_IsHalfTurn()
            => Assert.Equal(Pi, Math.Abs(From(0, 1, 0, -50).RelativeRadians), 4);

        [Fact]
        public void FacingEast_TargetNorth_IsToTheLeft()
            => Assert.Equal(-Pi / 2f, From(1, 0, 0, 50).RelativeRadians, 4);

        [Fact]
        public void FacingLengthDoesNotMatter()
            => Assert.Equal(From(0, 1, 30, 30).RelativeRadians, From(0, 7.5f, 30, 30).RelativeRadians, 4);

        [Fact]
        public void Compass_IsNorthClockwise()
        {
            Assert.Equal(0f, From(0, 1, 0, 50).CompassRadians, 4);
            Assert.Equal(Pi / 2f, From(0, 1, 50, 0).CompassRadians, 4);
            Assert.Equal(Pi, From(0, 1, 0, -50).CompassRadians, 4);
            Assert.Equal(3f * Pi / 2f, From(0, 1, -50, 0).CompassRadians, 4);
        }

        [Fact]
        public void Compass_IgnoresFacing()
            => Assert.Equal(From(0, 1, 40, 10).CompassRadians, From(-1, 0, 40, 10).CompassRadians, 4);

        [Fact]
        public void GroundOnly_HasNoHeightAndUsesGroundDistance()
        {
            var b = From(0, 1, 30, 40, targetZ: 500f, heightKnown: false);
            Assert.Null(b.HeightDelta);
            Assert.Equal(50f, b.GroundMetres, 3);
            Assert.Equal(50f, b.DistanceMetres, 3);
        }

        [Fact]
        public void HeightKnown_IsThreeDimensional_AndDeltaSignIsTargetMinusPlayer()
        {
            var above = DirectionMath.Compute(0, 0, 10, 0, 1, 30, 40, 22, true);
            Assert.Equal(12f, above.HeightDelta.Value, 3);
            Assert.Equal(50f, above.GroundMetres, 3);
            Assert.True(above.DistanceMetres > above.GroundMetres);

            var below = DirectionMath.Compute(0, 0, 10, 0, 1, 30, 40, 4, true);
            Assert.Equal(-6f, below.HeightDelta.Value, 3);
        }

        [Fact]
        public void UnderThreeMetres_IsArrived_ButThreeOrMoreIsNot()
        {
            Assert.True(From(0, 1, 0, 2.9f).Arrived);
            Assert.False(From(0, 1, 0, 3.1f).Arrived);
        }

        [Fact]
        public void HeightDoesNotAffectArrival()
            => Assert.True(From(0, 1, 0, 1, targetZ: 100f, heightKnown: true).Arrived);

        [Fact]
        public void ZeroLengthFacing_IsArrivedWithZeroAngle()
        {
            var b = From(0, 0, 0, 50);
            Assert.True(b.Arrived);
            Assert.Equal(0f, b.RelativeRadians);
        }

        [Fact]
        public void TargetOnThePlayer_IsFiniteAndArrived()
        {
            var b = From(0, 1, 0, 0);
            Assert.True(b.Arrived);
            Assert.Equal(0f, b.RelativeRadians);
            Assert.Equal(0f, b.CompassRadians);
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(45, 1)]
        [InlineData(90, 2)]
        [InlineData(135, 3)]
        [InlineData(180, 4)]
        [InlineData(-135, 5)]
        [InlineData(-90, 6)]
        [InlineData(-45, 7)]
        [InlineData(22, 0)]
        [InlineData(23, 1)]
        [InlineData(-22, 0)]
        [InlineData(-23, 7)]
        [InlineData(157, 3)]
        [InlineData(158, 4)]
        [InlineData(-157, 5)]
        [InlineData(-158, 4)]
        [InlineData(360, 0)]
        [InlineData(-360, 0)]
        public void Octant_SnapsToEightDirections(float degrees, int expected)
            => Assert.Equal(expected, DirectionMath.Octant(degrees * Pi / 180f));

        [Fact]
        public void Octant_ExactBoundaryGoesClockwise()
        {
            Assert.Equal(1, DirectionMath.Octant((float)(Math.PI / 8.0) + 1e-6f));
            Assert.Equal(0, DirectionMath.Octant(-(float)(Math.PI / 8.0) + 1e-6f));
        }

        [Fact]
        public void EndToEnd_EightTargetsAroundAPlayerFacingNorth_GiveEightOctants()
        {
            // Targets at compass 0, 45, 90 ... 315 degrees, 50 m out; player faces north.
            for (var i = 0; i < 8; i++)
            {
                var a = i * Pi / 4f;
                var b = From(0, 1, (float)Math.Sin(a) * 50f, (float)Math.Cos(a) * 50f);
                Assert.Equal(i, DirectionMath.Octant(b.RelativeRadians));
            }
        }
    }
}
