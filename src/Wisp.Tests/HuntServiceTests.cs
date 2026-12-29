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

        // ---- Turn off Wisp's routes on disable, then a restart (0.19.9) ----

        // What the saved file holds after the first run. Blish closing: nothing reverted, Pathing keeps the routes on.
        // A disable: reverted, then saved.
        private (Dictionary<int, List<string>> Tracked, Dictionary<int, List<string>> Revealed) FirstRun(System.Action<HuntService> play, bool disabled)
        {
            this.pathing.AddTree("a", "a.b", "a.b.c", "a.b.d", "a.x");
            using var hunt = this.Create();
            play(hunt);

            if (disabled)
            {
                hunt.RevertAllForUnload();
            }

            return (hunt.HuntEnabledNamespaces.ToDictionary(kv => kv.Key, kv => kv.Value), hunt.PackItemsRevealed.ToDictionary(kv => kv.Key, kv => kv.Value));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void RevertOnUnload_ARevealIsOffAfterARestart(bool disabled)
        {
            this.mode = PackItemsMode.Off;
            var saved = this.FirstRun(h => h.Peek(A), disabled);
            Assert.Equal(!disabled, this.pathing.IsOn("a.b.c"));

            using var restarted = this.Create();
            restarted.Load(saved.Tracked, saved.Revealed, revertFirst: true);
            Assert.False(restarted.IsRevealed(A));
            restarted.SettleLastSession();

            Assert.All(new[] { "a", "a.b", "a.b.c", "a.b.d" }, ns => Assert.False(this.pathing.IsOn(ns)));
            Assert.False(restarted.IsRevealed(A));
            Assert.Empty(restarted.PackItemsRevealed);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void RevertOnUnload_ATrackedRouteIsOnAfterARestartAndGoesOffWhenUntracked(bool disabled)
        {
            var saved = this.FirstRun(_ => this.tracker.TrackAchievement(A), disabled);

            using var restarted = this.Create();
            restarted.Load(saved.Tracked, saved.Revealed, revertFirst: true);
            restarted.SettleLastSession();
            this.map.Change();
            Assert.True(this.pathing.IsOn("a.b.c"));

            this.tracker.RemoveAchievement(A);
            Assert.All(new[] { "a", "a.b", "a.b.c", "a.b.d" }, ns => Assert.False(this.pathing.IsOn(ns)));
        }

        [Fact]
        public void RevertOnUnload_WaitsForPathingsPacksAndKeepsARevealClickedMeanwhile()
        {
            this.mode = PackItemsMode.Off;
            var saved = this.FirstRun(h => { h.Peek(A); h.Peek(B); }, disabled: false);

            using var restarted = this.Create();
            this.pathing.TreeReady = false;
            restarted.Load(saved.Tracked, saved.Revealed, revertFirst: true);
            this.pathing.Sets.Clear();
            restarted.SettleLastSession();
            this.map.Change();
            Assert.Empty(this.pathing.Sets);

            restarted.Peek(B);
            this.pathing.TreeReady = true;
            restarted.SettleLastSession();

            Assert.False(this.pathing.IsOn("a.b.c"));
            Assert.True(this.pathing.IsOn("a.x") && this.pathing.IsOn("a"));
            Assert.True(restarted.IsRevealed(B));
            restarted.Hide(B);
            Assert.False(this.pathing.IsOn("a"));
        }

        [Fact]
        public void RevertOnUnload_LeavesWhatThePlayerHadOnAndRunsOnce()
        {
            this.mode = PackItemsMode.Off;
            _ = this.pathing.Inactive.Remove("a");
            var saved = this.FirstRun(h => h.Peek(A), disabled: false);

            using var restarted = this.Create();
            restarted.Load(saved.Tracked, saved.Revealed, revertFirst: true);
            restarted.SettleLastSession();
            Assert.True(this.pathing.IsOn("a"));
            Assert.False(this.pathing.IsOn("a.b"));

            _ = this.pathing.Inactive.Remove("a.b");
            restarted.SettleLastSession();
            this.map.Change();
            Assert.True(this.pathing.IsOn("a.b"));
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
        public void Off_TrackingLeavesARevealAloneAndUntrackingHidesIt()
        {
            this.mode = PackItemsMode.Off;
            using var hunt = this.Create();
            hunt.Peek(A);
            hunt.Peek(B);

            _ = this.tracker.TrackAchievement(A);
            Assert.True(hunt.IsRevealed(A));
            Assert.True(this.pathing.IsOn("a.b.c"));

            var changes = 0;
            hunt.RevealsChanged += () => changes++;
            this.tracker.RemoveAchievement(A);

            Assert.False(hunt.IsRevealed(A));
            Assert.False(this.pathing.IsOn("a.b.c") || this.pathing.IsOn("a.b.d") || this.pathing.IsOn("a.b"));
            Assert.Equal(1, changes);

            // B was never tracked, so its route stays, and so does the parent it shares with A.
            Assert.True(hunt.IsRevealed(B));
            Assert.True(this.pathing.IsOn("a.x") && this.pathing.IsOn("a"));
        }

        // Two achievements in the same category, or one in the other's parent (0.19.10). The route shown second finds it on.
        [Theory]
        [InlineData("r.x", "r.x", PackItemsMode.Off)]
        [InlineData("r.x.y", "r.x", PackItemsMode.Off)]
        [InlineData("r.x", "r.x.y", PackItemsMode.Off)]
        [InlineData("r.x", "r.x", PackItemsMode.Tracked)]
        [InlineData("r.x.y", "r.x", PackItemsMode.Tracked)]
        public void UntrackingKeepsAnotherShownRouteThatSharesItsCategory(string first, string second, PackItemsMode m)
        {
            this.mode = m;
            this.index.Add(1, first);
            this.index.Add(2, second);
            this.pathing.Inactive.UnionWith(new[] { "r", "r.x", "r.x.y" });
            using var hunt = this.Create();
            hunt.Peek(1);
            _ = this.tracker.TrackAchievement(1);
            hunt.Peek(2);

            this.tracker.RemoveAchievement(1);
            Assert.True(hunt.IsRevealed(2));
            Assert.True(this.pathing.IsOn(second) && this.pathing.IsOn("r"));

            hunt.Hide(2);
            Assert.All(new[] { "r", "r.x", "r.x.y" }, ns => Assert.False(this.pathing.IsOn(ns)));
            Assert.Empty(hunt.HeldNamespaces);
        }

        [Fact]
        public void Tracked_TwoTrackedInOneCategory_ItStaysUntilBothAreUntracked()
        {
            this.index.Add(1, "r.x");
            this.index.Add(2, "r.x");
            this.pathing.Inactive.UnionWith(new[] { "r", "r.x" });
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(1);
            _ = this.tracker.TrackAchievement(2);

            this.tracker.RemoveAchievement(1);
            Assert.True(this.pathing.IsOn("r.x"));

            this.tracker.RemoveAchievement(2);
            Assert.False(this.pathing.IsOn("r.x") || this.pathing.IsOn("r"));
        }

        [Fact]
        public void EverythingOff_SharedCategoriesGoToo()
        {
            this.index.Add(1, "r.x");
            this.index.Add(2, "r.x");
            this.pathing.Inactive.UnionWith(new[] { "r", "r.x" });
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(1);
            _ = this.tracker.TrackAchievement(2);

            hunt.RevertAllForUnload();

            Assert.False(this.pathing.IsOn("r.x") || this.pathing.IsOn("r"));
            Assert.Empty(hunt.HeldNamespaces);
        }

        // Pathing rereads its categories from disk while it loads, so what was turned off then can come back on.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void UntrackingWhilePathingLoads_TurnsTheRouteOffAfterwards(bool revertFirst)
        {
            this.mode = PackItemsMode.Off;
            this.tracker.Restore(A);
            var saved = this.FirstRun(h => h.Peek(A), disabled: false);
            using var hunt = this.Create();
            this.pathing.IsLoading = true;
            hunt.Load(saved.Tracked, saved.Revealed, revertFirst);
            this.pathing.Sets.Clear();

            this.tracker.RemoveAchievement(A);
            hunt.SettleLastSession();
            Assert.False(hunt.IsRevealed(A));
            Assert.Empty(this.pathing.Sets);
            Assert.NotEmpty(hunt.PackItemsRevealed);

            this.pathing.IsLoading = false;
            hunt.SettleLastSession();
            Assert.All(new[] { "a", "a.b", "a.b.c", "a.b.d" }, ns => Assert.False(this.pathing.IsOn(ns)));
            Assert.Empty(hunt.PackItemsRevealed);
        }

        [Fact]
        public void Off_UntrackingLeavesWhatThePlayerTurnedOnInPathing()
        {
            this.mode = PackItemsMode.Off;
            foreach (var ns in new[] { "a", "a.b", "a.b.c", "a.b.d" })
            {
                _ = this.pathing.Inactive.Remove(ns);
            }

            using var hunt = this.Create();
            hunt.Peek(A);
            _ = this.tracker.TrackAchievement(A);
            this.tracker.RemoveAchievement(A);

            Assert.False(hunt.IsRevealed(A));
            Assert.True(this.pathing.IsOn("a.b.c") && this.pathing.IsOn("a.b.d"));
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

        // 0.24.0: a weekly in All characters is done and stays tracked.
        [Fact]
        public void DoneAndStillTracked_ItsRouteStaysOffUntilItStartsAgain()
        {
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);
            hunt.RevertForCompletion(A);
            Assert.False(this.pathing.IsOn("a.b.c"));

            hunt.ReapplyAfterHide();
            hunt.HoldRoutes();
            _ = hunt.ForgetRoutes(new[] { "a", "a.b", "a.b.c", "a.b.d" }, new string[0]);
            hunt.ReleaseRoutes();
            this.map.Change();
            Assert.False(this.pathing.IsOn("a.b.c"));
            Assert.DoesNotContain(A, hunt.ShownRoutes);

            hunt.StartAgain(A);
            Assert.True(hunt.IsShownByTracking(A));
            this.tracker.RemoveAchievement(A);
            Assert.False(this.pathing.IsOn("a.b.c"));
        }

        [Fact]
        public void StartAgainWaitsForPathing_AndIsNothingForTheRest()
        {
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);
            hunt.RevertForCompletion(A);
            this.pathing.IsLoading = true;
            hunt.StartAgain(A);
            Assert.False(this.pathing.IsOn("a.b.c"));
            this.pathing.IsLoading = false;
            hunt.SettleLastSession();
            Assert.True(this.pathing.IsOn("a.b.c"));

            // Turned off in Pathing by the player, and never done: not Wisp's to turn on.
            _ = this.pathing.Inactive.Add("a.b.c");
            hunt.StartAgain(A);
            Assert.False(this.pathing.IsOn("a.b.c"));
        }

        [Fact]
        public void DoneWhilePathingLoads_ItsRouteGoesOffAfter()
        {
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);
            this.pathing.IsLoading = true;
            hunt.RevertForCompletion(A);
            this.pathing.IsLoading = false;
            hunt.SettleLastSession();
            Assert.False(this.pathing.IsOn("a.b.c"));
        }

        [Fact]
        public void AClickShowsADoneRouteAgain()
        {
            using var hunt = this.Create();
            _ = this.tracker.TrackAchievement(A);
            hunt.RevertForCompletion(A);
            hunt.Peek(A);
            Assert.True(hunt.IsShownByTracking(A));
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

        // ---- 0.22.0 ----

        // The route was on already when it was tracked, and the player turned part of it off in Pathing after that.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ARouteThatWasOnAlready_StaysAsThePlayerLeftIt_AfterARestart(bool revertFirst)
        {
            this.pathing.Inactive.Clear();
            var saved = this.FirstRun(h => this.tracker.TrackAchievement(A), false);
            Assert.Empty(saved.Tracked[A]);
            _ = this.pathing.Inactive.Add("a.b.d");

            using var restarted = this.Create();
            restarted.Load(saved.Tracked, saved.Revealed, revertFirst);
            restarted.SettleLastSession();
            this.map.Change();
            Assert.False(this.pathing.IsOn("a.b.d"));
            Assert.True(this.pathing.IsOn("a.b.c"));

            this.tracker.RemoveAchievement(A);
            Assert.Empty(restarted.HuntEnabledNamespaces);
            Assert.True(this.pathing.IsOn("a.b.c"));
        }

        // The tracked route found everything on, but only because Wisp had turned it on for the one shown by hand.
        [Theory]
        [InlineData("a.b.c")]
        [InlineData("a.b.e")]
        public void ARouteThatWasOnForAnother_ComesOnByItselfAfterARestart(string needed)
        {
            // Everything on except what A needs; the second case only shares the folder.
            this.index.Add(B, needed);
            this.pathing.Inactive.Clear();
            this.pathing.Inactive.UnionWith(new[] { "a.b", "a.b.c", "a.b.d" });
            var saved = this.FirstRun(
                h =>
                {
                    h.Peek(A);
                    this.tracker.TrackAchievement(B);
                },
                false);

            using var restarted = this.Create();
            restarted.Load(saved.Tracked, saved.Revealed, revertFirst: true);
            restarted.SettleLastSession();
            Assert.True(this.pathing.IsOn("a.b") && this.pathing.IsOn(needed));
            Assert.False(this.pathing.IsOn("a.b.d"));
        }

        // B's record was empty rightly, but a hide turned its category off, and it came back on for A.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ARouteThatCameBackOnForAnother_ComesOnByItselfAfterARestart(bool revertFirst)
        {
            this.index.Add(B, "a.b.c");
            this.pathing.Inactive.Clear();
            var saved = this.FirstRun(
                h =>
                {
                    this.tracker.TrackAchievement(B);
                    h.Peek(A);
                    Assert.Empty(h.HuntEnabledNamespaces[B]);
                    this.pathing.Inactive.UnionWith(new[] { "a", "a.b", "a.b.c", "a.b.d", "a.x" });
                    h.ReapplyAfterHide();
                },
                false);

            using var restarted = this.Create();
            restarted.Load(saved.Tracked, saved.Revealed, revertFirst);
            restarted.SettleLastSession();
            Assert.True(this.pathing.IsOn("a") && this.pathing.IsOn("a.b") && this.pathing.IsOn("a.b.c"));
            Assert.Equal(revertFirst, !this.pathing.IsOn("a.b.d"));

            // Nothing of Wisp's is left behind.
            restarted.Hide(A);
            this.tracker.RemoveAchievement(B);
            Assert.False(this.pathing.IsOn("a.b.c") || this.pathing.IsOn("a.b.d") || this.pathing.IsOn("a"));
        }

        // Before the packs are indexed Wisp can't tell that B needs what goes off, so B is on again at the next start.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ARouteTurnedOffBeforeThePacksAreIndexed_ComesOnAfterARestart(bool byAHide)
        {
            this.index.Add(B, "a.b.c");
            this.pathing.Inactive.Clear();
            this.pathing.Inactive.UnionWith(new[] { "a.b.c", "a.b.d" });
            var packsGone = new FakePackIndex();
            var saved = this.FirstRun(
                h =>
                {
                    h.Peek(A);
                    this.tracker.TrackAchievement(B);
                    Assert.Empty(h.HuntEnabledNamespaces[B]);
                },
                false);

            using (var second = new HuntService(this.pathing, packsGone, this.tracker, this.map, () => this.mode, null, null))
            {
                second.Load(saved.Tracked, saved.Revealed);
                if (byAHide)
                {
                    this.pathing.Inactive.UnionWith(new[] { "a", "a.b", "a.b.c", "a.b.d", "a.x" });
                    second.ReapplyAfterHide();
                }
                else
                {
                    second.Hide(A);
                }

                Assert.False(this.pathing.IsOn("a.b.c"));
                saved = (second.HuntEnabledNamespaces.ToDictionary(kv => kv.Key, kv => kv.Value), second.PackItemsRevealed.ToDictionary(kv => kv.Key, kv => kv.Value));
            }

            using var third = this.Create();
            third.Load(saved.Tracked, saved.Revealed);
            third.SettleLastSession();
            Assert.True(this.pathing.IsOn("a.b.c"));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AShowBeforePathingHasItsCategories_ComesOnLater(bool tracked)
        {
            this.pathing.TreeReady = false;
            using var hunt = this.Create();
            if (tracked)
            {
                this.tracker.Restore(A);
            }

            hunt.Peek(A);
            hunt.SettleLastSession();
            Assert.False(this.pathing.IsOn("a.b.c"));
            Assert.Equal(!tracked, hunt.IsRevealed(A));

            this.pathing.TreeReady = true;
            hunt.SettleLastSession();
            Assert.True(this.pathing.IsOn("a.b.c") && this.pathing.IsOn("a.b.d"));
        }

        [Fact]
        public void AHideBeforePathingHasItsCategories_TakesTheShowBack()
        {
            this.pathing.TreeReady = false;
            using var hunt = this.Create();
            hunt.Peek(A);
            hunt.Hide(A);
            Assert.False(hunt.IsRevealed(A));
            this.pathing.TreeReady = true;
            hunt.SettleLastSession();
            Assert.False(this.pathing.IsOn("a.b.c"));
        }

        [Fact]
        public void AWaitingRevertAlsoWaitsForThePackIndex()
        {
            using var hunt = this.Create();
            this.mode = PackItemsMode.Off;
            hunt.Peek(A);
            this.pathing.IsLoading = true;
            hunt.Hide(A);
            this.pathing.IsLoading = false;
            this.index.Ready = false;
            hunt.SettleLastSession();
            Assert.True(this.pathing.IsOn("a.b.c"));
            this.index.Ready = true;
            hunt.SettleLastSession();
            Assert.False(this.pathing.IsOn("a.b.c"));
        }

        [Fact]
        public void TheFirstApplyIsSaved()
        {
            this.tracker.Restore(A);
            using var hunt = this.Create();
            var raised = 0;
            hunt.RevealsChanged += () => raised++;
            hunt.SettleLastSession();
            Assert.Equal(1, raised);
        }
    }
}
