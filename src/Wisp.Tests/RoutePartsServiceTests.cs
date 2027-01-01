using System.Collections.Generic;
using System.Linq;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Models.Markers;
using Wisp.Services;
using Wisp.Tests.Fakes;
using Xunit;

namespace Wisp.Tests
{
    public class RoutePartsServiceTests
    {
        private const int Mixed = 1;
        private const int PointsRoute = 2;
        private const int Sharing = 3;

        private readonly FakePathingBridge pathing = new FakePathingBridge();
        private readonly FakePackIndex index = new FakePackIndex();
        private readonly FakeTracker tracker = new FakeTracker();
        private readonly HuntService hunt;
        private readonly RoutePartsService service;
        private PackItemsMode mode = PackItemsMode.Off;
        private RouteParts tracked = RouteParts.PointsAndPaths;

        private readonly Item point = new Item("r.mixed", false);
        private readonly Item path = new Item("R.Mixed", true);
        private readonly Item otherPath = new Item("r.other", true);
        private readonly Item lonePoint = new Item("r.points", false);

        public RoutePartsServiceTests()
        {
            this.AddRoute(Mixed, ("r.mixed", false), ("r.mixed", true));
            this.AddRoute(PointsRoute, ("r.points", false));
            this.AddRoute(Sharing, ("r.mixed", true), ("r.mixed", false));
            this.hunt = new HuntService(this.pathing, this.index, this.tracker, new FakeMap(), () => this.mode, null, null);
            this.service = new RoutePartsService(this.pathing, this.hunt, this.index, this.tracker, () => this.tracked);
            this.Load(this.point, this.path, this.otherPath, this.lonePoint);
        }

        private void AddRoute(int id, params (string Namespace, bool IsTrail)[] objectives)
        {
            this.index.Add(id);
            _ = this.index.TryGet(id, out var route);
            route.Objectives.AddRange(objectives.Select(o => new AchievementObjective { Namespace = o.Namespace, IsTrail = o.IsTrail }));
        }

        private void Load(params Item[] items) => this.pathing.Pathables = new PathableSnapshot(items);

        private const RouteParts Nothing = 0;

        [Fact]
        public void EachSwitchTurnsItsOwnPartOnAndOff()
        {
            Assert.Equal(Nothing, this.service.Lit(Mixed));

            this.service.Toggle(Mixed, RouteParts.PointsOnly);
            Assert.True(this.hunt.IsRevealed(Mixed));
            Assert.Equal(RouteParts.PointsOnly, this.service.Lit(Mixed));
            Assert.False(this.point.Hidden);
            Assert.True(this.path.Hidden);
            Assert.Equal(0, this.otherPath.Changes);

            this.service.Toggle(Mixed, RouteParts.PathsOnly);
            Assert.Equal(RouteParts.PointsAndPaths, this.service.Lit(Mixed));
            Assert.False(this.point.Hidden || this.path.Hidden);

            this.service.Toggle(Mixed, RouteParts.PointsOnly);
            Assert.Equal(RouteParts.PathsOnly, this.service.Lit(Mixed));
            Assert.True(this.point.Hidden);

            this.service.Toggle(Mixed, RouteParts.PathsOnly);
            Assert.Equal(Nothing, this.service.Lit(Mixed));
            Assert.False(this.hunt.IsRevealed(Mixed));
            Assert.False(this.point.Hidden || this.path.Hidden);
            Assert.Empty(this.service.Choices);
        }

        [Fact]
        public void ARouteShownWithoutAChoiceShowsBoth()
        {
            this.tracked = RouteParts.PointsOnly;
            this.hunt.Peek(Mixed);
            this.service.Update();

            Assert.Equal(RouteParts.PointsAndPaths, this.service.Lit(Mixed));
            Assert.Equal(0, this.path.Changes);
        }

        // A daily that stays tracked, with a category that was on before Wisp: completing it leaves the category on.
        [Theory]
        [InlineData(RouteParts.PointsAndPaths)]
        [InlineData(RouteParts.PointsOnly)]
        [InlineData(RouteParts.PathsOnly)]
        public void AFinishedRouteThatStillShowsCanBeSwitchedOffAndOn(RouteParts setting)
        {
            this.mode = PackItemsMode.Tracked;
            this.tracked = setting;
            _ = this.pathing.TrySetInactive("r", false);
            _ = this.pathing.TrySetInactive("r.mixed", false);
            this.tracker.TrackAchievement(Mixed);
            this.hunt.RevertForCompletion(Mixed);
            this.service.Update();
            Assert.Equal(RouteParts.PointsAndPaths, this.service.Lit(Mixed));

            this.service.Toggle(Mixed, RouteParts.PathsOnly);
            Assert.True(this.path.Hidden);
            Assert.False(this.point.Hidden);

            this.service.Toggle(Mixed, RouteParts.PointsOnly);
            Assert.Equal(Nothing, this.service.Lit(Mixed));
            Assert.True(this.path.Hidden && this.point.Hidden);

            this.service.Toggle(Mixed, RouteParts.PathsOnly);
            Assert.False(this.path.Hidden);
            Assert.True(this.point.Hidden);
        }

