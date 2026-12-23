using System;
using Wisp.Guide;
using Xunit;

namespace Wisp.Tests
{
    public class TargetGlideTests
    {
        private const double Dt = 1 / 60.0;

        private static readonly GuidePoint Ahead = new GuidePoint(0, 5, 3);

        private static double Ground(GuidePoint p) => Math.Sqrt((p.X * p.X) + (p.Y * p.Y));

        private static double Distance(GuidePoint a, GuidePoint b)
            => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow(a.Z - b.Z, 2));

        [Theory]
        [InlineData(5, 0)]
        [InlineData(-3, 4)]
        [InlineData(0.01, -5)]
        [InlineData(-0.01, -5)]
        public void ANewTarget_SwingsItAroundThePlayer_WithoutAJump(double x, double y)
        {
            var glide = new TargetGlide();
            var last = glide.Update(Dt, Ahead);
            Assert.Equal(0, Distance(last, Ahead));

            var next = new GuidePoint((float)x, (float)y, 4);
            glide.Start();
            for (var t = 0.0; t < 1.3; t += Dt)
            {
                var spot = glide.Update(Dt, next);
                Assert.InRange(Distance(spot, last), 0, 0.5); // metres in one frame
                Assert.InRange(Ground(spot), 4.9, 5.1);       // around the player, never through them
                last = spot;
            }

            Assert.Equal(0, Distance(last, next), 4);
        }

        // The player runs or turns while it swings to a target nearly opposite: the short way around changes side.
        [Theory]
        [InlineData(1)]
        [InlineData(-1)]
        public void ATargetThatPassesTheOppositeSide_DoesNotThrowItAcross(int side)
        {
            var glide = new TargetGlide();
            var last = glide.Update(Dt, Ahead);
            glide.Start();
            var next = Ahead;
            for (var t = 0.0; t < 1.5; t += Dt)
            {
                var angle = (-Math.PI / 2) + (side * (0.1 - (t * 0.4)));
                next = new GuidePoint((float)(5 * Math.Cos(angle)), (float)(5 * Math.Sin(angle)), 3);
                var spot = glide.Update(Dt, next);
                Assert.InRange(Distance(spot, last), 0, 0.6);
                last = spot;
            }

            Assert.Equal(0, Distance(last, next), 4);
        }

        [Fact]
        public void AnotherTargetHalfway_CarriesOnFromThere()
        {
            var glide = new TargetGlide();
            glide.Update(Dt, Ahead);
            glide.Start();
            var last = Ahead;
            for (var t = 0.0; t < 0.4; t += Dt)
            {
                last = glide.Update(Dt, new GuidePoint(5, 0, 3));
            }

            glide.Start();
            Assert.InRange(Distance(glide.Update(Dt, new GuidePoint(-5, 0, 3)), last), 0, 0.1);
        }

        [Fact]
        public void TheFirstTarget_AndOneAfterAReset_AreShownWhereTheyAre()
        {
            var glide = new TargetGlide();
            glide.Start();
            Assert.Equal(0, Distance(glide.Update(Dt, Ahead), Ahead));

            glide.Reset();
            glide.Start();
            var next = new GuidePoint(5, 0, 3);
            Assert.Equal(0, Distance(glide.Update(Dt, next), next));
        }

        [Fact]
        public void FromStraightOverhead_ItMovesOut()
        {
            var glide = new TargetGlide();
            glide.Update(Dt, new GuidePoint(0, 0, 4));
            glide.Start();
            var spot = glide.Update(0.25, Ahead);
            Assert.InRange(spot.Y, 1, 4);
            Assert.Equal(0, spot.X, 3);
        }
    }
}
