using Wisp.Guide;
using Xunit;

namespace Wisp.Tests
{
    public class PositionSourceTests
    {
        private static GuidePoint P(float x) => new GuidePoint(x, 0f, 0f);

        [Fact]
        public void MumbleSpace_SwapsYAndZLikeBlishToXnaVector3()
        {
            var p = MumbleSpace.ToWorld(1.0, 2.0, 3.0);
            Assert.Equal(1f, p.X);
            Assert.Equal(3f, p.Y);
            Assert.Equal(2f, p.Z);
        }

        [Fact]
        public void Smoothed_ReturnsBlishPosition()
        {
            var r = new PositionSourceResolver();
            var p = r.Resolve(PositionSource.BlishSmoothed, P(1f), P(9f), 0, 1, 0f);
            Assert.Equal(1f, p.X);
        }

        [Fact]
        public void Raw_ReturnsRawPosition()
        {
            var r = new PositionSourceResolver();
            var p = r.Resolve(PositionSource.GameRaw, P(1f), P(9f), 0, 1, 0f);
            Assert.Equal(9f, p.X);
        }

        [Fact]
        public void Prediction_FirstFrameIsRaw_ThenMovesBetweenTicks()
        {
            var r = new PositionSourceResolver();
            const double dt = 1.0 / 30.0;
            var first = r.Resolve(PositionSource.RawPlusPrediction, P(0f), P(0f), 0, 1, 0f);
            Assert.Equal(0f, first.X);

            // Second tick: 8 m/s east. Right at the tick the estimate is the raw position...
            var atTick = r.Resolve(PositionSource.RawPlusPrediction, P(0f), P((float)(8 * dt)), dt, 2, 0f);
            Assert.Equal((float)(8 * dt), atTick.X, 4);

            // ...and half a tick later (same tick) it has moved on by speed * time, with no step.
            var later = r.Resolve(PositionSource.RawPlusPrediction, P(0f), P((float)(8 * dt)), dt + (dt / 2), 2, (float)(dt / 2));
            Assert.Equal((float)(8 * dt * 1.5), later.X, 3);

            // Next tick lands exactly where the extrapolation was heading: continuous across the boundary.
            var nextTick = r.Resolve(PositionSource.RawPlusPrediction, P(0f), P((float)(8 * dt * 2)), dt * 2, 3, 0f);
            Assert.Equal((float)(8 * dt * 2), nextTick.X, 3);
        }

        [Fact]
        public void Prediction_ZeroesVelocityOnTeleport()
        {
            var r = new PositionSourceResolver();
            const double dt = 1.0 / 30.0;
            r.Resolve(PositionSource.RawPlusPrediction, P(0f), P(0f), 0, 1, 0f);
            r.Resolve(PositionSource.RawPlusPrediction, P(0f), P(0.2f), dt, 2, 0f);
            var jumped = r.Resolve(PositionSource.RawPlusPrediction, P(0f), P(500f), dt * 2, 3, 0f);
            var later = r.Resolve(PositionSource.RawPlusPrediction, P(0f), P(500f), (dt * 2) + 0.1, 3, 0.1f);
            Assert.Equal(500f, jumped.X);
            Assert.Equal(500f, later.X);
        }

        [Fact]
        public void Prediction_CapsExtrapolation()
        {
            var r = new PositionSourceResolver();
            const double dt = 1.0 / 30.0;
            r.Resolve(PositionSource.RawPlusPrediction, P(0f), P(0f), 0, 1, 0f);
            r.Resolve(PositionSource.RawPlusPrediction, P(0f), P(1f), dt, 2, 0f);
            var v = 1f / (float)dt;
            var stalled = r.Resolve(PositionSource.RawPlusPrediction, P(0f), P(1f), dt + 5, 2, 5f);
            Assert.Equal(1f + (v * PlayerMotion.MaxExtrapolationSeconds), stalled.X, 3);
        }

        [Fact]
        public void SwitchingSource_ResetsVelocity()
        {
            var r = new PositionSourceResolver();
            const double dt = 1.0 / 30.0;
            r.Resolve(PositionSource.RawPlusPrediction, P(0f), P(0f), 0, 1, 0f);
            r.Resolve(PositionSource.RawPlusPrediction, P(0f), P(1f), dt, 2, 0f);
            r.Resolve(PositionSource.GameRaw, P(0f), P(1f), dt * 2, 3, 0f);
            var back = r.Resolve(PositionSource.RawPlusPrediction, P(0f), P(1f), dt * 3, 3, 0.05f);
            Assert.Equal(1f, back.X); // no stale velocity carried over
        }

        [Fact]
        public void StepStats_RigidIsZero_WobbleShows()
        {
            var s = new RelativeStepStats();
            for (var i = 0; i < 10; i++)
            {
                s.Observe(i * 0.01, 3f, 4f, 0f);
            }

            Assert.True(s.TryGet(0.1, out var mean, out var max));
            Assert.Equal(0f, mean);
            Assert.Equal(0f, max);

            s.Observe(0.11, 3f, 4.5f, 0f);
            s.TryGet(0.11, out mean, out max);
            Assert.Equal(0.5f, max, 3);
            Assert.True(mean > 0f && mean < max);
        }

        [Fact]
        public void StepStats_WindowExpiresAndBreakSkipsGap()
        {
            var s = new RelativeStepStats();
            s.Observe(0, 0f, 0f, 0f);
            s.Observe(0.01, 1f, 0f, 0f);
            Assert.False(s.TryGet(10, out _, out _));

            s.Reset();
            s.Observe(0, 0f, 0f, 0f);
            s.Break();
            s.Observe(0.01, 100f, 0f, 0f); // not a step: the chain was broken
            Assert.False(s.TryGet(0.01, out _, out _));
        }
    }
}