        // The labels are read again on this event.
        [Fact]
        public void FinishingAndStartingAgainSayWhatShowsMayHaveChanged()
        {
            this.mode = PackItemsMode.Tracked;
            this.tracker.TrackAchievement(Mixed);
            var raised = 0;
            this.hunt.RevealsChanged += () => raised++;

            this.hunt.RevertForCompletion(Mixed);
            Assert.Equal(1, raised);
            this.hunt.RevertForCompletion(Mixed);
            Assert.Equal(1, raised);

            this.hunt.StartAgain(Mixed);
            Assert.Equal(2, raised);
        }

        // Without a choice of its own it's left as the player had it, whatever the setting for tracked routes says.
        [Fact]
        public void AFinishedRouteWithoutAChoiceIsLeftAlone()
        {
            this.mode = PackItemsMode.Tracked;
            this.tracked = RouteParts.PointsOnly;
            _ = this.pathing.TrySetInactive("r", false);
            _ = this.pathing.TrySetInactive("r.mixed", false);
            this.tracker.TrackAchievement(Mixed);
            this.hunt.RevertForCompletion(Mixed);
            this.service.Update();

            Assert.False(this.path.Hidden || this.point.Hidden);
            Assert.Equal(RouteParts.PointsAndPaths, this.service.Lit(Mixed));

            // A daily that starts again follows the setting again.
            this.hunt.StartAgain(Mixed);
            this.service.Update();
            Assert.True(this.path.Hidden);
            Assert.Equal(RouteParts.PointsOnly, this.service.Lit(Mixed));
        }

        [Fact]
        public void ARouteWithOneKindHasOneSwitch()
        {
            Assert.Equal(RouteParts.PointsOnly, this.service.Kinds(PointsRoute));

            this.service.Toggle(PointsRoute, RouteParts.PathsOnly);
            Assert.False(this.hunt.IsRevealed(PointsRoute));

            this.service.Toggle(PointsRoute, RouteParts.PointsOnly);
            Assert.Equal(RouteParts.PointsOnly, this.service.Lit(PointsRoute));
            Assert.Equal(RouteParts.PointsAndPaths, this.service.Choices[PointsRoute]);

            this.service.Toggle(PointsRoute, RouteParts.PointsOnly);
            Assert.False(this.hunt.IsRevealed(PointsRoute));
        }

        [Fact]
        public void KindsCanBeAskedForOneMap()
        {
            _ = this.index.TryGet(Mixed, out var route);
            route.Objectives[0].MapId = 15;
            route.Objectives[1].MapId = 17;

            Assert.Equal(RouteParts.PointsAndPaths, this.service.Kinds(Mixed));
            Assert.Equal(RouteParts.PointsOnly, this.service.Kinds(Mixed, 15));
            Assert.Equal(RouteParts.PathsOnly, this.service.Kinds(Mixed, 17));
            Assert.Equal(Nothing, this.service.Kinds(Mixed, 18));
            Assert.Equal(Nothing, this.service.Kinds(99));
        }

        [Fact]
        public void AMapChangeBringsNewOnes_TheyAreHiddenToo()
        {
            this.service.Toggle(Mixed, RouteParts.PointsOnly);

            var first = new Item("r.mixed", true);
            this.Load(first);
            this.service.Update();
            Assert.True(first.Hidden);

            // Pathing adds them bit by bit.
            var second = new Item("r.mixed", true);
            this.Load(first, second);
            this.service.Update();
            Assert.True(first.Hidden && second.Hidden);
            Assert.Equal(1, first.Changes);
        }

        [Fact]
        public void TwoRoutesInOneCategory_ItShowsWhatEitherWants()
        {
            this.service.Toggle(Mixed, RouteParts.PointsOnly);
            this.service.Toggle(Sharing, RouteParts.PathsOnly);
            Assert.False(this.point.Hidden || this.path.Hidden);

            this.service.Toggle(Sharing, RouteParts.PathsOnly);
            Assert.True(this.path.Hidden);
            Assert.False(this.point.Hidden);
        }

