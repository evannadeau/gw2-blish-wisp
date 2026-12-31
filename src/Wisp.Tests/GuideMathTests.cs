using System;
using Wisp.Guide;
using Xunit;

namespace Wisp.Tests
{
    // World: X east, Y north, Z up.
    public class GuideMathTests
    {
        private const float Lead = 5f;

        private static GuidePoint P(float x, float y, float z = 0f) => new GuidePoint(x, y, z);

        private static GuidePoint Place(GuidePoint player, GuidePoint target, bool heightKnown = false, bool mounted = false, float bobPhase = 0f)
        {
            var d = new LeadDirection();
            d.Update(player, target, out var dx, out var dy);
            return GuideMath.Position(player, target, heightKnown, mounted, dx, dy, bobPhase, Lead);
        }

        // ---- lead point ----

        [Theory]
        [InlineData(0f, 1f)]
        [InlineData(1f, 0f)]
        [InlineData(0f, -1f)]
        [InlineData(-1f, 0f)]
        [InlineData(0.6f, 0.8f)]
        [InlineData(-0.8f, -0.6f)]
        public void FarTarget_WispIsTheLeadAlongTheBearing_AndHeightMetresUp(float ux, float uy)
        {
            var player = P(100, -50, 20);
            var target = P(100 + (ux * 300), -50 + (uy * 300), 20);
            var p = Place(player, target);

            Assert.Equal(player.X + (ux * Lead), p.X, 3);
            Assert.Equal(player.Y + (uy * Lead), p.Y, 3);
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
            var a = GuideMath.Position(P(0, 0, 0), target, false, false, dx, dy, 0f, Lead);
            var b = GuideMath.Position(P(0, 7.5f, 2f), target, false, false, dx, dy, 0f, Lead);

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

            Assert.Equal(GuideMath.MountedHeightMetres, p.Z, 3);
            Assert.True(GuideMath.MountedHeightMetres > GuideMath.HeightMetres);
            Assert.Equal(GuideMath.HeightMetres, GuideMath.Height(false), 3);
        }

        // ---- 0.26.0: how far ahead ----

        private static float Ahead(double degreesOff, float front = 8f, float back = 3f, bool mounted = false, float lookDown = 0f)
        {
            // The camera looks north; the target is this many degrees off that.
            var a = degreesOff * Math.PI / 180;
            return GuideMath.Ahead(front, back, mounted, (float)Math.Sin(a), (float)Math.Cos(a), P(0, (float)Math.Cos(lookDown), -(float)Math.Sin(lookDown)));
        }

        [Fact]
        public void Ahead_IsFrontWhereTheCameraLooks_BackRightBehind_AndInBetweenAtTheSides()
        {
            Assert.Equal(8f, Ahead(0), 3);
            Assert.Equal(3f, Ahead(180), 3);
            Assert.Equal(3.618f, Ahead(90), 3);
            Assert.Equal(Ahead(45), Ahead(-45), 3);

            // The other way round works too.
            Assert.Equal(3f, Ahead(0, 3f, 10f), 3);
            Assert.Equal(10f, Ahead(180, 3f, 10f), 3);
        }

        // Seen in game: a straight stretch (0.26.1) and a flat crossing behind the player (0.26.2). An ellipse has no straight
        // stretch, and this one bends around the player's back like a circle with the player in the middle.
        [Theory]
        [InlineData(8f, 3f)]
        [InlineData(20f, 1f)]
        [InlineData(5f, 5f)]
        [InlineData(3f, 10f)]
        public void Ahead_TakesTheWispAroundOnAnEllipse(float front, float back)
        {
            double half = (front + back) / 2, middle = (front - back) / 2;
            for (var d = 0; d < 360; d += 5)
            {
                var r = Ahead(d, front, back);
                var a = d * Math.PI / 180;
                double x = r * Math.Sin(a), y = (r * Math.Cos(a)) - middle;
                Assert.Equal(1.0, (x * x / (half * back)) + (y * y / (half * half)), 3);
            }

            foreach (var d in new[] { 170, 175, 185, 190 })
            {
                Assert.InRange(Ahead(d, front, back), back * 0.97f, back * 1.03f);
            }
        }

        [Fact]
        public void Ahead_ChangesSmoothlyAllTheWayRound()
        {
            for (var d = 0.0; d < 360; d += 0.5)
            {
                Assert.True(Math.Abs(Ahead(d + 0.5) - Ahead(d)) < 0.05f, "at " + d);

                // As far apart as the settings go, the oval is a needle: steep, still no jump.
                Assert.True(Math.Abs(Ahead(d + 0.5, 20f, 1f) - Ahead(d, 20f, 1f)) < 0.5f, "20 and 1, at " + d);
            }
        }

