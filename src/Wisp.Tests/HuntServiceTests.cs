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

        // ---- Turn off Wisp's routes on disable, then a restart (0.19.8) ----

        [Fact]
        public void RevertOnUnload_ARevealIsGoneAfterARestart()
        {
            this.mode = PackItemsMode.Off;
            Dictionary<int, List<string>> tracked, revealed;

            using (var hunt = this.Create())
            {
                hunt.Peek(A);
                Assert.True(hunt.IsRevealed(A));
                hunt.RevertAllForUnload();
                tracked = hunt.HuntEnabledNamespaces.ToDictionary(kv => kv.Key, kv => kv.Value);
                revealed = hunt.PackItemsRevealed.ToDictionary(kv => kv.Key, kv => kv.Value);
            }

            using var restarted = this.Create();
            restarted.Load(tracked, revealed);

            Assert.False(this.pathing.IsOn("a.b.c"));
            Assert.False(restarted.IsRevealed(A));
        }

        [Fact]
        public void RevertOnUnload_ATrackedRouteComesBackAfterARestart()
        {
            Dictionary<int, List<string>> tracked, revealed;

            using (var hunt = this.Create())
            {
                _ = this.tracker.TrackAchievement(A);
                hunt.RevertAllForUnload();
                Assert.False(this.pathing.IsOn("a.b.c"));
                tracked = hunt.HuntEnabledNamespaces.ToDictionary(kv => kv.Key, kv => kv.Value);
                revealed = hunt.PackItemsRevealed.ToDictionary(kv => kv.Key, kv => kv.Value);
            }

            using var restarted = this.Create();
            restarted.Load(tracked, revealed);
            this.map.Change();

            Assert.True(this.pathing.IsOn("a.b.c"));
        }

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

        // #105: an inactive ancestor is turned on before anything under it, root first, so a child is never switched
        // on under an off parent.
        [Fact]
        public void Parents_AreEnabledTopDownBeforeTheLeaf()
        {
            using var hunt = this.Create();

            _ = this.tracker.TrackAchievement(A);

            var enables = this.pathing.Sets.Where(s => !s.Inactive).Select(s => s.Namespace).ToList();
            Assert.Equal(new[] { "a", "a.b", "a.b.c", "a.b.d" }, enables);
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

        // ---- Off ----

        [Fact]
        public void Off_TrackingEnablesNothing()
        {
            this.mode = PackItemsMode.Off;
            using var hunt = this.Create();

            _ = this.tracker.TrackAchievement(A);

            Assert.Empty(this.pathing.Sets);
            Assert.Empty(hunt.HuntEnabledNamespaces);
        }

        [Fact]
        public void Off_PeekShowsTheRouteAndHideRevertsExactlyThose()
        {
            this.mode = PackItemsMode.Off;
            _ = this.pathing.Inactive.Remove("a");
            using var hunt = this.Create();
            Assert.True(hunt.CanPeek);
            Assert.True(hunt.CanReveal(A));

            hunt.Peek(A);

            Assert.True(hunt.IsRevealed(A));
            Assert.True(this.pathing.IsOn("a.b") && this.pathing.IsOn("a.b.c") && this.pathing.IsOn("a.b.d"));

            hunt.Hide(A);

            Assert.False(hunt.IsRevealed(A));
            Assert.All(new[] { "a.b", "a.b.c", "a.b.d" }, ns => Assert.False(this.pathing.IsOn(ns)));
            Assert.True(this.pathing.IsOn("a"));
            Assert.DoesNotContain(this.pathing.Sets, x => x.Namespace == "a");
        }

        [Fact]
        public void PeekIsIdempotent()
        {
            this.mode = PackItemsMode.Off;
            using var hunt = this.Create();
            hunt.Peek(A);
            var sets = this.pathing.Sets.Count;

            hunt.Peek(A);

            Assert.Equal(sets, this.pathing.Sets.Count);
            Assert.True(hunt.IsRevealed(A));
        }

        [Fact]
        public void PeekOnARouteAlreadyOnIsStillRevealedAndHideTouchesNothing()
        {
            this.mode = PackItemsMode.Off;
            this.pathing.Inactive.Clear();
            using var hunt = this.Create();

            hunt.Peek(A);
            Assert.True(hunt.IsRevealed(A));

            hunt.Hide(A);
            Assert.False(hunt.IsRevealed(A));
            Assert.Empty(this.pathing.Sets);
        }

        [Fact]
        public void ARevealSurvivesAMapChange()
        {
            this.mode = PackItemsMode.Off;
            using var hunt = this.Create();
            hunt.Peek(A);

            this.map.Change();

            Assert.True(hunt.IsRevealed(A));
            Assert.True(this.pathing.IsOn("a.b.c"));
        }

        [Fact]
        public void Off_TrackingAndUntrackingLeaveARevealAlone()
        {
            this.mode = PackItemsMode.Off;
            using var hunt = this.Create();
            hunt.Peek(A);

            _ = this.tracker.TrackAchievement(A);
            this.tracker.RemoveAchievement(A);

            Assert.True(hunt.IsRevealed(A));
            Assert.True(this.pathing.IsOn("a.b.c"));
        }

        [Fact]
        public void CompletionRevertsAReveal()
        {
            this.mode = PackItemsMode.Off;
            using var hunt = this.Create();
            hunt.Peek(A);

            hunt.RevertForCompletion(A);

            Assert.False(hunt.IsRevealed(A));
            Assert.False(this.pathing.IsOn("a.b.c"));
        }

        [Fact]
        public void AFailedHideIsNotShownAsRevealedAndRetriesOnMapChange()
        {
            this.mode = PackItemsMode.Off;
            using var hunt = this.Create();
            hunt.Peek(A);
            this.pathing.FailSets = true;

            hunt.Hide(A);
            Assert.False(hunt.IsRevealed(A));
            Assert.True(this.pathing.IsOn("a.b.c"));

            this.pathing.FailSets = false;
            this.map.Change();
            Assert.False(this.pathing.IsOn("a.b.c"));
            Assert.Empty(hunt.PackItemsRevealed);
        }

        [Fact]
        public void RevealsChangedFiresOnPeekAndHide()
        {
            this.mode = PackItemsMode.Off;
            using var hunt = this.Create();
            var count = 0;
            hunt.RevealsChanged += () => count++;

            hunt.Peek(A);
            hunt.Hide(A);

            Assert.Equal(2, count);
        }

        [Fact]
        public void CanReveal_TrackedModeExcludesTrackedIds_OffModeDoesNot()
        {
            using var hunt = this.Create();
            this.tracker.Restore(A);

            Assert.False(hunt.CanReveal(A));
            Assert.True(hunt.CanReveal(B));

            this.mode = PackItemsMode.Off;
            Assert.True(hunt.CanReveal(A));
        }

        [Fact]
        public void IsShownByTracking_OnlyInTrackedModeForATrackedIdWithARoute()
        {
            const int noRoute = 300;
            using var hunt = this.Create();
            Assert.False(hunt.IsShownByTracking(A));

            _ = this.tracker.TrackAchievement(A);
            _ = this.tracker.TrackAchievement(noRoute);

            Assert.True(hunt.IsShownByTracking(A));
            Assert.False(hunt.IsShownByTracking(B));
            Assert.False(hunt.IsShownByTracking(noRoute));

            this.tracker.RemoveAchievement(A);
            Assert.False(hunt.IsShownByTracking(A));
        }

        [Theory]
        [InlineData(PackItemsMode.Off)]
        [InlineData(PackItemsMode.LeaveAlone)]
        public void IsShownByTracking_FalseOutsideTrackedMode(PackItemsMode other)
        {
            this.mode = other;
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);

            Assert.False(hunt.IsShownByTracking(A));
        }

        [Fact]
        public void IsShownByTracking_FalseWhilePathingIsUnavailable()
        {
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);

            this.pathing.Available = false;

            Assert.False(hunt.IsShownByTracking(A));
        }

        [Fact]
        public void IsShownByTracking_FalseWhenTheRouteWasNeverTurnedOn()
        {
            using var hunt = this.Create();
            this.map.Change();
            this.pathing.Available = false;
            _ = this.tracker.TrackAchievement(A);
            this.pathing.Available = true;

            Assert.False(this.pathing.IsOn("a.b.c"));
            Assert.False(hunt.IsShownByTracking(A));
        }

        [Fact]
        public void IsShownByTracking_FalseAfterCompletionTurnedTheRouteOff()
        {
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);

            hunt.RevertForCompletion(A);

            Assert.False(hunt.IsShownByTracking(A));
        }

        [Fact]
        public void IsShownByTracking_NeedsOneLeafOnWithEveryParentOn()
        {
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);

            // The player turns one leaf off: the other still shows.
            _ = this.pathing.Inactive.Add("a.b.c");
            Assert.True(hunt.IsShownByTracking(A));

            _ = this.pathing.Inactive.Add("a.b.d");
            Assert.False(hunt.IsShownByTracking(A));

            // Both leaves on, but a parent off hides them.
            this.pathing.Inactive.Clear();
            _ = this.pathing.Inactive.Add("a");
            Assert.False(hunt.IsShownByTracking(A));
        }

        [Fact]
        public void TrackingARevealedId_ReadsAsTrackedNotRevealed()
        {
            using var hunt = this.Create();
            hunt.Peek(A);
            Assert.True(hunt.IsRevealed(A));

            _ = this.tracker.TrackAchievement(A);

            Assert.True(hunt.IsShownByTracking(A));
            Assert.False(hunt.IsRevealed(A));
        }

        [Fact]
        public void RevealsChangedFiresOnAModeChange()
        {
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);
            var count = 0;
            hunt.RevealsChanged += () => count++;

            this.mode = PackItemsMode.Off;
            hunt.ModeChanged(PackItemsMode.Tracked, PackItemsMode.Off);

            Assert.Equal(1, count);
        }

        // ---- Leave alone ----

        [Fact]
        public void LeaveAlone_NeverTouchesPathing()
        {
            this.mode = PackItemsMode.LeaveAlone;
            using var hunt = this.Create();

            Assert.False(hunt.CanPeek);
            Assert.False(hunt.CanReveal(A));
            _ = this.tracker.TrackAchievement(A);
            hunt.Peek(B);
            this.map.Change();

            Assert.Empty(this.pathing.Sets);
            Assert.False(hunt.IsRevealed(B));
        }

        [Fact]
        public void SwitchingToLeaveAloneRevertsEverythingWispHolds()
        {
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);
            hunt.Peek(B);

            this.mode = PackItemsMode.LeaveAlone;
            hunt.ModeChanged(PackItemsMode.Tracked, PackItemsMode.LeaveAlone);

            Assert.All(new[] { "a", "a.b", "a.b.c", "a.b.d", "a.x" }, ns => Assert.False(this.pathing.IsOn(ns)));
            Assert.Empty(hunt.HuntEnabledNamespaces);
            Assert.Empty(hunt.PackItemsRevealed);
        }

        // ---- Mode switches ----

        [Fact]
        public void SwitchingTrackedToOffHidesTrackedRoutesAndKeepsReveals()
        {
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);
            hunt.Peek(B);

            this.mode = PackItemsMode.Off;
            hunt.ModeChanged(PackItemsMode.Tracked, PackItemsMode.Off);

            Assert.False(this.pathing.IsOn("a.b.c"));
            Assert.True(this.pathing.IsOn("a.x") && this.pathing.IsOn("a"));
            Assert.True(hunt.IsRevealed(B));
            Assert.Empty(hunt.HuntEnabledNamespaces);
        }

        [Fact]
        public void SwitchingOffToTrackedAppliesEveryTrackedId()
        {
            this.mode = PackItemsMode.Off;
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);

            this.mode = PackItemsMode.Tracked;
            hunt.ModeChanged(PackItemsMode.Off, PackItemsMode.Tracked);

            Assert.True(this.pathing.IsOn("a.b.c"));
            Assert.Equal(4, hunt.HuntEnabledNamespaces[A].Count);
        }

        [Fact]
        public void SwitchingOffToTrackedTakesOverATrackedReveal()
        {
            this.mode = PackItemsMode.Off;
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);
            hunt.Peek(A);

            this.mode = PackItemsMode.Tracked;
            hunt.ModeChanged(PackItemsMode.Off, PackItemsMode.Tracked);
            this.tracker.RemoveAchievement(A);

            Assert.False(this.pathing.IsOn("a.b.c"));
            Assert.False(hunt.IsRevealed(A));
        }

        // ---- Restart ----

        [Fact]
        public void Restart_APersistedRevealComesBackRevealedAndCanBeHidden()
        {
            this.mode = PackItemsMode.Off;
            using (var first = this.Create())
            {
                first.Peek(A);
                var saved = first.PackItemsRevealed;

                using var second = new HuntService(this.pathing, this.index, this.tracker, new FakeMap(), () => this.mode, null, null);
                first.Dispose();
                second.Load(new Dictionary<int, List<string>>(), saved);

                Assert.True(second.IsRevealed(A));
                second.Hide(A);
                Assert.False(this.pathing.IsOn("a.b.c"));
            }
        }

        // ---- Pathing or the pack index not ready ----

        [Fact]
        public void TrackedBeforePathingReady_AppliedOnceWhenItTurnsAvailable()
        {
            this.pathing.Available = false;
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);
            Assert.Empty(this.pathing.Sets);

            this.pathing.Available = true;
            this.map.Change();
            Assert.True(this.pathing.IsOn("a.b.c"));

            // The user turns the route off in Pathing: a later map change doesn't force it back on.
            _ = this.pathing.Inactive.Add("a.b.c");
            this.map.Change();
            Assert.False(this.pathing.IsOn("a.b.c"));
        }

        [Fact]
        public void TrackedRestoredBeforeTheIndexLoads_AppliedWhenTheIndexIsReady()
        {
            this.index.Ready = false;
            this.tracker.Restore(A);
            using var hunt = this.Create();
            this.map.Change();
            Assert.Empty(this.pathing.Sets);

            this.index.Ready = true;
            this.index.RaiseChanged();

            Assert.True(this.pathing.IsOn("a.b.c"));
        }

        [Fact]
        public void TheOneTimePassSkipsIdsThatAlreadyHaveARecord()
        {
            this.tracker.Restore(A);
            using var hunt = this.Create();
            hunt.Load(new Dictionary<int, List<string>> { [A] = new List<string> { "a.b.c" } }, null);
            _ = this.pathing.Inactive.Add("a.b.d");

            this.map.Change();

            Assert.False(this.pathing.IsOn("a.b.d"));
            Assert.Equal(new[] { "a.b.c" }, hunt.HuntEnabledNamespaces[A]);
        }
    }
}