        [Fact]
        public void TrackingStartsFromTheSetting_AndTheSwitchesStillWork()
        {
            this.mode = PackItemsMode.Tracked;
            this.tracked = RouteParts.PointsOnly;
            this.tracker.TrackAchievement(Mixed);
            this.service.Update();
            Assert.Equal(RouteParts.PointsOnly, this.service.Lit(Mixed));
            Assert.True(this.path.Hidden);

            this.service.Toggle(Mixed, RouteParts.PathsOnly);
            Assert.Equal(RouteParts.PointsAndPaths, this.service.Lit(Mixed));
            Assert.False(this.path.Hidden);

            // Both off: still tracked, nothing drawn.
            this.service.Toggle(Mixed, RouteParts.PathsOnly);
            this.service.Toggle(Mixed, RouteParts.PointsOnly);
            Assert.Equal(Nothing, this.service.Lit(Mixed));
            Assert.True(this.point.Hidden && this.path.Hidden);

            this.service.Toggle(Mixed, RouteParts.PathsOnly);
            Assert.Equal(RouteParts.PathsOnly, this.service.Lit(Mixed));

            // Tracked again: from the setting.
            this.tracker.RemoveAchievement(Mixed);
            this.service.Update();
            Assert.Empty(this.service.Choices);
            Assert.False(this.point.Hidden || this.path.Hidden);
            this.tracker.TrackAchievement(Mixed);
            Assert.Equal(RouteParts.PointsOnly, this.service.Lit(Mixed));
        }

        [Fact]
        public void ATrackedRouteTurnedOffInPathing_ASwitchTurnsItBackOn()
        {
            this.mode = PackItemsMode.Tracked;
            this.tracker.TrackAchievement(Mixed);
            _ = this.pathing.TrySetInactive("r.mixed", true);
            Assert.Equal(Nothing, this.service.Lit(Mixed));

            this.service.Toggle(Mixed, RouteParts.PointsOnly);
            Assert.Equal(RouteParts.PointsOnly, this.service.Lit(Mixed));

            _ = this.pathing.TrySetInactive("r.mixed", true);
            Assert.Equal(Nothing, this.service.Lit(Mixed));

            // Dropping it still turns off what Wisp turned on.
            this.service.Toggle(Mixed, RouteParts.PointsOnly);
            this.tracker.RemoveAchievement(Mixed);
            Assert.True(this.pathing.TryGetRawInactive("r.mixed", out var inactive) && inactive);
        }

        [Fact]
        public void LeaveAloneShowsAndSwitchesNothing()
        {
            this.service.Toggle(Mixed, RouteParts.PointsOnly);
            this.mode = PackItemsMode.LeaveAlone;
            this.service.Update();
            Assert.False(this.path.Hidden);
            Assert.Equal(Nothing, this.service.Lit(Mixed));

            this.service.Toggle(Sharing, RouteParts.PointsOnly);
            Assert.False(this.hunt.IsRevealed(Sharing));
        }

        [Fact]
        public void RestoreAllAndPathingGoneBothPutEverythingBack()
        {
            this.service.Toggle(Mixed, RouteParts.PointsOnly);
            this.service.RestoreAll();
            Assert.False(this.path.Hidden);

            this.service.Update();
            Assert.True(this.path.Hidden);
            this.pathing.Available = false;
            this.service.Update();
            Assert.False(this.path.Hidden);
        }

        [Fact]
        public void ChangedIsRaisedOncePerChoice()
        {
            var changed = 0;
            this.service.Changed += () => changed++;

            this.service.Toggle(Mixed, RouteParts.PointsOnly);
            this.service.Toggle(Mixed, RouteParts.PathsOnly);
            this.tracker.RemoveAchievement(Sharing);
            Assert.Equal(2, changed);
        }

        [Fact]
        public void LoadIgnoresAValueItDoesntKnow()
        {
            this.service.Load(new Dictionary<int, RouteParts> { [Mixed] = (RouteParts)8, [Sharing] = RouteParts.PathsOnly });

            Assert.Equal(RouteParts.PathsOnly, Assert.Single(this.service.Choices).Value);
        }

        private sealed class Item : IPathable
        {
            public Item(string ns, bool isPath)
            {
                this.Namespace = ns;
                this.IsPath = isPath;
            }

            public string Namespace { get; }

            public bool IsPath { get; }

            public bool Hidden { get; private set; }

            public int Changes { get; private set; }

            public void SetHidden(bool hidden)
            {
                this.Hidden = hidden;
                this.Changes++;
            }
        }

        // 0.31.0: for the usage stats.
        [Fact]
        public void AClickThatShowsARouteOrItsPointsSaysSo()
        {
            var used = new List<UsageAction>();
            this.service.Used += used.Add;

            this.service.Toggle(Mixed, RouteParts.PathsOnly);
            Assert.Equal(new[] { UsageAction.RouteByHand }, used);
            this.service.Toggle(Mixed, RouteParts.PointsOnly);
            Assert.Equal(new[] { UsageAction.RouteByHand, UsageAction.PointsShown }, used);
            this.service.Toggle(Mixed, RouteParts.PathsOnly);
            this.service.Toggle(Mixed, RouteParts.PointsOnly);
            Assert.Equal(2, used.Count);
            this.service.Toggle(PointsRoute, RouteParts.PointsOnly);
            Assert.Equal(new[] { UsageAction.RouteByHand, UsageAction.PointsShown }, used.Skip(2));
        }
    }
}
