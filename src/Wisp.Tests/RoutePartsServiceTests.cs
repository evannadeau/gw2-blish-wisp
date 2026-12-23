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
        private RouteParts setting = RouteParts.PointsAndPaths;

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
            this.service = new RoutePartsService(this.pathing, this.hunt, this.index, () => this.setting);
            this.Load(this.point, this.path, this.otherPath, this.lonePoint);
        }

        private void AddRoute(int id, params (string Namespace, bool IsTrail)[] objectives)
        {
            this.index.Add(id);
            _ = this.index.TryGet(id, out var route);
            route.Objectives.AddRange(objectives.Select(o => new AchievementObjective { Namespace = o.Namespace, IsTrail = o.IsTrail }));
        }

        private void Load(params Item[] items) => this.pathing.Pathables = new PathableSnapshot(items);

        [Fact]
        public void ByDefaultNothingIsHidden()
        {
            this.hunt.Peek(Mixed);
            this.service.Update();

            Assert.All(new[] { this.point, this.path, this.otherPath, this.lonePoint }, i => Assert.Equal(0, i.Changes));
        }

        [Theory]
        [InlineData(RouteParts.PointsOnly, false, true)]
        [InlineData(RouteParts.PathsOnly, true, false)]
        public void OneKind_HidesTheOtherOnlyInTheShownRoute(RouteParts parts, bool pointHidden, bool pathHidden)
        {
            this.setting = parts;
            this.service.Update();
            Assert.False(this.point.Hidden || this.path.Hidden);

            this.hunt.Peek(Mixed);
            this.service.Update();
            Assert.Equal(pointHidden, this.point.Hidden);
            Assert.Equal(pathHidden, this.path.Hidden);
            Assert.Equal(0, this.otherPath.Changes);

            this.hunt.Hide(Mixed);
            this.service.Update();
            Assert.False(this.point.Hidden || this.path.Hidden);
        }

        [Fact]
        public void ARouteWithOneKindAlwaysShows()
        {
            this.setting = RouteParts.PathsOnly;
            this.hunt.Peek(PointsRoute);
            this.service.Update();

            Assert.False(this.service.HasBoth(PointsRoute));
            Assert.False(this.lonePoint.Hidden);
        }

        [Fact]
        public void AMapChangeBringsNewOnes_TheyAreHiddenToo()
        {
            this.setting = RouteParts.PointsOnly;
            this.hunt.Peek(Mixed);
            this.service.Update();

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
        public void TheAchievementsOwnChoiceWins_AndFollowsTheSettingAgainWhenTheSame()
        {
            var changed = 0;
            this.service.Changed += () => changed++;
            this.setting = RouteParts.PointsOnly;
            this.hunt.Peek(Mixed);

            this.service.Set(Mixed, RouteParts.PathsOnly);
            this.service.Update();
            Assert.True(this.point.Hidden);
            Assert.False(this.path.Hidden);
            Assert.Equal(RouteParts.PathsOnly, this.service.Choices[Mixed]);

            this.service.Set(Mixed, RouteParts.PointsOnly);
            this.service.Update();
            Assert.Empty(this.service.Choices);
            Assert.True(this.path.Hidden);
            Assert.False(this.point.Hidden);
            Assert.Equal(2, changed);
        }

        [Fact]
        public void TwoRoutesInOneCategory_ItShowsWhatEitherWants()
        {
            this.setting = RouteParts.PointsOnly;
            this.service.Set(Sharing, RouteParts.PathsOnly);
            this.hunt.Peek(Mixed);
            this.hunt.Peek(Sharing);
            this.service.Update();
            Assert.False(this.point.Hidden || this.path.Hidden);

            this.hunt.Hide(Sharing);
            this.service.Update();
            Assert.True(this.path.Hidden);
        }

        [Fact]
        public void TrackedRoutesFollowTheSettingInTrackedMode()
        {
            this.mode = PackItemsMode.Tracked;
            this.setting = RouteParts.PointsOnly;
            _ = this.tracker.TrackAchievement(Mixed);
            this.service.Update();
            Assert.True(this.path.Hidden);

            this.mode = PackItemsMode.LeaveAlone;
            this.service.Update();
            Assert.False(this.path.Hidden);
        }

        [Fact]
        public void RestoreAllAndPathingGoneBothPutEverythingBack()
        {
            this.setting = RouteParts.PointsOnly;
            this.hunt.Peek(Mixed);
            this.service.Update();
            this.service.RestoreAll();
            Assert.False(this.path.Hidden);

            this.service.Update();
            Assert.True(this.path.Hidden);
            this.pathing.Available = false;
            this.service.Update();
            Assert.False(this.path.Hidden);
        }

        [Fact]
        public void LoadIgnoresAValueItDoesntKnow()
        {
            this.service.Load(new Dictionary<int, RouteParts> { [Mixed] = (RouteParts)8, [Sharing] = RouteParts.PathsOnly });

            Assert.Equal(RouteParts.PointsAndPaths, this.service.Get(Mixed));
            Assert.Equal(RouteParts.PathsOnly, this.service.Get(Sharing));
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
    }
}
