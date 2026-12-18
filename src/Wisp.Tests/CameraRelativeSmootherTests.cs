using System;
using Wisp.Guide;
using Xunit;

namespace Wisp.Tests
{
    public class CameraRelativeSmootherTests
    {
        private static readonly GuidePoint Cam0 = new GuidePoint(0, -10, 5);
        private static readonly GuidePoint Zero = new GuidePoint(0, 0, 0);

        [Fact]
        public void Alpha_MatchesFormula()
        {
            Assert.Equal(1f - (float)Math.Exp(-0.016f / 0.035f), CameraRelativeSmoother.Alpha(0.016f, 0.035f), 5);
            Assert.Equal(0f, CameraRelativeSmoother.Alpha(0f, 0.035f));
        }

        [Fact]
        public void Alpha_TauZeroIsPassthrough() => Assert.Equal(1f, CameraRelativeSmoother.Alpha(0.016f, 0f));

        [Theory]
        [InlineData(30)]
        [InlineData(60)]
        [InlineData(144)]
        public void StepResponse_IsFrameRateIndependent(int fps)
        {
            var s = new CameraRelativeSmoother();
            var dt = 1f / fps;
            s.Apply(dt, 0.05f, new GuidePoint(0, 0, 0), Zero, Zero);
            GuidePoint o = default;
            var frames = (int)Math.Round(0.1f * fps);
            for (var i = 0; i < frames; i++)
            {
                o = s.Apply(dt, 0.05f, new GuidePoint(1, 0, 0), Zero, Zero);
            }

            // About 100 ms with tau 50 ms: 1 - exp(-elapsed / tau), whole frames only (144 fps = 14 frames).
            Assert.Equal(1f - (float)Math.Exp(-(frames * dt) / 0.05f), o.X, 4);
            Assert.InRange(o.X, 0.84f, 0.88f); // the same response at every frame rate
        }

        [Fact]
        public void TauZero_IsExactPassthrough()
        {
            var s = new CameraRelativeSmoother();
            for (var i = 0; i < 5; i++)
            {
                var w = new GuidePoint(i, i * 2, 3);
                var o = s.Apply(0.016f, 0f, w, new GuidePoint(i * 0.5f, 0, 0), Zero);
                Assert.Equal(w.X, o.X);
                Assert.Equal(w.Y, o.Y);
                Assert.Equal(w.Z, o.Z);
            }
        }

        [Fact]
        public void FirstFrame_Snaps()
        {
            var s = new CameraRelativeSmoother();
            var o = s.Apply(0.016f, 0.1f, new GuidePoint(5, 6, 7), Cam0, Zero);
            Assert.Equal(5f, o.X);
            Assert.Equal(7f, o.Z);
        }

        [Fact]
        public void Reset_Snaps()
        {
            var s = new CameraRelativeSmoother();
            s.Apply(0.016f, 0.1f, Zero, Zero, Zero);
            s.Apply(0.016f, 0.1f, Zero, Zero, Zero);
            s.Reset();
            var o = s.Apply(0.016f, 0.1f, new GuidePoint(2, 0, 0), Zero, Zero);
            Assert.Equal(2f, o.X);
        }

        [Fact]
        public void Teleport_Snaps()
        {
            var s = new CameraRelativeSmoother();
            s.Apply(0.016f, 0.1f, Zero, Zero, Zero);
            // Player (and wisp) jump 20 m, camera does not follow this frame.
            var o = s.Apply(0.016f, 0.1f, new GuidePoint(20, 0, 0), Zero, new GuidePoint(20, 0, 0));
            Assert.Equal(20f, o.X);
        }

        [Fact]
        public void SmallPlayerMove_DoesNotSnap()
        {
            var s = new CameraRelativeSmoother();
            s.Apply(0.016f, 0.1f, Zero, Zero, Zero);
            var o = s.Apply(0.016f, 0.1f, new GuidePoint(1, 0, 0), Zero, new GuidePoint(1, 0, 0));
            Assert.InRange(o.X, 0.01f, 0.5f);
        }

        [Fact]
        public void CameraStep_IsPhaseLocked()
        {
            var s = new CameraRelativeSmoother();
            var player = new GuidePoint(0, 0, 0);
            var offset = new GuidePoint(0, 5, 3);
            var cam = new GuidePoint(0, -8, 4);
            for (var i = 0; i < 20; i++)
            {
                s.Apply(0.016f, 0.05f, new GuidePoint(player.X + offset.X, player.Y + offset.Y, player.Z + offset.Z), cam, player);
            }

            // Mumble tick: camera and player step by D together, wisp (player + offset) steps with the player.
            for (var i = 0; i < 40; i++)
            {
                var d = 0.4f * (i + 1);
                var p = new GuidePoint(0, d, 0);
                var c = new GuidePoint(0, -8 + d, 4);
                var o = s.Apply(0.016f, 0.05f, new GuidePoint(p.X + offset.X, p.Y + offset.Y, p.Z + offset.Z), c, p);
                Assert.Equal(offset.X, o.X - p.X, 4);
                Assert.Equal(offset.Y, o.Y - p.Y, 4);
                Assert.Equal(offset.Z, o.Z - p.Z, 4);
            }
        }

        [Fact]
        public void LargeLag_IsClamped()
        {
            var s = new CameraRelativeSmoother();
            s.Apply(0.016f, 5f, Zero, Zero, Zero);
            // Wisp world jumps 10 m but the player did not (so no teleport snap): lag must stay <= 3 m.
            var o = s.Apply(0.016f, 5f, new GuidePoint(10, 0, 0), Zero, Zero);
            Assert.InRange(o.X, 10f - CameraRelativeSmoother.MaxLagMetres - 0.001f, 10f);
            Assert.True(10f - o.X <= CameraRelativeSmoother.MaxLagMetres + 0.001f);
        }

        [Fact]
        public void ConstantVelocity_SteadyLagIsVTimesTau()
        {
            var s = new CameraRelativeSmoother();
            const float v = 5f; // m/s, wisp moves relative to the camera
            const float tau = 0.05f;
            const float dt = 1f / 144f;
            GuidePoint o = default;
            float x = 0;
            s.Apply(dt, tau, Zero, Zero, Zero);
            for (var i = 0; i < 400; i++)
            {
                x += v * dt;
                o = s.Apply(dt, tau, new GuidePoint(x, 0, 0), Zero, Zero);
            }

            Assert.InRange(x - o.X, (v * tau) - (v * dt), v * tau); // discrete filter trails by v * (tau - dt / 2)
        }

        [Fact]
        public void LongFrame_IsClampedTo100ms()
        {
            var a = new CameraRelativeSmoother();
            var b = new CameraRelativeSmoother();
            a.Apply(0.016f, 0.05f, Zero, Zero, Zero);
            b.Apply(0.016f, 0.05f, Zero, Zero, Zero);
            var oa = a.Apply(5f, 0.05f, new GuidePoint(1, 0, 0), Zero, Zero);
            var ob = b.Apply(0.1f, 0.05f, new GuidePoint(1, 0, 0), Zero, Zero);
            Assert.Equal(ob.X, oa.X, 5);
        }
    }
}
