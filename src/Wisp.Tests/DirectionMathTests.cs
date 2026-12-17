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

        // 0.9.1: the arrow rotates freely, so the angle must come through exact, not snapped to a sector.
        [Theory]
        [InlineData(0)]
        [InlineData(7)]
        [InlineData(10)]
        [InlineData(23)]
        [InlineData(61)]
        [InlineData(-33)]
        [InlineData(-120)]
        [InlineData(170)]
        public void RelativeAngle_IsExactNotQuantised(float degrees)
        {
            var a = degrees * Pi / 180f;
            var b = From(0, 1, (float)Math.Sin(a) * 50f, (float)Math.Cos(a) * 50f);
            Assert.Equal(a, b.RelativeRadians, 4);
        }

        [Fact]
        public void RelativeAngle_VariesSmoothlyAsTheCameraTurns()
        {
            // One degree of camera turn moves the angle by one degree: no steps.
            var previous = float.NaN;
            for (var deg = 0; deg < 20; deg++)
            {
                var f = deg * Pi / 180f;
                var b = DirectionMath.Compute(0, 0, 0, (float)Math.Sin(f), (float)Math.Cos(f), 0, 50, 0, false);

                if (!float.IsNaN(previous))
                {
                    Assert.Equal(Pi / 180f, previous - b.RelativeRadians, 4);
                }

                previous = b.RelativeRadians;
            }
        }

        [Theory]
        [InlineData(10f, 8f, true)]
        [InlineData(10f, -8f, true)]
        [InlineData(30f, 5f, true)]
        [InlineData(30f, -5f, true)]
        [InlineData(30.1f, 8f, false)]
        [InlineData(200f, 40f, false)]
        [InlineData(10f, 4.9f, false)]
        [InlineData(10f, -4.9f, false)]
        [InlineData(10f, 0f, false)]
        public void ShowHeight_OnlyWhenCloseAndOnAnotherLevel(float ground, float delta, bool expected)
            => Assert.Equal(expected, DirectionMath.ShowHeight(ground, delta));
    }
}
