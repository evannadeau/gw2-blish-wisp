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
        private const float Basis = 1000f;

        // Steady-state wisp for a camera (yaw radians clockwise from north, pitch radians up) and a target at
        // (tx, ty, tz) seen from the origin, through the same maths the control uses.
        private static (float X, float Y, float Size) Settled(double yaw, double pitch, float tx, float ty, float tz, bool heightKnown = true)
        {
            var fx = (float)(Math.Sin(yaw) * Math.Cos(pitch));
            var fy = (float)(Math.Cos(yaw) * Math.Cos(pitch));
            var fz = (float)Math.Sin(pitch);
            var b = DirectionMath.Compute(0f, 0f, 0f, fx, fy, tx, ty, tz, heightKnown);
            float? v = b.HeightDelta.HasValue ? ScreenWispMath.Elevation(b.GroundMetres, b.HeightDelta) - ScreenWispMath.CameraPitch(fx, fy, fz) : (float?)null;
            var m = new ScreenWispMotion();
            ScreenWispFrame f = default;
            for (var i = 0; i < 5; i++)
            {
                f = m.Update(0.016f, 0f, b.RelativeRadians, v, b.GroundMetres, b.DistanceMetres, b.Arrived, Box, Basis);
            }

            return (f.OffsetX, f.OffsetY, f.SizePx);
        }

        private static (float X, float Y) Pos(float relDegrees, float? vertical = null)
        {
            ScreenWispMath.DesiredOffset(relDegrees * (float)Math.PI / 180f, vertical, Box, out var x, out var y, out _);
            return (x, y);
        }

        [Fact]
        public void CameraPitch_FromForward()
        {
            Assert.Equal(0f, ScreenWispMath.CameraPitch(0f, 1f, 0f), 4);
            Assert.True(ScreenWispMath.CameraPitch(0f, 0.8f, 0.6f) > 0f);
            Assert.True(ScreenWispMath.CameraPitch(0f, 0.8f, -0.6f) < 0f);
        }

        [Fact]
        public void Ahead_IsCentre()
        {
            var p = Pos(0f);
            Assert.Equal(0f, p.X, 3);
            Assert.Equal(0f, p.Y, 3);
        }

        [Fact]
        public void Right_And_Left_AreTheSideEdges()
        {
            var r = Pos(90f);
            var l = Pos(-90f);
            Assert.Equal(Box * 0.5f, r.X, 2);
            Assert.Equal(0f, r.Y, 2);
            Assert.Equal(-Box * 0.5f, l.X, 2);
            Assert.Equal(0f, l.Y, 2);
        }

        [Fact]
        public void Behind_IsBottomEdge()
        {
            foreach (var deg in new[] { 180f, -180f })
            {
                var p = Pos(deg);
                Assert.Equal(0f, p.X, 2);
                Assert.Equal(Box * 0.5f, p.Y, 2);
            }

            // Behind-right sits lower right, never above the centre.
            var br = Pos(135f);
            Assert.True(br.X > 0f && br.Y > 0f);
        }

        [Fact]
        public void Distance_FromCentre_IsMonotonicInOffAxisAngle_ReachingTheEdge()
        {
            var last = -1f;
            for (var deg = 0; deg <= 180; deg += 5)
            {
                var p = Pos(deg);
                var r = (float)Math.Sqrt((p.X * p.X) + (p.Y * p.Y));
                Assert.True(r >= last - 0.001f, "radius fell at " + deg);
                Assert.True(r <= (Box * 0.5f) + 0.001f);
                last = r;
            }

            Assert.Equal(Box * 0.5f, last, 2);
            Assert.True(Pos(30f).X > Box * 0.2f); // a modest turn swings it clearly
        }

        [Fact]
        public void MirrorSymmetry_LeftIsRightMirrored()
        {
            for (var deg = 0; deg <= 180; deg += 15)
            {
                Assert.Equal(-Pos(deg).X, Pos(-deg).X, 3);
                Assert.Equal(Pos(deg).Y, Pos(-deg).Y, 3);
            }
        }

        [Theory]
        [InlineData(-0.5)]
        [InlineData(-0.2)]
        [InlineData(0.0)]
        [InlineData(0.4)]
        public void UnknownHeight_CameraPitch_NeverMovesTheWisp(double pitch)
        {
            // Pitched-down cameras must not bias the dot upward: with no known height there is no vertical term.
            var level = Settled(0.8, 0.0, 30f, 40f, 0f, false);
            var tilted = Settled(0.8, pitch, 30f, 40f, 0f, false);
            Assert.Equal(level.X, tilted.X, 2);
            Assert.Equal(level.Y, tilted.Y, 2);
            Assert.True(Pos(0f, null).Y >= 0f);
        }

        [Fact]
        public void YawRight_MovesWispLeft_TurningAwayFromTarget_MovesItDown()
        {
            Assert.True(Settled(0.3, 0, 0f, 50f, 0f, false).X < Settled(0, 0, 0f, 50f, 0f, false).X - 10f);
            // Target 50 m north: facing south puts it behind, so at the bottom.
            Assert.True(Settled(Math.PI, 0, 0f, 50f, 0f, false).Y > Box * 0.4f);
        }

        [Fact]
        public void TargetToTheRight_IsRight()
            => Assert.True(Settled(0, 0, 50f, 0f, 0f, false).X > Box * 0.4f);

        [Fact]
        public void KnownHeight_NudgesSmallAndSigned()
        {
            var level = Pos(0f, 0f);
            var up = Pos(0f, 0.7f);   // target well above the camera aim
            var down = Pos(0f, -0.7f);
            Assert.True(up.Y < level.Y && down.Y > level.Y);
            Assert.True(Math.Abs(up.Y) <= Box * 0.5f * ScreenWispMath.VerticalNudgeFraction + 0.01f);
            Assert.True(Math.Abs(down.Y) <= Box * 0.5f * ScreenWispMath.VerticalNudgeFraction + 0.01f);
        }

        [Fact]
        public void KnownHeight_AimedStraightAtTarget_SitsCentre()
        {
            var elev = Math.Atan2(20.0, 40.0);
            var s = Settled(0, elev, 0f, 40f, 20f);
            Assert.Equal(0f, s.X, 2);
            Assert.True(Math.Abs(s.Y) < Box * 0.02f, "only the bob remains: " + s.Y);
        }

        [Fact]
        public void KnownHeight_PitchUp_MovesWispDown()
            => Assert.True(Settled(0, 0.3, 0f, 40f, 15f).Y > Settled(0, 0, 0f, 40f, 15f).Y);

        [Fact]
        public void Behind_ShrinksTheWisp()
            => Assert.True(Settled(Math.PI, 0, 0f, 50f, 0f, false).Size < Settled(0, 0, 0f, 50f, 0f, false).Size);

        [Fact]
        public void NeverLeavesTheBox()
        {
            for (var yaw = -3.0; yaw <= 3.0; yaw += 0.5)
            {
                for (var pitch = -1.4; pitch <= 1.4; pitch += 0.35)
                {
                    var s = Settled(yaw, pitch, 30f, 20f, 40f);
                    Assert.True(Math.Sqrt((s.X * s.X) + (s.Y * s.Y)) <= (Box * 0.5f) + (Box * ScreenWispMath.BobAmplitudeFraction) + 0.01f);
                }
            }
        }

        [Fact]
        public void NearerIsBigger_AndClamped()
        {
            Assert.True(ScreenWispMath.SizeFor(10f, Basis) > ScreenWispMath.SizeFor(60f, Basis));
            Assert.Equal(ScreenWispMath.SizeFor(5f, Basis), ScreenWispMath.SizeFor(0f, Basis), 3);
            Assert.Equal(ScreenWispMath.SizeFor(100f, Basis), ScreenWispMath.SizeFor(5000f, Basis), 3);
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
        public void Sizes_ScaleWithScreenHeight()
        {
            Assert.Equal(2f * ScreenWispMath.BoxPx(45, 1080f), ScreenWispMath.BoxPx(45, 2160f), 2);
            Assert.Equal(972f, ScreenWispMath.BoxPx(45, 2160f), 1);
            Assert.Equal(2f * ScreenWispMath.SpriteBasisPx(100, 1080f), ScreenWispMath.SpriteBasisPx(100, 2160f), 2);
            // About 4% of the height at mid distance on a 4K screen: 3.5 to 5 percent bracket.
            var mid = ScreenWispMath.SizeFor(50f, ScreenWispMath.SpriteBasisPx(100, 2160f));
            Assert.InRange(mid, 2160f * 0.03f, 2160f * 0.05f);
        }

        [Fact]
        public void Clamps_BoxAndSmoothing()
        {
            Assert.Equal(ScreenWispMath.MinBoxPct, ScreenWispMath.ClampBoxPct(-5));
            Assert.Equal(ScreenWispMath.MaxBoxPct, ScreenWispMath.ClampBoxPct(99999));
            Assert.Equal(ScreenWispMath.MaxSpritePct, ScreenWispMath.ClampSpritePct(99999));
            Assert.Equal(0, ScreenWispMath.ClampSmoothing(-1));
            Assert.Equal(ScreenWispMath.MaxSmoothingMs, ScreenWispMath.ClampSmoothing(9999));
        }
    }

    public class ScreenWispMotionTests
    {
        private static ScreenWispFrame Step(ScreenWispMotion m, float dt, float h, float smoothMs = 140f)
            => m.Update(dt, smoothMs, h, null, 50f, 50f, false, 200f, 1000f);

        [Fact]
        public void FirstFrame_SnapsToTarget()
        {
            var m = new ScreenWispMotion();
            ScreenWispMath.DesiredOffset(0.3f, null, 200f, out var x, out _, out _);
            Assert.Equal(x, Step(m, 0.016f, 0.3f).OffsetX, 3);
        }

        [Fact]
        public void Step_GlidesNotJumps_AndConverges()
        {
            var m = new ScreenWispMotion();
            Step(m, 0.016f, 0f);
            ScreenWispMath.DesiredOffset(0.5f, null, 200f, out var goal, out _, out _);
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
            ScreenWispMath.DesiredOffset(0.5f, null, 200f, out var goal, out _, out _);
            Assert.Equal(goal, Step(m, 0.016f, 0.5f, 0f).OffsetX, 3);
        }

        [Fact]
        public void Arrived_MovesFromAwayToCentre_AndPulses()
        {
            var m = new ScreenWispMotion();
            var away = m.Update(0.016f, 140f, 1.2f, null, 50f, 50f, false, 200f, 1000f);
            Assert.True(away.OffsetX > 50f);

            ScreenWispFrame f = default;
            var sizes = new System.Collections.Generic.List<float>();
            for (var i = 0; i < 120; i++)
            {
                f = m.Update(0.016f, 140f, 1.2f, null, 1f, 1f, true, 200f, 1000f);
                if (i > 60)
                {
                    sizes.Add(f.SizePx);
                }
            }

            Assert.True(Math.Abs(f.OffsetX) < 1f);
            Assert.True(Math.Abs(f.OffsetY) <= (200f * ScreenWispMath.BobAmplitudeFraction) + 1f);
            Assert.True(sizes.Max() - sizes.Min() > 1f);
        }

        [Fact]
        public void HugeDt_IsClamped()
        {
            var m = new ScreenWispMotion();
            Step(m, 0.016f, 0f);
            ScreenWispMath.DesiredOffset(0.5f, null, 200f, out var goal, out _, out _);
            Assert.True(Step(m, 10f, 0.5f).OffsetX < goal);
        }
    }
}
