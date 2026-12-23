using System;
using Wisp.Guide;
using Xunit;

namespace Wisp.Tests
{
    public class TrailSpringTests
    {
        private const double Dt = 1 / 120.0;

        private static double Length(GuidePoint p) => Math.Sqrt((p.X * p.X) + (p.Y * p.Y) + (p.Z * p.Z));

        // Runs a position over time through the spring and hands each frame's offset to the check.
        private static void Run(WispTrailing trailing, double seconds, Func<double, GuidePoint> player, Action<double, GuidePoint> check, double dt = Dt)
        {
            var spring = new TrailSpring();
            for (var t = 0.0; t < seconds; t += dt)
            {
                check(t, spring.Update(t == 0 ? 0 : dt, player(t), trailing));
            }
        }

        // Standing for a second, then running north at 15 m/s.
        private static GuidePoint Dash(double t) => new GuidePoint(0, (float)(t < 1 ? 0 : 15 * (t - 1)), 0);

        [Theory]
        [InlineData(WispTrailing.Light, 0.3, 0.7)]
        [InlineData(WispTrailing.Medium, 0.6, 1.1)]
        [InlineData(WispTrailing.Strong, 1.0, 1.8)]
        public void ADash_LeavesItBehind_ThenItGlidesBack(WispTrailing trailing, double least, double most)
        {
            double furthest = 0, end = 1;
            Run(trailing, 4, Dash, (t, o) =>
            {
                Assert.True(o.Y <= 0.001, "it never gets ahead");
                furthest = Math.Max(furthest, -o.Y);
                end = Length(o);
            });
            Assert.InRange(furthest, least, most);
            Assert.InRange(end, 0, 0.02);
        }

        [Fact]
        public void AJump_LeavesItBelow_OnTheWayUp()
        {
            var lowest = 0f;
            Run(WispTrailing.Medium, 0.7, t => new GuidePoint(0, 0, (float)(t < 0.5 ? 0 : 6 * (t - 0.5))), (t, o) => lowest = Math.Min(lowest, o.Z));
            Assert.InRange(lowest, -0.5f, -0.1f);
        }

        // The reason it isn't a plain follower: uneven frames while running steadily must not show.
        [Fact]
        public void SteadyRunning_WithUnevenSamples_StaysPut()
        {
            var random = new Random(3);
            var spring = new TrailSpring();
            var last = default(GuidePoint);
            for (var i = 0; i < 600; i++)
            {
                var sampled = (i * Dt) + (random.NextDouble() * 0.006); // up to 6 ms late, while we count even frames
                var o = spring.Update(i == 0 ? 0 : Dt, new GuidePoint(0, (float)(12 * sampled), 0), WispTrailing.Medium);
                if (i > 240)
                {
                    Assert.InRange(Length(o), 0, 0.06);
                    Assert.InRange(Math.Abs(o.Y - last.Y), 0, 0.012);
                }

                last = o;
            }
        }

        [Fact]
        public void TheFrameRate_DoesNotChangeThePath()
        {
            double slow = 0, fast = 0;
            Run(WispTrailing.Medium, 3, Dash, (t, o) => slow = Math.Max(slow, -o.Y), 1 / 40.0);
            Run(WispTrailing.Medium, 3, Dash, (t, o) => fast = Math.Max(fast, -o.Y), 1 / 200.0);
            Assert.InRange(slow / fast, 0.85, 1.15);
        }

        [Fact]
        public void Off_Teleport_AndHugePushes_AreSafe()
        {
            Run(WispTrailing.Off, 2, Dash, (t, o) => Assert.Equal(0, Length(o)));
            Run(WispTrailing.Strong, 2, t => new GuidePoint(0, t < 1 ? 0 : 5000, 0), (t, o) => Assert.Equal(0, Length(o), 3));
            Run(WispTrailing.Strong, 3, t => new GuidePoint(0, (float)(t < 1 ? 0 : 200 * (t - 1)), 0), (t, o) => Assert.InRange(Length(o), 0, TrailSpring.MaxMetres));
        }
    }
}
