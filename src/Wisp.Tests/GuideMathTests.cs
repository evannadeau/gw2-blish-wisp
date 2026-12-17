using System;
using Wisp.Guide;
using Xunit;

namespace Wisp.Tests
{
    // World: X east, Y north, Z up.
    public class GuideMathTests
    {
        private static GuidePoint P(float x, float y, float z = 0f) => new GuidePoint(x, y, z);

        private static GuidePoint Place(GuidePoint player, GuidePoint target, bool heightKnown = false, bool mounted = false, float bobPhase = 0f)
        {
            var d = new LeadDirection();
            d.Update(player, target, out var dx, out var dy);
            return GuideMath.Position(player, target, heightKnown, mounted, dx, dy, bobPhase);
        }

        // ---- lead point ----

        [Theory]
        [InlineData(0f, 1f)]
        [InlineData(1f, 0f)]
        [InlineData(0f, -1f)]
        [InlineData(-1f, 0f)]
        [InlineData(0.6f, 0.8f)]
        [InlineData(-0.8f, -0.6f)]
        public void FarTarget_WispIsAheadMetresAlongTheBearing_AndHeightMetresUp(float ux, float uy)
        {
            var player = P(100, -50, 20);
            var target = P(100 + (ux * 300), -50 + (uy * 300), 20);
            var p = Place(player, target);

            Assert.Equal(player.X + (ux * GuideMath.AheadMetres), p.X, 3);
            Assert.Equal(player.Y + (uy * GuideMath.AheadMetres), p.Y, 3);
            Assert.Equal(player.Z + GuideMath.HeightMetres, p.Z, 3);
        }

        [Fact]
        public void FarTarget_TargetHeightDoesNotTiltTheLeadPoint()
        {
            var player = P(0, 0, 0);
            var low = Place(player, P(0, 200, -50), true);
            var high = Place(player, P(0, 200, 80), true);

            Assert.Equal(low.Z, high.Z, 3);
        }

        [Fact]
        public void LeadPoint_IsPurelyPlayerPlusOffset_SoItMovesRigidlyWithThePlayer()
        {
            var target = P(0, 500, 0);
            var d = new LeadDirection();
            d.Update(P(0, 0, 0), target, out var dx, out var dy);
            var a = GuideMath.Position(P(0, 0, 0), target, false, false, dx, dy, 0f);
            var b = GuideMath.Position(P(0, 7.5f, 2f), target, false, false, dx, dy, 0f);

            Assert.Equal(0f, b.X - a.X, 4);
            Assert.Equal(7.5f, b.Y - a.Y, 4);
            Assert.Equal(2f, b.Z - a.Z, 4);
        }

        // ---- mounts ----

        [Fact]
        public void Mounted_UsesTheMountConstants()
        {
            var player = P(0, 0, 0);
            var p = Place(player, P(0, 300, 0), false, true);

            Assert.Equal(GuideMath.MountedAheadMetres, p.Y, 3);
            Assert.Equal(GuideMath.MountedHeightMetres, p.Z, 3);
            Assert.True(GuideMath.MountedAheadMetres > GuideMath.AheadMetres);
            Assert.True(GuideMath.MountedHeightMetres > GuideMath.HeightMetres);
            Assert.Equal(GuideMath.AheadMetres, GuideMath.Ahead(false), 3);
            Assert.Equal(GuideMath.HeightMetres, GuideMath.Height(false), 3);
        }

        // ---- hover blend ----

        [Fact]
        public void WithinAhead_HoversOverTheTarget_AtKnownHeight()
        {
            var target = P(3, 2, 10);
            var p = Place(P(0, 0, 0), target, true);

            Assert.Equal(target.X, p.X, 3);
            Assert.Equal(target.Y, p.Y, 3);
            Assert.Equal(10f + GuideMath.HoverHeightAboveTarget, p.Z, 3);
        }

