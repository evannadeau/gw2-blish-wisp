using System;
using System.Numerics;
using Wisp.Guide;
using Xunit;
using Xunit.Abstractions;

namespace Wisp.Tests
{
    public class ShiftDepthTests
    {
        private readonly ITestOutputHelper output;

        public ShiftDepthTests(ITestOutputHelper output) => this.output = output;

        private static GuidePoint P(Vector3 v) => new GuidePoint(v.X, v.Y, v.Z);

        // The player runs north at speed m/s; the camera sits 10 m behind and orbits at turn rad/s; the wisp is 7 m ahead.
        private static void At(double t, float speed, float turn, out Vector3 camera, out Vector3 forward, out Vector3 wisp)
        {
            var player = new Vector3(0, (float)(speed * t), 0);
            var yaw = 0.5f + (float)(turn * t);
            forward = Vector3.Normalize(new Vector3((float)Math.Sin(yaw), (float)Math.Cos(yaw), -0.3f));
            camera = player + new Vector3(0, 0, 2) - (forward * 10f);
            wisp = player + new Vector3(0, 7, 4);
        }

        private static Vector2 Pixel(Vector3 point, Vector3 camera, Vector3 forward)
        {
            Assert.True(BillboardProjection.TryProject(P(point), 0.4f, P(camera), P(forward), 1.2f, 2560, 1440, out var x, out var y, out _));
            return new Vector2(x, y);
        }

        // Each drawn frame lands in the game 5 to 30 ms late. Error = where it lands minus where it should be; what shows as
        // jitter is how much that error changes from one frame to the next.
        private (double Shifted, double TrueDepth, double UiLayer) Jitter(float speed, float turn)
        {
            var random = new Random(7);
            var depth = new ShiftDepth();
            var last = new Vector2[3];
            var sums = new double[3];
            var n = 0;
            for (var i = 0; i < 400; i++)
            {
                var t = i / 120.0;
                var late = t + 0.005 + (random.NextDouble() * 0.025);
                At(t, speed, turn, out var cam, out var fwd, out var wisp);
                At(late, speed, turn, out var camLate, out var fwdLate, out var wispLate);
                var k = depth.Update(1 / 120.0, P(cam), P(wisp));
                var want = Pixel(wispLate, camLate, fwdLate);
                var errors = new[]
                {
                    Pixel(cam + ((wisp - cam) * k), camLate, fwdLate) - want, // stands still at n times the distance
                    Pixel(wisp, camLate, fwdLate) - want,                     // stands still at its true depth (0.16.0)
                    Pixel(wisp, cam, fwd) - want,                             // not shifted (0.17.1)
                };
                for (var j = 0; j < 3; j++)
                {
                    if (i > 60)
                    {
                        sums[j] += (errors[j] - last[j]).Length();
                    }

                    last[j] = errors[j];
                }

                n += i > 60 ? 1 : 0;
            }

            this.output.WriteLine($"speed {speed}, turn {turn}: shifted {sums[0] / n:F2} px, true depth {sums[1] / n:F2} px, UI layer {sums[2] / n:F2} px");
            return (sums[0] / n, sums[1] / n, sums[2] / n);
        }

        [Fact]
        public void RunningStraight_DoesNotJitter()
        {
            var (shifted, trueDepth, _) = this.Jitter(12f, 0f);
            Assert.InRange(shifted, 0, 0.3);
            Assert.True(trueDepth > 10 * shifted && trueDepth > 1, "the plain 3D layer should jitter, or this test shows nothing");
        }

        [Fact]
        public void TurningTheCameraAroundAStandingPlayer_DoesNotJitter()
        {
            var (shifted, _, uiLayer) = this.Jitter(0f, 1.5f);
            Assert.InRange(shifted, 0, 0.3);
            Assert.True(uiLayer > 3);
        }

        [Theory]
        [InlineData(12f, 1.5f)]
        [InlineData(12f, -1.5f)]
        [InlineData(7f, 3f)]
        public void RunningWhileTurning_IsNoWorseThanTheUiLayer(float speed, float turn)
        {
            var (shifted, _, uiLayer) = this.Jitter(speed, turn);
            Assert.True(shifted <= uiLayer, $"{shifted} vs {uiLayer}");
        }

        [Fact]
        public void StandingStill_OrTeleporting_StaysAtTheTrueDepth()
        {
            var d = new ShiftDepth();
            Assert.Equal(1f, d.Update(0.01, new GuidePoint(0, 0, 0), new GuidePoint(0, 10, 0)));
            Assert.Equal(1f, d.Update(0.01, new GuidePoint(0, 0, 0), new GuidePoint(0, 10, 0)));
            Assert.Equal(1f, d.Update(0.01, new GuidePoint(500, 0, 0), new GuidePoint(500, 10, 0)));
        }
    }
}
