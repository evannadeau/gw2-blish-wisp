using System;
using Wisp.Guide;
using Xunit;

namespace Wisp.Tests
{
    // World: X east, Y north, Z up.
    public class GuideMathTests
    {
        private static GuidePoint P(float x, float y, float z = 0f) => new GuidePoint(x, y, z);

        private static float Ground(GuidePoint a, GuidePoint b) => GuideMath.GroundDistance(a, b);

        // ---- anchor selection ----

        [Fact]
        public void FarTarget_AnchorIsHopMetresAlongTheBearing()
        {
            var a = GuideMath.ChooseAnchor(P(10, 10, 5), P(10, 210, 5), false, out var final);

            Assert.False(final);
            Assert.Equal(10f, a.X, 3);
            Assert.Equal(10f + GuideMath.HopMetres, a.Y, 3);
        }

        [Fact]
        public void FarTarget_AnchorWithinTheClampAndOnTheLine()
        {
            var player = P(-30, 12, 3);
            var target = P(170, 140, 3);
            var a = GuideMath.ChooseAnchor(player, target, false, out _);

            Assert.Equal(GuideMath.HopMetres, Ground(player, a), 3);
            // Collinear with player->target: same direction.
            var cross = ((a.X - player.X) * (target.Y - player.Y)) - ((a.Y - player.Y) * (target.X - player.X));
            Assert.Equal(0f, cross, 1);
        }

        [Theory]
        [InlineData(39.9f)]
        [InlineData(20f)]
        [InlineData(3f)]
        [InlineData(0f)]
        public void TargetWithinHop_AnchorIsTheHoverOverTheTarget_NeverOvershoots(float distance)
        {
            var target = P(0, distance, 0);
            var a = GuideMath.ChooseAnchor(P(0, 0, 0), target, true, out var final);

            Assert.True(final);
            Assert.Equal(target.X, a.X, 3);
            Assert.Equal(target.Y, a.Y, 3);
            Assert.Equal(target.Z + GuideMath.HoverHeightAboveTarget, a.Z, 3);
        }

        [Fact]
        public void NeverBeyondTheTarget_AtAnyDistance()
        {
            for (var d = 1f; d < 300f; d += 7.3f)
            {
                var player = P(5, -3, 0);
                var target = P(5 + (d * 0.6f), -3 + (d * 0.8f), 0);
                var a = GuideMath.ChooseAnchor(player, target, false, out _);

                Assert.True(Ground(player, a) <= Ground(player, target) + 1e-3f);
                Assert.True(Ground(player, a) <= GuideMath.HopMetres + 1e-3f);
            }
        }

        [Fact]
        public void FarAnchor_SitsAboveTheHeadOfATallCharacterOrMount()
        {
            var a = GuideMath.ChooseAnchor(P(0, 0, 40), P(0, 200, 40), false, out _);

            Assert.Equal(40f + GuideMath.AnchorHeight, a.Z, 3);
        }

        [Fact]
        public void FarAnchor_HeightTiltsTowardAHigherTarget_ButIsClamped()
        {
            var level = GuideMath.ChooseAnchor(P(0, 0, 0), P(0, 80, 0), true, out _);
            var up = GuideMath.ChooseAnchor(P(0, 0, 0), P(0, 80, 20), true, out _);
            var wayUp = GuideMath.ChooseAnchor(P(0, 0, 0), P(0, 80, 500), true, out _);

            Assert.Equal(GuideMath.AnchorHeight, level.Z, 3);
            Assert.Equal(GuideMath.AnchorHeight + 10f, up.Z, 3); // half way there, half the 20 m
            Assert.Equal(GuideMath.AnchorHeight + GuideMath.MaxHeightBias, wayUp.Z, 3);
        }

        [Fact]
        public void UnknownHeight_IgnoresTheTargetZ()
        {
            var a = GuideMath.ChooseAnchor(P(0, 0, 0), P(0, 80, 500), false, out _);

            Assert.Equal(GuideMath.AnchorHeight, a.Z, 3);
        }

        // ---- hop decision ----

