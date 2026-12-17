using System;
using Wisp.Guide;
using Xunit;

namespace Wisp.Tests
{
    // World: X east, Y north, Z up.
    public class GuideMathTests
    {
        private static GuidePoint P(float x, float y, float z = 0f) => new GuidePoint(x, y, z);

        private static float Ground(GuidePoint a, GuidePoint b)
            => (float)Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

        [Fact]
        public void FarTarget_WispLeadsAlongTheLineToIt()
        {
            var player = P(10, 10, 5);
            var wisp = GuideMath.Desired(player, P(10, 110, 5), true, 0f, out var anchored);

            Assert.True(anchored);
            Assert.Equal(10f, wisp.X, 3);
            Assert.Equal(10f + GuideMath.LeadMetres, wisp.Y, 3);
        }

        [Fact]
        public void FarTarget_LeadIsTowardTheTargetNotTheCamera()
        {
            var player = P(0, 0);
            var wisp = GuideMath.Desired(player, P(100, 0), false, 0f, out _);

            Assert.Equal(GuideMath.LeadMetres, wisp.X, 3);
            Assert.Equal(0f, wisp.Y, 3);
        }

        [Fact]
        public void FarTarget_FloatsAtChestHeightAbovePlayer()
        {
            var wisp = GuideMath.Desired(P(0, 0, 40), P(0, 80, 0), true, 0f, out _);

            Assert.Equal(40f + GuideMath.ChestHeight, wisp.Z, 3);
        }

        [Fact]
        public void Bob_MovesOnlyHeightAndStaysWithinAmplitude()
        {
            var still = GuideMath.Desired(P(0, 0), P(0, 80), false, 0f, out _);
            var bobbed = GuideMath.Desired(P(0, 0), P(0, 80), false, (float)(Math.PI / 2.0), out _);

            Assert.Equal(still.X, bobbed.X, 4);
            Assert.Equal(still.Y, bobbed.Y, 4);
            Assert.Equal(GuideMath.BobAmplitude, bobbed.Z - still.Z, 4);
        }

        [Fact]
        public void NearTarget_HoversAtTheTargetAndIsNotAnchoredToThePlayer()
        {
            var wisp = GuideMath.Desired(P(0, 0, 0), P(0, 2, 3), true, 0f, out var anchored);

            Assert.False(anchored);
            Assert.Equal(0f, wisp.X, 3);
            Assert.Equal(2f, wisp.Y, 3);
            Assert.Equal(3f + GuideMath.HoverHeightAboveTarget, wisp.Z, 3);
        }

        [Fact]
        public void NearTarget_WithUnknownHeight_HoversAtChestHeightOfThePlayer()
        {
            var wisp = GuideMath.Desired(P(0, 0, 7), P(0, 2, 999), false, 0f, out _);

            Assert.Equal(7f + GuideMath.ChestHeight, wisp.Z, 3);
        }

        [Fact]
        public void JustOutsideThreeMetres_StillLeads()
        {
            _ = GuideMath.Desired(P(0, 0), P(0, 3.2f), false, 0f, out var anchored);

            Assert.True(anchored);
        }

        [Fact]
        public void LeadNeverOvershootsTheTarget()
        {
            // 3.2 m away with a 1.75 m lead is fine; the wisp stays between player and target.
            var wisp = GuideMath.Desired(P(0, 0), P(0, 3.2f), false, 0f, out _);

            Assert.True(wisp.Y <= 3.2f);
        }

        [Fact]
        public void Follower_FirstStepSnapsToTheDesiredPoint()
        {
            var f = new WispFollower();
            var p = f.Step(0.016f, P(0, 0), P(4, 5, 6), false);

            Assert.Equal(4f, p.X, 4);
            Assert.Equal(5f, p.Y, 4);
            Assert.Equal(6f, p.Z, 4);
        }

