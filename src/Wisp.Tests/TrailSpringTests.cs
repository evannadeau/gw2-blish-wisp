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

        // Standing for a second, then running north at 7.5 m/s (the game's running speed out of combat).
        private static GuidePoint Dash(double t) => new GuidePoint(0, (float)(t < 1 ? 0 : 7.5 * (t - 1)), 0);

        // Standing for a second, then a jump about a metre high.
        private static GuidePoint Jump(double t)
        {
            var s = Math.Max(0, t - 1);
            return new GuidePoint(0, 0, (float)Math.Max(0, (6.5 * s) - (10 * s * s)));
        }

        [Theory]
        [InlineData(WispTrailing.Light, 1.0, 1.6)]
        [InlineData(WispTrailing.Medium, 2.0, 2.9)]
        [InlineData(WispTrailing.Strong, 3.4, 4.5)]
        public void ADash_LeavesItBehind_ThenItGlidesBack(WispTrailing trailing, double least, double most)
        {
            double furthest = 0, end = 1;
            Run(trailing, 9, Dash, (t, o) =>
            {
                Assert.True(o.Y <= 0.001, "it never gets ahead");
                furthest = Math.Max(furthest, -o.Y);
                end = Length(o);
            });
            Assert.InRange(furthest, least, most);
            Assert.InRange(end, 0, 0.02);
        }

        [Theory]
        [InlineData(WispTrailing.Light, 0.4, 1.0)]
        [InlineData(WispTrailing.Medium, 0.8, 1.5)]
        [InlineData(WispTrailing.Strong, 1.3, 2.2)]
        public void AJump_DipsIt_ThenLiftsIt(WispTrailing trailing, double least, double most)
        {
            float lowest = 0, highest = 0;
            Run(trailing, 6, Jump, (t, o) =>
            {
                lowest = Math.Min(lowest, o.Z);
                highest = Math.Max(highest, o.Z);
            });
            Assert.InRange(-lowest, least, most);
            Assert.InRange(highest, 0.1, 1.4);
            Assert.True(highest < -lowest, "it mostly stays below, then settles");
        }

        // 0.18.2: stopping used to throw it as far ahead as starting had left it behind.
        [Theory]
        [InlineData(WispTrailing.Light)]
        [InlineData(WispTrailing.Medium)]
        [InlineData(WispTrailing.Strong)]
        public void Stopping_OrADodge_NeverThrowsItAhead(WispTrailing trailing)
        {
            Run(trailing, 9, t => new GuidePoint(0, (float)(7.5 * Math.Min(Math.Max(0, t - 1), 3)), 0), (t, o) => Assert.InRange(o.Y, -5, 0.01));
            Run(trailing, 9, t => new GuidePoint(0, (float)((7.5 * t) + (2.7 * Math.Min(Math.Max(0, t - 1), 0.75))), 0), (t, o) => Assert.InRange(o.Y, -5, 0.01));
        }

        [Fact]
        public void Landing_NeverThrowsItIntoTheGround()
            => Run(WispTrailing.Strong, 6, t => new GuidePoint(0, 0, (float)(-10 * Math.Pow(Math.Min(Math.Max(0, t - 1), 1), 2))), (t, o) => Assert.InRange(o.Z, -0.01, TrailSpring.MaxHeightMetres));

        [Fact]
        public void TurningAround_LeavesItBehindAgain()
        {
            var furthest = 0f;
            Run(WispTrailing.Medium, 7, t => new GuidePoint(0, (float)(7.5 * (Math.Min(t, 5) - Math.Max(0, t - 5))), 0), (t, o) => furthest = Math.Max(furthest, o.Y));
            Assert.InRange(furthest, 1.5f, 3f);
        }

        // Still behind a second after moving off: it takes a moment, it doesn't snap back.
        [Fact]
        public void ItTakesAMomentToCatchUp()
        {
            var after = 0f;
            Run(WispTrailing.Medium, 2.5, Dash, (t, o) => after = o.Y);
            Assert.InRange(-after, 1.2f, 3f);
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
                    Assert.InRange(Length(o), 0, 0.15);
                    Assert.InRange(Math.Abs(o.Y - last.Y), 0, 0.02);
                }

                last = o;
            }
        }

        // The game slower or faster than Blish: some frames repeat the last position, some skip one.
        [Theory]
        [InlineData(144, 30)]
        [InlineData(60, 24)]
        [InlineData(60, 40)]
        [InlineData(60, 50)]
        [InlineData(60, 58)]
        [InlineData(60, 90)]
        [InlineData(60, 144)]
        public void SteadyRunning_AtAnyGameFrameRate_StaysPut(int blish, int game)
        {
            Run(WispTrailing.Strong, 10, t => new GuidePoint(0, (float)(12 * Math.Floor((t + 0.003) * game) / game), 0), (t, o) =>
            {
                if (t > 6)
                {
                    Assert.InRange(Length(o), 0, 0.1); // metres, with the wisp 5 m ahead; it was up to 1.95 before
                }
            }, 1.0 / blish);
        }

        // The game stops for a moment and then catches up, while Blish keeps drawing.
        [Theory]
        [InlineData(0.1)]
        [InlineData(0.2)]
        [InlineData(0.4)]
        public void AStutter_WhileRunningSteadily_LeavesItInPlace(double gap)
            => Run(WispTrailing.Medium, 8, t => new GuidePoint(0, (float)(7.5 * (t > 4 && t < 4 + gap ? 4 : t)), 0), (t, o) => Assert.InRange(Length(o), 0, 0.1));

        [Fact]
        public void StoppingForAWhile_ThenRunningAgain_LeavesItBehindAgain()
        {
            var furthest = 0f;
            Run(WispTrailing.Medium, 14, t => new GuidePoint(0, (float)(7.5 * (Math.Min(t, 8) + Math.Max(0, t - 10))), 0), (t, o) => furthest = t > 10 ? Math.Min(furthest, o.Y) : 0);
            Assert.InRange(-furthest, 2.0f, 2.9f);
        }

        [Fact]
        public void ABadPosition_IsForgotten()
        {
            var spring = new TrailSpring();
            spring.Update(0, new GuidePoint(0, 0, 0), WispTrailing.Medium);
            Assert.Equal(0, Length(spring.Update(Dt, new GuidePoint(float.NaN, 0, 0), WispTrailing.Medium)));
            Assert.Equal(0, Length(spring.Update(Dt, new GuidePoint(0, 0, 0), WispTrailing.Medium)));
            Assert.False(double.IsNaN(Length(spring.Update(Dt, new GuidePoint(0, 0.1f, 0), WispTrailing.Medium))));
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
            Run(WispTrailing.Strong, 3, t => new GuidePoint(0, (float)(t < 1 ? 0 : 200 * (t - 1)), 0), (t, o) => Assert.InRange(Length(o), 0, TrailSpring.MaxGroundMetres));
            Run(WispTrailing.Strong, 3, t => new GuidePoint(0, 0, (float)(t < 1 ? 0 : 60 * (t - 1))), (t, o) => Assert.InRange(-o.Z, 0, TrailSpring.MaxHeightMetres));
        }
    }
}