        [Fact]
        public void Ahead_TheCamerasTiltDoesNotCount_UntilItLooksNearlyStraightDown()
        {
            Assert.Equal(8f, Ahead(0, lookDown: 1.2f), 3);
            Assert.Equal(Ahead(90), Ahead(0, lookDown: (float)(Math.PI / 2)), 1);
            var before = Ahead(0, lookDown: 1.3f);
            for (var t = 1.3f; t < 1.57f; t += 0.002f)
            {
                var now = Ahead(0, lookDown: t);
                Assert.True(Math.Abs(now - before) < 0.2f, "at " + t);
                before = now;
            }
        }

        [Fact]
        public void Ahead_KeepsToTheRanges_AndIsLongerOnAMount()
        {
            Assert.Equal(GuideMath.MaxFrontMetres, Ahead(0, 500f), 3);
            Assert.Equal(GuideMath.MinBackMetres, Ahead(180, 10f, -4f), 3);
            Assert.Equal(8f * GuideMath.MountedAheadFactor, Ahead(0, mounted: true), 3);
            Assert.Equal(3f * GuideMath.MountedAheadFactor, Ahead(180, mounted: true), 3);
        }

        [Fact]
        public void TrailShare_NeverLetsTheWispFallBehindThePlayer()
        {
            Assert.Equal(1f, GuideMath.TrailShare(5f), 3);
            Assert.Equal(1f, GuideMath.TrailShare(20f), 3);
            for (var ahead = 1f; ahead < 5f; ahead += 0.5f)
            {
                Assert.True(TrailSpring.MaxGroundMetres * GuideMath.TrailShare(ahead) <= ahead + 1e-4f);
            }
        }

        [Fact]
        public void WithinTheHoverDistance_TurningTheCameraLeavesTheWispOnItsSpot()
        {
            foreach (var degrees in new[] { 0, 45, 90, 180 })
            {
                var p = GuideMath.Position(P(0, 0), P(0, 4.5f, 6), true, false, 0f, 1f, 0f, Ahead(degrees, 20f, 1f));
                Assert.Equal(4.5f, p.Y, 3);
                Assert.Equal(6f + GuideMath.HoverHeightAboveTarget, p.Z, 3);

                p = GuideMath.Position(P(0, 0), P(0, 6.5f, 6), true, true, 0f, 1f, 0f, Ahead(degrees, 20f, 1f, true));
                Assert.Equal(6.5f, p.Y, 3);
                Assert.Equal(6f + GuideMath.HoverHeightAboveTarget, p.Z, 3);
            }
        }

        [Fact]
        public void TheLeadNeverGoesPastTheTarget()
        {
            var p = GuideMath.Position(P(0, 0), P(0, 9), false, false, 0f, 1f, 0f, 20f);
            Assert.Equal(9f, p.Y, 3);
            Assert.Equal(GuideMath.HeightMetres, p.Z, 3);
        }

        // The objective stays put and so does the player: only the camera turns, at every distance the hover blend can see.
        [Fact]
        public void TurningTheCamera_NearATarget_NeverMakesTheWispJump()
        {
            for (var away = 1f; away < 26f; away += 1f)
            {
                GuidePoint? prev = null;
                for (var d = 0.0; d <= 360; d += 0.5)
                {
                    var cur = GuideMath.Position(P(0, 0), P(0, away, 30), true, false, 0f, 1f, 0f, Ahead(d, 20f, 1f));
                    if (prev is GuidePoint pv)
                    {
                        var jump = Math.Sqrt(Math.Pow(cur.X - pv.X, 2) + Math.Pow(cur.Y - pv.Y, 2) + Math.Pow(cur.Z - pv.Z, 2));
                        Assert.True(jump < 0.6, $"{away} m away, at {d}: {jump}");
                    }

                    prev = cur;
                }
            }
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
            Assert.Equal(0f, GuideMath.HoverWeight(GuideMath.HoverWithinMetres + GuideMath.HoverBlendMetres + 0.01f, false), 5);
            Assert.Equal(1f, GuideMath.HoverWeight(GuideMath.HoverWithinMetres, false), 5);
            Assert.Equal(1f, GuideMath.HoverWeight(0f, false), 5);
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
                var cur = GuideMath.Position(player, target, heightKnown, mounted, dx, dy, 0f, Lead);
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
            var radius = Lead + 1.5f;
            var d = new LeadDirection();
            GuidePoint? prev = null;
            for (var a = 0f; a < 6.4f; a += 0.002f)
            {
                var player = P(radius * (float)Math.Sin(a), radius * (float)Math.Cos(a), 0);
                d.Update(player, target, out var dx, out var dy);
                var cur = GuideMath.Position(player, target, true, false, dx, dy, 0f, Lead);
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
    }
}