        [Fact]
        public void Follower_ConvergesOnAStationaryDesiredPoint()
        {
            var f = new WispFollower();
            _ = f.Step(0.016f, P(0, 0), P(0, 0), false);

            GuidePoint p = default;
            for (var i = 0; i < 300; i++)
            {
                p = f.Step(0.016f, P(0, 0), P(3, 4), false);
            }

            Assert.Equal(3f, p.X, 2);
            Assert.Equal(4f, p.Y, 2);
        }

        [Theory]
        [InlineData(30)]
        [InlineData(60)]
        [InlineData(144)]
        public void Follower_StepResponseIsFramerateIndependent(int fps)
        {
            var f = new WispFollower();
            _ = f.Step(1f / fps, P(0, 0), P(0, 0), false);

            var steps = fps / 2; // half a second
            GuidePoint p = default;
            for (var i = 0; i < steps; i++)
            {
                p = f.Step(1f / fps, P(0, 0), P(10, 0), false);
            }

            var expected = 10f * (1f - (float)Math.Exp(-WispFollower.FollowRate * 0.5f));
            Assert.Equal(expected, p.X, 2);
        }

        [Fact]
        public void Follower_WalkingAtSteadySpeed_StaysOnTheDesiredPointNotBehindIt()
        {
            // The player runs north at 6 m/s; the desired point is always 1.75 m ahead of them. An
            // uncompensated follower would trail by speed / rate (about 0.75 m); this one must not.
            foreach (var fps in new[] { 30, 60, 144 })
            {
                var f = new WispFollower();
                var dt = 1f / fps;
                float py = 0;
                GuidePoint p = default;
                GuidePoint desired = default;
                for (var i = 0; i < fps * 6; i++)
                {
                    py += 6f * dt;
                    desired = P(0, py + GuideMath.LeadMetres);
                    p = f.Step(dt, P(0, py), desired, true);
                }

                Assert.True(Math.Abs(p.Y - desired.Y) < 0.1f, $"fps {fps}: trailing by {desired.Y - p.Y:0.000} m");
            }
        }

        [Fact]
        public void Follower_UncompensatedWhenHovering()
        {
            // Hovering over a target while the player walks past must not push the wisp off it.
            var f = new WispFollower();
            var dt = 1f / 60f;
            float py = 0;
            GuidePoint p = default;
            for (var i = 0; i < 600; i++)
            {
                py += 5f * dt;
                p = f.Step(dt, P(0, py), P(0, 50), false);
            }

            Assert.Equal(50f, p.Y, 1);
        }

        [Fact]
        public void Follower_PlayerTeleport_SnapsInsteadOfGliding()
        {
            var f = new WispFollower();
            _ = f.Step(0.016f, P(0, 0), P(0, 2), true);
            var p = f.Step(0.016f, P(500, 500), P(500, 502), true);

            Assert.Equal(500f, p.X, 3);
            Assert.Equal(502f, p.Y, 3);
        }

        [Fact]
        public void Follower_ZeroOrNegativeDt_DoesNotMove()
        {
            var f = new WispFollower();
            var first = f.Step(0.016f, P(0, 0), P(1, 1), false);
            var again = f.Step(0f, P(0, 0), P(9, 9), false);

            Assert.Equal(first.X, again.X, 5);
            Assert.Equal(first.Y, again.Y, 5);
        }

        [Fact]
        public void Follower_HugeFrameHitch_IsClamped()
        {
            var f = new WispFollower();
            _ = f.Step(0.016f, P(0, 0), P(0, 0), false);
            var p = f.Step(5f, P(0, 0), P(10, 0), false);

            // Clamped to MaxStepSeconds, so it cannot have arrived in one step.
            Assert.True(p.X < 10f);
            Assert.True(p.X > 0f);
        }

        [Fact]
        public void Follower_Reset_SnapsOnTheNextStep()
        {
            var f = new WispFollower();
            _ = f.Step(0.016f, P(0, 0), P(0, 0), false);
            f.Reset();
            var p = f.Step(0.016f, P(0, 0), P(20, 20), false);

            Assert.Equal(20f, p.X, 3);
        }
    }
}
