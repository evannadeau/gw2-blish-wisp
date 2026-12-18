using System;
using System.Linq;
using Wisp.Guide;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class ScreenWispMathTests
    {
        private const float Box = 200f;

        // Steady-state wisp offset for a camera (yaw radians clockwise from north, pitch radians up) and a
        // target at (tx, ty, tz) seen from the origin, through the same maths the control uses.
        private static (float X, float Y, float Size) Settled(double yaw, double pitch, float tx, float ty, float tz, bool heightKnown = true)
        {
            var fx = (float)(Math.Sin(yaw) * Math.Cos(pitch));
            var fy = (float)(Math.Cos(yaw) * Math.Cos(pitch));
            var fz = (float)Math.Sin(pitch);
            var b = DirectionMath.Compute(0f, 0f, 0f, fx, fy, tx, ty, tz, heightKnown);
            var v = ScreenWispMath.Elevation(b.GroundMetres, b.HeightDelta) - ScreenWispMath.CameraPitch(fx, fy, fz);
            var m = new ScreenWispMotion();
            ScreenWispFrame f = default;
            for (var i = 0; i < 5; i++)
            {
                f = m.Update(0.016f, 0f, b.RelativeRadians, v, b.GroundMetres, b.DistanceMetres, b.Arrived, Box);
            }

            return (f.OffsetX, f.OffsetY, f.SizePx);
        }

        [Fact]
        public void CameraPitch_FromForward()
        {
            Assert.Equal(0f, ScreenWispMath.CameraPitch(0f, 1f, 0f), 4);
            Assert.True(ScreenWispMath.CameraPitch(0f, 0.8f, 0.6f) > 0f);
            Assert.True(ScreenWispMath.CameraPitch(0f, 0.8f, -0.6f) < 0f);
        }

        [Fact]
        public void AimedStraightAtTarget_SitsCentre()
        {
            // Target 40 m north, 20 m up (elevation atan(20/40)); camera yawed 0 and pitched to the same elevation.
            var elev = Math.Atan2(20.0, 40.0);
            var s = Settled(0, elev, 0f, 40f, 20f);
            Assert.Equal(0f, s.X, 2);
            Assert.True(Math.Abs(s.Y) < Box * 0.04f, "only the bob remains: " + s.Y); // bob is 3% of the box
        }

        [Fact]
        public void YawRight_MovesWispLeft()
        {
            var ahead = Settled(0, 0, 0f, 50f, 0f).X;
            var yawedRight = Settled(0.3, 0, 0f, 50f, 0f).X;
            Assert.Equal(0f, ahead, 2);
            Assert.True(yawedRight < ahead - 10f);
        }

        [Fact]
        public void PitchUp_MovesWispDown_PitchDown_MovesItUp()
        {
            var level = Settled(0, 0, 0f, 50f, 0f).Y;
            var up = Settled(0, 0.3, 0f, 50f, 0f).Y;
            var down = Settled(0, -0.3, 0f, 50f, 0f).Y;
            Assert.True(up > level + 10f); // screen Y grows downward
            Assert.True(down < level - 10f);
        }

        [Fact]
        public void TargetAbove_SitsHigher_ThanTargetBelow()
        {
            Assert.True(Settled(0, 0, 0f, 40f, 15f).Y < Settled(0, 0, 0f, 40f, -15f).Y);
        }

        [Fact]
        public void TargetToTheRight_IsRight()
            => Assert.True(Settled(0, 0, 50f, 0f, 0f).X > 10f);

        [Fact]
        public void UnknownHeight_PitchStillMovesVertical_YawStillHorizontal()
        {
            Assert.True(Settled(0, 0.3, 0f, 50f, 0f, false).Y > Settled(0, 0, 0f, 50f, 0f, false).Y);
        }

        [Fact]
        public void Clamp_PinsAtBoxEdge_AndShrinks()
        {
            ScreenWispMath.DesiredOffset(0.2f, 0f, Box, out var x0, out _, out var p0);
            Assert.False(p0);
            Assert.True(x0 < Box * 0.5f);

            ScreenWispMath.DesiredOffset(3f, 0f, Box, out var x, out var y, out var pinned);
            Assert.True(pinned);
            Assert.Equal(Box * 0.5f, x, 3);
            ScreenWispMath.DesiredOffset(0f, 2f, Box, out _, out y, out _);
            Assert.Equal(-Box * 0.5f, y, 3);
            ScreenWispMath.DesiredOffset(0f, -2f, Box, out _, out y, out _);
            Assert.Equal(Box * 0.5f, y, 3);

            var inside = Settled(0, 0, 0f, 50f, 0f).Size;
            var pinnedSize = Settled(2.0, 0, 0f, 50f, 0f).Size;
            Assert.True(pinnedSize < inside);
        }

        [Fact]
        public void NeverLeavesTheBox()
        {
            for (var yaw = -3.0; yaw <= 3.0; yaw += 0.5)
            {
                for (var pitch = -1.4; pitch <= 1.4; pitch += 0.35)
                {
                    var s = Settled(yaw, pitch, 30f, 20f, 40f);
                    Assert.True(Math.Abs(s.X) <= Box * 0.5f + 0.01f);
                    Assert.True(Math.Abs(s.Y) <= (Box * 0.5f) + (Box * ScreenWispMath.BobAmplitudeFraction) + 0.01f);
                }
            }
        }

        [Fact]
        public void NearerIsBigger_AndClamped()
        {
            Assert.True(ScreenWispMath.SizeFor(10f, Box) > ScreenWispMath.SizeFor(60f, Box));
            Assert.Equal(ScreenWispMath.SizeFor(5f, Box), ScreenWispMath.SizeFor(0f, Box), 3);
            Assert.Equal(ScreenWispMath.SizeFor(100f, Box), ScreenWispMath.SizeFor(5000f, Box), 3);
        }

        [Fact]
        public void Anchor_IsFixedAndUsesOffsets()
        {
            ScreenWispMath.AnchorCentre(1920f, 1080f, 0f, 0f, out var cx, out var cy);
            Assert.Equal(960f, cx, 3);
            Assert.True(cy < 540f);
            ScreenWispMath.AnchorCentre(1920f, 1080f, 30f, -20f, out var ox, out var oy);
            Assert.Equal(990f, ox, 3);
            Assert.Equal(cy - 20f, oy, 3);
        }

        [Fact]
        public void Clamps_BoxAndSmoothing()
        {
            Assert.Equal(ScreenWispMath.MinBoxPx, ScreenWispMath.ClampBox(-5));
            Assert.Equal(ScreenWispMath.MaxBoxPx, ScreenWispMath.ClampBox(99999));
            Assert.Equal(0, ScreenWispMath.ClampSmoothing(-1));
            Assert.Equal(ScreenWispMath.MaxSmoothingMs, ScreenWispMath.ClampSmoothing(9999));
        }
    }

    public class ScreenWispMotionTests
    {
        private static ScreenWispFrame Step(ScreenWispMotion m, float dt, float h, float smoothMs = 140f)
            => m.Update(dt, smoothMs, h, 0f, 50f, 50f, false, 200f);

        [Fact]
        public void FirstFrame_SnapsToTarget()
        {
            var m = new ScreenWispMotion();
            ScreenWispMath.DesiredOffset(0.3f, 0f, 200f, out var x, out _, out _);
            Assert.Equal(x, Step(m, 0.016f, 0.3f).OffsetX, 3);
        }

        [Fact]
        public void Step_GlidesNotJumps_AndConverges()
        {
            var m = new ScreenWispMotion();
            Step(m, 0.016f, 0f);
            ScreenWispMath.DesiredOffset(0.5f, 0f, 200f, out var goal, out _, out _);
            var first = Step(m, 0.016f, 0.5f).OffsetX;
            Assert.True(first > 0f && first < goal * 0.5f);
            ScreenWispFrame last = default;
            for (var i = 0; i < 120; i++)
            {
                last = Step(m, 0.016f, 0.5f);
            }

            Assert.Equal(goal, last.OffsetX, 1);
        }

        [Fact]
        public void ZeroSmoothing_IsExactBypass()
        {
            var m = new ScreenWispMotion();
            Step(m, 0.016f, 0f, 0f);
            ScreenWispMath.DesiredOffset(0.5f, 0f, 200f, out var goal, out _, out _);
            Assert.Equal(goal, Step(m, 0.016f, 0.5f, 0f).OffsetX, 3);
        }

        [Fact]
        public void Arrived_SettlesToCentreAndPulses()
        {
            var m = new ScreenWispMotion();
            ScreenWispFrame f = default;
            var sizes = new System.Collections.Generic.List<float>();
            for (var i = 0; i < 60; i++)
            {
                f = m.Update(0.016f, 140f, 0.5f, 0.5f, 1f, 1f, true, 200f);
                sizes.Add(f.SizePx);
            }

            Assert.True(Math.Abs(f.OffsetX) < 1f);
            Assert.True(sizes.Max() - sizes.Min() > 1f);
        }

        [Fact]
        public void HugeDt_IsClamped()
        {
            var m = new ScreenWispMotion();
            Step(m, 0.016f, 0f);
            ScreenWispMath.DesiredOffset(0.5f, 0f, 200f, out var goal, out _, out _);
            Assert.True(Step(m, 10f, 0.5f).OffsetX < goal);
        }
    }
}