        private static HopReason Decide(GuidePoint player, GuidePoint target, GuidePoint anchor, bool final, GuidePoint? anchoredTarget = null, bool known = false)
            => GuideMath.DecideHop(player, anchor, final, anchoredTarget ?? target, known, target, known);

        [Fact]
        public void NoHop_WhenStationaryFarFromTheAnchor()
        {
            var target = P(0, 300, 0);
            var anchor = P(0, 40, 4);

            Assert.Equal(HopReason.None, Decide(P(0, 0, 0), target, anchor, false));
        }

        [Theory]
        [InlineData(10f)]
        [InlineData(6f)]
        [InlineData(0.5f)]
        public void Hops_WhenThePlayerIsWithinTenMetresOfTheAnchor(float gap)
        {
            var target = P(0, 300, 0);
            var anchor = P(0, 40, 4);

            Assert.Equal(HopReason.Proximity, Decide(P(0, 40 - gap, 0), target, anchor, false));
        }

        [Fact]
        public void NoHop_JustBeyondTheTriggerDistance()
        {
            Assert.Equal(HopReason.None, Decide(P(0, 40 - 10.5f, 0), P(0, 300, 0), P(0, 40, 4), false));
        }

        [Fact]
        public void FinalAnchor_DoesNotHopOnProximity()
        {
            var target = P(0, 20, 0);
            var anchor = P(0, 20, 1.2f);

            Assert.Equal(HopReason.None, Decide(P(0, 15, 0), target, anchor, true));
            Assert.Equal(HopReason.None, Decide(P(0, 20, 0), target, anchor, true));
        }

        [Fact]
        public void Hops_WhenTheTargetSwitches()
        {
            var r = GuideMath.DecideHop(P(0, 0, 0), P(0, 40, 4), false, P(0, 300, 0), false, P(200, 0, 0), false);

            Assert.Equal(HopReason.TargetChanged, r);
        }

        [Fact]
        public void NoHop_ForATargetThatMovedLessThanAMetre()
        {
            var r = GuideMath.DecideHop(P(0, 0, 0), P(0, 40, 4), false, P(0, 300, 0), false, P(0.5f, 300.4f, 0), false);

            Assert.Equal(HopReason.None, r);
        }

        [Fact]
        public void Hops_WhenTheBearingDrifts_PastSixtyDegrees()
        {
            var anchor = P(0, 40, 4);            // chosen when the target was due north
            var target = P(0, 300, 0);
            // Player has moved so the anchor is now 90 degrees off the bearing.
            Assert.Equal(HopReason.Bearing, Decide(P(0, 40, 0).Shift(-30, 0), target, anchor, false));
        }

        [Fact]
        public void NoHop_ForAModerateBearingDrift()
        {
            var anchor = P(0, 40, 4);
            var target = P(0, 300, 0);
            // Player at x=-20, y=0: anchor is ~63 deg east of north of the player; target ~4.4 deg. Drift ~58.
            var player = P(-20, 10, 0);
            var drift = Math.Acos(((20 * 20) + (30 * 290f)) / (Math.Sqrt((20 * 20) + (30 * 30)) * Math.Sqrt((20 * 20) + (290 * 290))));
            Assert.True(drift < GuideMath.MaxBearingDriftRadians);
            Assert.Equal(HopReason.None, Decide(player, target, anchor, false));
        }

        [Fact]
        public void Hops_WhenThePlayerWalksAwayFromTheAnchor()
        {
            var anchor = P(0, 40, 4);
            var target = P(0, 300, 0);

            Assert.Equal(HopReason.TooFar, Decide(P(0, -25, 0), target, anchor, false));
        }

        [Fact]
        public void Hops_WhenThePlayerClimbsFarAboveTheAnchor()
        {
            Assert.Equal(HopReason.Vertical, Decide(P(0, 0, 60), P(0, 300, 0), P(0, 40, 4), false));
        }

        // ---- the anchor over time ----

