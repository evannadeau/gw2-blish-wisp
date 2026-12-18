using System;
using Wisp.Guide;
using Xunit;

namespace Wisp.Tests
{
    public class PlayerMotionTests
    {
        private const float Speed = 8f; // metres per second, east
        private const double TickDt = 1.0 / 30.0;

        private static GuidePoint At(double t) => new GuidePoint((float)(Speed * t), 0f, 0f);

        // Simulates frames at frameDt against ticks every TickDt, feeding true position at the tick time.
        private static System.Collections.Generic.List<(double Time, float X)> Run(double frameDt, double seconds, Func<double, GuidePoint> truth)
        {
            var motion = new PlayerMotion();
            var result = new System.Collections.Generic.List<(double, float)>();
            for (double now = 0; now < seconds; now += frameDt)
            {
                var tick = (int)Math.Floor(now / TickDt);
                var tickTime = tick * TickDt;
                var p = motion.Estimate(now, tick, truth(tickTime), (float)(now - tickTime));
                result.Add((now, p.X));
            }

            return result;
        }

        [Fact]
        public void ConstantVelocity_EstimateIsContinuousAcrossTickBoundaries()
        {
            var samples = Run(1.0 / 144.0, 2.0, At);

            // After the second tick the velocity is known; from then on each frame advances by speed * dt
            // (no step at any tick change).
            for (var i = 1; i < samples.Count; i++)
            {
                if (samples[i].Time < 3 * TickDt)
                {
                    continue;
                }

                var step = samples[i].X - samples[i - 1].X;
                var expected = Speed * (samples[i].Time - samples[i - 1].Time);
                Assert.Equal((float)expected, step, 3);
            }
        }

        [Fact]
        public void ConstantVelocity_EstimateEqualsTruthAtFrameTime()
        {
            var samples = Run(1.0 / 144.0, 2.0, At);
            foreach (var (time, x) in samples)
            {
                if (time < 3 * TickDt)
                {
                    continue;
                }

                Assert.Equal(Speed * time, x, 2);
            }
        }

        [Fact]
        public void FrozenTick_HoldsAtTheClamp()
        {
            var motion = new PlayerMotion();
            motion.Estimate(0.00, 1, new GuidePoint(0, 0, 0), 0f);
            motion.Estimate(0.10, 2, new GuidePoint(1, 0, 0), 0f); // 10 m/s

            var atClamp = motion.Estimate(0.10 + PlayerMotion.MaxExtrapolationSeconds, 2, new GuidePoint(1, 0, 0), PlayerMotion.MaxExtrapolationSeconds);
            var muchLater = motion.Estimate(10.0, 2, new GuidePoint(1, 0, 0), 9.9f);

            Assert.Equal(1f + (10f * PlayerMotion.MaxExtrapolationSeconds), atClamp.X, 3);
            Assert.Equal(atClamp.X, muchLater.X, 3);
        }

        [Fact]
        public void FirstSample_IsThePositionItself()
        {
            var p = new PlayerMotion().Estimate(5.0, 7, new GuidePoint(3, 4, 5), 0.01f);

            Assert.Equal(3f, p.X, 3);
            Assert.Equal(4f, p.Y, 3);
            Assert.Equal(5f, p.Z, 3);
        }

        [Fact]
        public void Teleport_GivesNoVelocityAndNoFlyOff()
        {
            var motion = new PlayerMotion();
            motion.Estimate(0.0, 1, new GuidePoint(0, 0, 0), 0f);
            var p = motion.Estimate(0.03, 2, new GuidePoint(500, 0, 0), 0f);
            var later = motion.Estimate(0.05, 2, new GuidePoint(500, 0, 0), 0.02f);

            Assert.Equal(500f, p.X, 3);
            Assert.Equal(500f, later.X, 3);
        }

        [Fact]
        public void Standing_StaysPut()
        {
            var motion = new PlayerMotion();
            for (var i = 0; i < 20; i++)
            {
                var p = motion.Estimate(i * 0.01, i / 3, new GuidePoint(2, 3, 4), (i % 3) * 0.01f);
                Assert.Equal(2f, p.X, 4);
                Assert.Equal(3f, p.Y, 4);
            }
        }

        [Fact]
        public void HitchedTick_GivesNoVelocity()
        {
            var motion = new PlayerMotion();
            motion.Estimate(0.0, 1, new GuidePoint(0, 0, 0), 0f);
            motion.Estimate(2.0, 2, new GuidePoint(10, 0, 0), 0f); // 2 s gap: unusable interval

            var p = motion.Estimate(2.05, 2, new GuidePoint(10, 0, 0), 0.05f);

            Assert.Equal(10f, p.X, 3);
        }

        [Fact]
        public void Reset_ForgetsVelocity()
        {
            var motion = new PlayerMotion();
            motion.Estimate(0.0, 1, new GuidePoint(0, 0, 0), 0f);
            motion.Estimate(0.1, 2, new GuidePoint(1, 0, 0), 0f);
            motion.Reset();

            var p = motion.Estimate(0.2, 3, new GuidePoint(5, 0, 0), 0.05f);

            Assert.Equal(5f, p.X, 3);
        }
    }
}