        [Fact]
        public void WithinAhead_UnknownHeight_HoversFourMetresAbovePlayer()
        {
            var p = Place(P(0, 0, 7), P(0, 2, 0), false);

            Assert.Equal(7f + GuideMath.HoverHeightUnknownTarget, p.Z, 3);
        }

        [Fact]
        public void BeyondTheBlendBand_NoHoverInfluence()
        {
            Assert.Equal(0f, GuideMath.HoverWeight(GuideMath.AheadMetres + GuideMath.HoverBlendMetres + 0.01f, GuideMath.AheadMetres), 5);
            Assert.Equal(1f, GuideMath.HoverWeight(GuideMath.AheadMetres, GuideMath.AheadMetres), 5);
            Assert.Equal(1f, GuideMath.HoverWeight(0f, GuideMath.AheadMetres), 5);
        }

        [Theory]
        [InlineData(false, true)]
        [InlineData(false, false)]
        [InlineData(true, true)]
        public void WalkingTowardATarget_WispPathIsContinuous_NoJumpLargerThanThePlayerStep(bool mounted, bool heightKnown)
        {
            var target = P(0, 60, 6);
            const float step = 0.05f;
            var prev = Place(P(0, 0, 0), target, heightKnown, mounted);
            var worst = 0f;
            var d = new LeadDirection();
            for (var y = step; y < 62f; y += step)
            {
                var player = P(0, y, 0);
                d.Update(player, target, out var dx, out var dy);
                var cur = GuideMath.Position(player, target, heightKnown, mounted, dx, dy, 0f);
                var jump = (float)Math.Sqrt(Math.Pow(cur.X - prev.X, 2) + Math.Pow(cur.Y - prev.Y, 2) + Math.Pow(cur.Z - prev.Z, 2));
                worst = Math.Max(worst, jump);
                prev = cur;
            }

            // The wisp may move faster than the player while it settles onto the hover point (the blend
            // spans 3 m of walking and a few metres of lift), but never by a jump: a small multiple of the step.
            Assert.True(worst < step * 4f, "worst jump " + worst);
        }

        [Fact]
        public void CirclingAtTheEdgeOfTheBand_WispPathIsContinuous()
        {
            var target = P(0, 0, 0);
            var radius = GuideMath.AheadMetres + 1.5f;
            var d = new LeadDirection();
            GuidePoint? prev = null;
            for (var a = 0f; a < 6.4f; a += 0.002f)
            {
                var player = P(radius * (float)Math.Sin(a), radius * (float)Math.Cos(a), 0);
                d.Update(player, target, out var dx, out var dy);
                var cur = GuideMath.Position(player, target, true, false, dx, dy, 0f);
                if (prev is GuidePoint pv)
                {
                    var jump = (float)Math.Sqrt(Math.Pow(cur.X - pv.X, 2) + Math.Pow(cur.Y - pv.Y, 2) + Math.Pow(cur.Z - pv.Z, 2));
                    Assert.True(jump < 0.2f, "jump " + jump);
                }

                prev = cur;
            }
        }

        // ---- singularity guard ----

        [Fact]
        public void Direction_HoldsTheLastBearing_WithinHalfAMetreOfTheTarget()
        {
            var d = new LeadDirection();
            var target = P(10, 0, 0);
            d.Update(P(0, 0, 0), target, out var x0, out var y0);
            Assert.Equal(1f, x0, 4);

            d.Update(P(9.8f, 0.3f, 0), target, out var x1, out var y1);
            Assert.Equal(1f, x1, 4);
            Assert.Equal(0f, y1, 4);

            d.Update(P(10f, 0f, 0), target, out var x2, out var y2); // exactly on it
            Assert.Equal(1f, x2, 4);
            Assert.Equal(0f, y2, 4);
        }

        [Fact]
        public void Direction_UpdatesAgainOnceBeyondTheGuard()
        {
            var d = new LeadDirection();
            var target = P(0, 0, 0);
            d.Update(P(-10, 0, 0), target, out _, out _);
            d.Update(P(0.1f, 0f, 0), target, out _, out _);
            d.Update(P(0f, -2f, 0), target, out var x, out var y);

            Assert.Equal(0f, x, 4);
            Assert.Equal(1f, y, 4);
        }