        [Theory]
        [InlineData(12f)]
        [InlineData(5f)]
        [InlineData(-5f)]
        [InlineData(30f)]
        [InlineData(-20f)]
        [InlineData(500f)]
        [InlineData(-500f)]
        public void StillPlayer_AnyTargetHeight_HopsAtMostOnceIn200Frames(float targetZ)
        {
            var a = new WispAnchor();
            var target = P(0, 45, targetZ);
            for (var i = 0; i < 200; i++)
            {
                a.Step(0.016f, P(0, 0, 0), target, true);
            }

            Assert.True(a.HopCount <= 1, "hops: " + a.HopCount);
        }

        [Fact]
        public void FreshlyChosenAnchor_NeverTripsTheVerticalTrigger()
        {
            foreach (var z in new[] { -500f, -20f, 0f, 12f, 500f })
            {
                var player = P(0, 0, 0);
                var target = P(0, 45, z);
                var anchor = GuideMath.ChooseAnchor(player, target, true, out var final);
                Assert.NotEqual(HopReason.Vertical, GuideMath.DecideHop(player, anchor, final, target, true, target, true));
            }
        }

        [Fact]
        public void NoTwoProximityStyleHops_WithinTheMinimumInterval()
        {
            var a = new WispAnchor();
            var target = P(0, 400, 0);
            var last = 0;
            var lastFrame = -1000;
            var y = 0f;
            for (var i = 0; i < 2000; i++)
            {
                y += 0.4f; // running fast
                a.Step(0.016f, P(0, y, 0), target, false);
                if (a.HopCount != last)
                {
                    Assert.True((i - lastFrame) * 0.016f >= WispAnchor.MinHopIntervalSeconds - 0.02f || last == 0);
                    last = a.HopCount;
                    lastFrame = i;
                }
            }
        }

        [Fact]
        public void Anchor_IsIdenticalFrameToFrame_WhileNotHopping()
        {
            var a = new WispAnchor();
            var target = P(0, 400, 0);
            var first = a.Step(0.016f, P(0, 0, 0), target, false);
            var y = 0f;
            for (var i = 0; i < 200; i++)
            {
                y += 0.1f; // walking north, still far from the anchor at y = 40
                var p = a.Step(0.016f, P(0, y, 0), target, false);
                Assert.Equal(first.X, p.X);
                Assert.Equal(first.Y, p.Y);
                Assert.Equal(first.Z, p.Z);
            }

            Assert.Equal(1, a.HopCount);
        }

        [Fact]
        public void FirstStep_PlacesTheWispAtItsAnchorAtOnce()
        {
            var a = new WispAnchor();
            var p = a.Step(0.016f, P(0, 0, 0), P(0, 400, 0), false);

            Assert.Equal(GuideMath.HopMetres, p.Y, 3);
            Assert.False(a.IsHopping);
        }

        // Walks north in 1 m steps (no teleport) until y, returning the player's position.
        private static GuidePoint WalkTo(WispAnchor a, float y, GuidePoint target, float dt = 0.016f)
        {
            var p = P(0, 0, 0);
            for (var i = 0; i < 6; i++)
            {
                a.Step(0.25f, p, target, false); // stand a while first: past the minimum hop interval
            }

            for (var cy = 1f; cy <= y; cy += 1f)
            {
                p = P(0, cy, 0);
                a.Step(dt, p, target, false);
            }

            return p;
        }

        [Fact]
        public void Hop_IsContinuousAndMonotonic_AndLandsOnTheNewAnchor()
        {
            var a = new WispAnchor();
            var target = P(0, 400, 0);
            a.Step(0.016f, P(0, 0, 0), target, false);
            var oldAnchor = a.Anchor;

            // Player reaches 8 m from the anchor: it hops.
            var player = WalkTo(a, 30f, target);
            var prev = a.Position;
            Assert.True(a.IsHopping);
            Assert.Equal(2, a.HopCount);
            Assert.Equal(HopReason.Proximity, a.LastReason);
            var newAnchor = a.Anchor;
            Assert.Equal(70f, newAnchor.Y, 2);

            var maxStep = 0f;
            for (var i = 0; i < 60 && a.IsHopping; i++)
            {
                var p = a.Step(0.016f, player, target, false);
                Assert.True(p.Y >= prev.Y - 1e-4f);
                maxStep = Math.Max(maxStep, p.Y - prev.Y);
                prev = p;
            }

            Assert.False(a.IsHopping);
            Assert.Equal(newAnchor.Y, a.Position.Y, 3);
            // Eased: no frame jumps the whole 40 m, and the first frame barely moves (soft start).
            Assert.True(maxStep < 0.2f * (newAnchor.Y - oldAnchor.Y));
        }

