using System.Collections.Generic;
using System.Linq;
using Wisp.Models;
using Wisp.Services;
using Wisp.Tests.Fakes;
using Xunit;

namespace Wisp.Tests
{
    public class HuntServiceTests
    {
        private const int A = 100;
        private const int B = 200;

        private readonly FakePathingBridge pathing = new FakePathingBridge();
        private readonly FakePackIndex index = new FakePackIndex();
        private readonly FakeTracker tracker = new FakeTracker();
        private readonly FakeMap map = new FakeMap();
        private PackItemsMode mode = PackItemsMode.Tracked;

        public HuntServiceTests()
        {
            // A's route: two leaves under a.b, everything off. B shares the "a" root with A.
            this.index.Add(A, "a.b.c", "a.b.d");
            this.index.Add(B, "a.x");
            foreach (var ns in new[] { "a", "a.b", "a.b.c", "a.b.d", "a.x" })
            {
                _ = this.pathing.Inactive.Add(ns);
                _ = this.pathing.Known.Add(ns);
            }
        }

        private HuntService Create() => new HuntService(this.pathing, this.index, this.tracker, this.map, () => this.mode, null, null);

        // ---- Tracked (today's Hunt mode) ----

        [Fact]
        public void Tracked_TrackingEnablesLeavesAndInactiveAncestors()
        {
            using var hunt = this.Create();

            _ = this.tracker.TrackAchievement(A);

            Assert.True(this.pathing.IsOn("a.b.c") && this.pathing.IsOn("a.b.d") && this.pathing.IsOn("a.b") && this.pathing.IsOn("a"));
            Assert.Equal(new[] { "a", "a.b", "a.b.c", "a.b.d" }, hunt.HuntEnabledNamespaces[A].OrderBy(x => x));
        }

        [Fact]
        public void Tracked_UntrackingRevertsExactlyWhatWasEnabled()
        {
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);

            this.tracker.RemoveAchievement(A);

            Assert.All(new[] { "a", "a.b", "a.b.c", "a.b.d" }, ns => Assert.False(this.pathing.IsOn(ns)));
            Assert.Empty(hunt.HuntEnabledNamespaces);
        }

        [Fact]
        public void Tracked_TrackingARevealedIdTakesOverItsRecord()
        {
            using var hunt = this.Create();
            hunt.Peek(A);
            var setsAfterPeek = this.pathing.Sets.Count;

            _ = this.tracker.TrackAchievement(A);

            Assert.Equal(setsAfterPeek, this.pathing.Sets.Count);
            Assert.Equal(4, hunt.HuntEnabledNamespaces[A].Count);

            this.tracker.RemoveAchievement(A);
            Assert.False(this.pathing.IsOn("a.b.c"));
        }

        [Fact]
        public void SharedAncestorStaysOnWhileAnotherRecordNeedsIt()
        {
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);
            _ = this.tracker.TrackAchievement(B);

            this.tracker.RemoveAchievement(A);

            Assert.True(this.pathing.IsOn("a"));
            Assert.False(this.pathing.IsOn("a.b"));

            this.tracker.RemoveAchievement(B);
            Assert.False(this.pathing.IsOn("a"));
            Assert.Empty(hunt.HuntEnabledNamespaces);
        }

        [Fact]
        public void AlreadyActiveNamespacesAreNeverRecordedOrTurnedOff()
        {
            _ = this.pathing.Inactive.Remove("a");
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);

            Assert.DoesNotContain("a", hunt.HuntEnabledNamespaces[A]);
            this.tracker.RemoveAchievement(A);
            Assert.True(this.pathing.IsOn("a"));
            Assert.DoesNotContain(this.pathing.Sets, s => s.Namespace == "a");
        }

        [Fact]
        public void Parents_EveryInactiveAncestorGetsAnEnableAndActiveOnesNone()
        {
            _ = this.pathing.Inactive.Remove("a.b");
            using var hunt = this.Create();

            _ = this.tracker.TrackAchievement(A);

            var enables = this.pathing.Sets.Where(s => !s.Inactive).Select(s => s.Namespace).ToList();
            Assert.Contains("a", enables);
            Assert.Contains("a.b.c", enables);
            Assert.Contains("a.b.d", enables);
            Assert.DoesNotContain("a.b", enables);
        }

        [Fact]
        public void PathingUnavailable_UntrackRevertStaysPendingAndRetriesOnMapChange()
        {
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);
            this.pathing.Available = false;

            this.tracker.RemoveAchievement(A);
            Assert.Equal(4, hunt.HuntEnabledNamespaces[A].Count);

            this.pathing.Available = true;
            this.map.Change();
            Assert.Empty(hunt.HuntEnabledNamespaces);
            Assert.False(this.pathing.IsOn("a.b.c"));
        }
    }
}