        [Fact]
        public void Direction_DefaultsNorth_WhenNeverSeenABearing()
        {
            var d = new LeadDirection();
            d.Update(P(1, 1, 0), P(1, 1, 0), out var x, out var y);

            Assert.Equal(0f, x, 4);
            Assert.Equal(1f, y, 4);
        }

        [Fact]
        public void Direction_IsAUnitVector()
        {
            var d = new LeadDirection();
            d.Update(P(3, 4, 0), P(-20, 90, 0), out var x, out var y);

            Assert.Equal(1f, (x * x) + (y * y), 4);
        }

        // ---- bob and size ----

        [Fact]
        public void Bob_IsTheSameAsBefore_AmplitudeAndZeroAtPhaseZero()
        {
            Assert.Equal(0f, GuideMath.Bob(0f), 5);
            Assert.Equal(0.08f, GuideMath.Bob((float)(Math.PI / 2.0)), 5);
            Assert.Equal(-0.08f, GuideMath.Bob((float)(3.0 * Math.PI / 2.0)), 5);
        }

        [Fact]
        public void Bob_IsAddedVertically_InBothLeadAndHover()
        {
            var phase = (float)(Math.PI / 2.0);
            var far = Place(P(0, 0, 0), P(0, 300, 0), false, false, phase);
            var near = Place(P(0, 0, 0), P(0, 1, 0), true, false, phase);

            Assert.Equal(GuideMath.HeightMetres + 0.08f, far.Z, 4);
            Assert.Equal(GuideMath.HoverHeightAboveTarget + 0.08f, near.Z, 4);
        }

        [Fact]
        public void QuadSize_GrowsWithDistance_ButIsClamped()
        {
            Assert.Equal(GuideMath.BaseHalfSize, GuideMath.QuadHalfSize(1.75f), 4);
            Assert.True(GuideMath.QuadHalfSize(5f) > GuideMath.BaseHalfSize);
            Assert.True(GuideMath.QuadHalfSize(5f) < GuideMath.QuadHalfSize(8f));
            Assert.Equal(GuideMath.BaseHalfSize * GuideMath.MaxQuadScale, GuideMath.QuadHalfSize(500f), 4);
        }

        [Fact]
        public void LogGate_PassesFirstThenAtMostOncePerInterval()
        {
            var g = new LogGate(30.0);
            var passes = 0;
            for (var t = 0.0; t < 100.0; t += 0.016)
            {
                if (g.TryPass(t))
                {
                    passes++;
                }
            }

            Assert.Equal(4, passes); // 0, 30, 60, 90
        }

        // ---- tick stats ----

        [Fact]
        public void TickStats_ReportMinMeanMaxOverTheWindow()
        {
            var s = new TickIntervalStats();
            var t = 0.0;
            s.Observe(t, 1);
            foreach (var gap in new[] { 0.016, 0.033, 0.016, 0.017 })
            {
                t += gap;
                s.Observe(t, (int)(t * 1000));
            }

            Assert.True(s.TryGet(t, out var min, out var mean, out var max));
            Assert.Equal(16f, min, 0);
            Assert.Equal(33f, max, 0);
            Assert.Equal(20.5f, mean, 0);
        }

        [Fact]
        public void TickStats_IgnoreFramesWithoutANewTick_AndDropOldSamples()
        {
            var s = new TickIntervalStats();
            s.Observe(0.0, 1);
            s.Observe(0.008, 1);
            s.Observe(0.016, 2);
            Assert.Equal(1, s.Samples);

            Assert.False(s.TryGet(100.0, out _, out _, out _));
        }
    }

    internal static class PointExtensions
    {
        public static GuidePoint Shift(this GuidePoint p, float dx, float dy) => new GuidePoint(p.X + dx, p.Y + dy, p.Z);
    }
}