        [Fact]
        public void Hop_TakesTheSameTimeAtAnyFrameRate()
        {
            Assert.InRange(TimeToLand(0.004f), WispAnchor.HopSeconds - 0.01f, WispAnchor.HopSeconds + 0.01f);
            Assert.InRange(TimeToLand(0.033f), WispAnchor.HopSeconds - 0.04f, WispAnchor.HopSeconds + 0.04f);
        }

        private static float TimeToLand(float dt)
        {
            var a = new WispAnchor();
            var target = P(0, 400, 0);
            a.Step(dt, P(0, 0, 0), target, false);
            var player = WalkTo(a, 30f, target, dt);
            var t = dt; // the step that started the hop already advanced it
            while (a.IsHopping && t < 2f)
            {
                a.Step(dt, player, target, false);
                t += dt;
            }

            return t;
        }

        [Fact]
        public void Hop_InterruptedMidFlight_StartsFromWhereTheWispIs()
        {
            var a = new WispAnchor();
            var target = P(0, 400, 0);
            a.Step(0.016f, P(0, 0, 0), target, false);
            WalkTo(a, 30f, target);
            var mid = a.Step(0.1f, P(0, 30, 0), target, false);
            Assert.True(a.IsHopping);

            // Target switches mid-hop: next position is near mid, not snapped to either anchor.
            var next = a.Step(0.001f, P(0, 30, 0), P(400, 32, 0), false);
            Assert.True(Math.Abs(next.Y - mid.Y) < 1f);
            Assert.True(Math.Abs(next.X - mid.X) < 1f);
        }

        [Fact]
        public void Teleport_SnapsAtOnce()
        {
            var a = new WispAnchor();
            var target = P(0, 400, 0);
            a.Step(0.016f, P(0, 0, 0), target, false);
            var p = a.Step(0.016f, P(1000, 1000, 0), P(1000, 1400, 0), false);

            Assert.False(a.IsHopping);
            Assert.Equal(HopReason.Teleport, a.LastReason);
            Assert.Equal(1040f, p.Y, 2);
        }

        [Fact]
        public void Reset_PlacesTheWispAtItsAnchorOnTheNextStep()
        {
            var a = new WispAnchor();
            a.Step(0.016f, P(0, 0, 0), P(0, 400, 0), false);
            a.Reset();
            a.Step(0.016f, P(500, 500, 0), P(500, 900, 0), false);

            Assert.False(a.IsHopping);
            Assert.Equal(540f, a.Position.Y, 2);
        }

        [Fact]
        public void ApproachingATarget_EndsHoveringOverIt_WithoutEndlessHops()
        {
            var a = new WispAnchor();
            var target = P(0, 200, 0);
            var y = 0f;
            for (var i = 0; i < 4000; i++)
            {
                a.Step(0.016f, P(0, y, 0), target, false);
                y = Math.Min(y + 0.15f, 200f);
            }

            Assert.False(a.IsHopping);
            Assert.Equal(200f, a.Position.Y, 2);
            Assert.True(a.HopCount <= 8, "hops: " + a.HopCount);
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
        public void QuadSize_GrowsWithDistance_ButIsClamped()
        {
            Assert.Equal(GuideMath.BaseHalfSize, GuideMath.QuadHalfSize(2f), 4);
            Assert.Equal(GuideMath.BaseHalfSize * 5f, GuideMath.QuadHalfSize(40f), 4);
            Assert.Equal(GuideMath.BaseHalfSize * GuideMath.MaxQuadScale, GuideMath.QuadHalfSize(500f), 4);
            Assert.True(GuideMath.QuadHalfSize(20f) < GuideMath.QuadHalfSize(30f));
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
