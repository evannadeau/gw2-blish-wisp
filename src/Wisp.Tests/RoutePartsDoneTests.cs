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
    // 0.34.0: with nothing left of an achievement on the map the player is on, its points and paths are hidden there.
    public class RoutePartsDoneTests
    {
        private const int Dives = 1;
        private const int Sharing = 2;
        private const int Arch = 50;
        private const int Lake = 15;
        private const RouteParts Nothing = 0;

        private readonly FakePathingBridge pathing = new FakePathingBridge();
        private readonly FakePackIndex index = new FakePackIndex();
        private readonly FakeTracker tracker = new FakeTracker();
        private readonly HuntService hunt;
        private readonly RoutePartsService service;
        private readonly HashSet<(int Id, int Map)> done = new HashSet<(int, int)>();
        private PackItemsMode mode = PackItemsMode.Tracked;
        private RouteParts tracked = RouteParts.PointsAndPaths;
        private int map = Arch;
        private int asked;

        private Item point;
        private Item path;

        public RoutePartsDoneTests()
        {
            this.AddRoute(Dives, ("r.dives", false, Arch), ("r.dives", true, Arch), ("r.dives", false, Lake), ("r.dives", true, Lake));
            this.AddRoute(Sharing, ("r.dives", true, Arch));
            this.hunt = new HuntService(this.pathing, this.index, this.tracker, new FakeMap(), () => this.mode, null, null);
            this.service = new RoutePartsService(
                this.pathing,
                this.hunt,
                this.index,
                this.tracker,
                () => this.tracked,
                () => this.map,
                (id, mapId) =>
                {
                    this.asked++;
                    return this.done.Contains((id, mapId));
                });
            this.LoadMap(Arch);
        }

        private void AddRoute(int id, params (string Namespace, bool IsTrail, int Map)[] objectives)
        {
            this.index.Add(id);
            _ = this.index.TryGet(id, out var route);
            route.Objectives.AddRange(objectives.Select(o => new AchievementObjective { Namespace = o.Namespace, IsTrail = o.IsTrail, MapId = o.Map }));
        }

        // Pathing makes new markers for every map.
        private void LoadMap(int mapId)
        {
            this.map = mapId;
            this.point = new Item("r.dives", false);
            this.path = new Item("r.dives", true);
            this.pathing.Pathables = new PathableSnapshot(new[] { this.point, this.path });
        }

        private void AWhile()
        {
            for (var i = 0; i < RoutePartsService.LooksPerCheck; i++)
            {
                this.service.Update();
            }
        }

        private void AssertShows(RouteParts parts)
        {
            Assert.Equal((parts & RouteParts.PointsOnly) == 0, this.point.Hidden);
            Assert.Equal((parts & RouteParts.PathsOnly) == 0, this.path.Hidden);
            Assert.Equal(parts, this.service.Lit(Dives));
        }

        [Fact]
        public void TheLastStepHidesBothOnThisMapOnly()
        {
            this.tracker.TrackAchievement(Dives);
            this.service.Update();
            this.AssertShows(RouteParts.PointsAndPaths);

            this.done.Add((Dives, Arch));
            this.AWhile();
            this.AssertShows(Nothing);
            Assert.Equal(RouteParts.PointsAndPaths, this.service.DoneHere(Dives));

            this.LoadMap(Lake);
            this.service.Update();
            this.AssertShows(RouteParts.PointsAndPaths);
            Assert.Equal(Nothing, this.service.DoneHere(Dives));

            // Back: at the first look, not after a while.
            this.LoadMap(Arch);
            this.service.Update();
            this.AssertShows(Nothing);

            // No choice was made for them.
            Assert.Empty(this.service.Choices);
        }

        [Fact]
        public void AStepThatOpensAgainBringsThemBack()
        {
            this.done.Add((Dives, Arch));
            this.tracker.TrackAchievement(Dives);
            this.service.Update();
            this.AssertShows(Nothing);

            this.done.Clear();
            this.AWhile();
            this.AssertShows(RouteParts.PointsAndPaths);
        }

        [Fact]
        public void AClickShowsOnePartAgainHere_AndHidesItAgain()
        {
            this.tracked = RouteParts.PointsOnly;
            this.done.Add((Dives, Arch));
            this.done.Add((Dives, Lake));
            this.tracker.TrackAchievement(Dives);
            this.service.Update();

            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.AssertShows(RouteParts.PointsOnly);
            Assert.Empty(this.service.Choices);

            this.AWhile();
            this.AssertShows(RouteParts.PointsOnly);

            this.LoadMap(Lake);
            this.service.Update();
            this.AssertShows(Nothing);

            this.LoadMap(Arch);
            this.service.Update();
            this.AssertShows(RouteParts.PointsOnly);

            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.AssertShows(Nothing);
            Assert.Empty(this.service.Choices);
            Assert.True(this.hunt.IsTrackedRoute(Dives));
        }

        // Paths are off for tracked routes: here they show anyway, and no other map changes.
        [Fact]
        public void AClickOnAPartThatIsOffForTrackedRoutesShowsItHereOnly()
        {
            this.tracked = RouteParts.PointsOnly;
            this.done.Add((Dives, Arch));
            this.tracker.TrackAchievement(Dives);
            this.service.Update();

            this.service.Toggle(Dives, RouteParts.PathsOnly);
            this.AssertShows(RouteParts.PathsOnly);
            Assert.Empty(this.service.Choices);

            this.LoadMap(Lake);
            this.service.Update();
            this.AssertShows(RouteParts.PointsOnly);

            this.LoadMap(Arch);
            this.service.Update();
            this.AssertShows(RouteParts.PathsOnly);

            this.service.Toggle(Dives, RouteParts.PathsOnly);
            this.AssertShows(Nothing);
            Assert.Empty(this.service.Choices);
        }

        [Fact]
        public void ARouteThatIsNotShownIsShownByAClickAndGoneAfterTheNext()
        {
            this.mode = PackItemsMode.Off;
            this.done.Add((Dives, Arch));
            this.service.Update();
            Assert.Equal(Nothing, this.service.Lit(Dives));

            this.service.Toggle(Dives, RouteParts.PointsOnly);
            Assert.True(this.hunt.IsRevealed(Dives));
            this.AssertShows(RouteParts.PointsOnly);

            // The other part too, and then only the first off: the route stays on for the other.
            this.service.Toggle(Dives, RouteParts.PathsOnly);
            this.AssertShows(RouteParts.PointsAndPaths);
            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.AssertShows(RouteParts.PathsOnly);

            this.service.Toggle(Dives, RouteParts.PathsOnly);
            Assert.False(this.hunt.IsRevealed(Dives));
            Assert.Equal(Nothing, this.service.Lit(Dives));
            Assert.Empty(this.service.Choices);
        }

        // Once it's switched on or off where it isn't done, it's no longer the first click's to take back.
        [Fact]
        public void ARouteSwitchedOnForAllMapsSinceStaysOn()
        {
            this.mode = PackItemsMode.Off;
            this.done.Add((Dives, Arch));
            this.service.Toggle(Dives, RouteParts.PointsOnly);

            this.LoadMap(Lake);
            this.service.Update();
            this.service.Toggle(Dives, RouteParts.PointsOnly);
            Assert.False(this.hunt.IsRevealed(Dives));
            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.AssertShows(RouteParts.PointsOnly);

            this.LoadMap(Arch);
            this.service.Update();
            this.AssertShows(RouteParts.PointsOnly);
            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.AssertShows(Nothing);
            Assert.True(this.hunt.IsRevealed(Dives));
        }

        // Two maps that are done: only the click that switched the route on can be taken back.
        [Fact]
        public void OnlyTheLastClickThatSwitchedItOnIsTakenBack()
        {
            this.tracker.TrackAchievement(Dives);
            this.done.Add((Dives, Arch));
            this.done.Add((Dives, Lake));
            _ = this.pathing.TrySetInactive("r.dives", true);
            this.service.Update();
            this.service.Toggle(Dives, RouteParts.PointsOnly);

            _ = this.pathing.TrySetInactive("r.dives", true);
            this.LoadMap(Lake);
            this.service.Update();
            this.service.Toggle(Dives, RouteParts.PointsOnly);

            this.LoadMap(Arch);
            this.service.Update();
            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.AssertShows(Nothing);
            Assert.Equal(RouteParts.PointsOnly, this.service.Choices[Dives]);

            this.LoadMap(Lake);
            this.service.Update();
            this.AssertShows(RouteParts.PointsOnly);
        }

        // Tracked since, or Pack items set to Tracked: then it's on because of that, and a click on this map can't end it for the others.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ARouteThatIsTrackedSinceStaysOn(bool trackedFirst)
        {
            this.mode = PackItemsMode.Off;
            this.done.Add((Dives, Arch));

            if (trackedFirst)
            {
                this.tracker.TrackAchievement(Dives);
            }

            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.AssertShows(RouteParts.PointsOnly);

            this.mode = PackItemsMode.Tracked;
            this.hunt.ModeChanged(PackItemsMode.Off, PackItemsMode.Tracked);

            if (!trackedFirst)
            {
                this.tracker.TrackAchievement(Dives);
            }

            this.service.Update();
            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.AssertShows(Nothing);

            this.LoadMap(Lake);
            this.service.Update();
            this.AssertShows(RouteParts.PointsOnly);
        }

        [Fact]
        public void ATrackedRouteWithBothPartsOffShowsHereOnly()
        {
            this.tracker.TrackAchievement(Dives);
            this.LoadMap(Lake);
            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.service.Toggle(Dives, RouteParts.PathsOnly);
            this.AssertShows(Nothing);
            var choices = this.service.Choices.ToList();

            this.done.Add((Dives, Arch));
            this.LoadMap(Arch);
            this.service.Update();
            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.AssertShows(RouteParts.PointsOnly);
            Assert.Equal(choices, this.service.Choices);

            this.LoadMap(Lake);
            this.service.Update();
            this.AssertShows(Nothing);

            this.LoadMap(Arch);
            this.service.Update();
            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.AssertShows(Nothing);
            Assert.Equal(choices, this.service.Choices);
        }

        // Tracked, but turned off in Pathing by the player: the click has to switch it on, and the next takes that back.
        [Fact]
        public void ATrackedRouteThatIsOffInPathingGoesOffAgain()
        {
            this.tracker.TrackAchievement(Dives);
            _ = this.pathing.TrySetInactive("r.dives", true);
            this.done.Add((Dives, Arch));
            this.service.Update();
            Assert.Equal(Nothing, this.service.Lit(Dives));

            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.AssertShows(RouteParts.PointsOnly);
            this.service.Toggle(Dives, RouteParts.PointsOnly);

            this.LoadMap(Lake);
            this.service.Update();
            this.AssertShows(Nothing);
        }

        [Fact]
        public void WhatWasShownAgainIsForgottenWhenAStepOpensOrItsDropped()
        {
            this.done.Add((Dives, Arch));
            this.tracker.TrackAchievement(Dives);
            this.service.Update();
            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.AssertShows(RouteParts.PointsOnly);

            this.done.Clear();
            this.AWhile();
            this.AssertShows(RouteParts.PointsAndPaths);
            this.done.Add((Dives, Arch));
            this.AWhile();
            this.AssertShows(Nothing);

            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.tracker.RemoveAchievement(Dives);
            this.tracker.TrackAchievement(Dives);
            this.service.Update();
            this.AssertShows(Nothing);
        }

        // A part the route doesn't have on this map isn't hidden as done, so its button still works for all maps.
        [Fact]
        public void APartThatIsNotOnThisMapIsSwitchedEverywhere()
        {
            _ = this.index.TryGet(Dives, out var route);
            _ = route.Objectives.RemoveAll(o => o.MapId == Arch && o.IsTrail);
            this.done.Add((Dives, Arch));
            this.tracker.TrackAchievement(Dives);
            this.service.Update();
            Assert.Equal(RouteParts.PathsOnly, this.service.Lit(Dives));

            this.service.Toggle(Dives, RouteParts.PathsOnly);
            this.LoadMap(Lake);
            this.service.Update();
            this.AssertShows(RouteParts.PointsOnly);
        }

        [Fact]
        public void AnotherRouteWithWorkLeftKeepsWhatTheyShare()
        {
            this.done.Add((Dives, Arch));
            this.tracker.TrackAchievement(Dives);
            this.tracker.TrackAchievement(Sharing);
            this.service.Update();

            Assert.False(this.path.Hidden);
        }

        [Fact]
        public void LeaveAloneAndUnloadPutThemBack()
        {
            this.done.Add((Dives, Arch));
            this.tracker.TrackAchievement(Dives);
            this.service.Update();
            Assert.True(this.point.Hidden);

            this.mode = PackItemsMode.LeaveAlone;
            this.service.Update();
            Assert.False(this.point.Hidden || this.path.Hidden);

            this.mode = PackItemsMode.Tracked;
            this.service.Update();
            Assert.True(this.point.Hidden);
            this.service.RestoreAll();
            Assert.False(this.point.Hidden || this.path.Hidden);
        }

        // The buttons read what's lit again on this event.
        [Fact]
        public void ItSaysSoOnceWhenThatChanges()
        {
            this.tracker.TrackAchievement(Dives);
            this.service.Update();
            var changes = 0;
            this.service.Changed += () => changes++;

            this.done.Add((Dives, Arch));
            this.AWhile();
            this.AWhile();
            Assert.Equal(1, changes);

            this.done.Clear();
            this.AWhile();
            Assert.Equal(2, changes);
        }

        [Fact]
        public void ItIsNotWorkedOutAtEveryLook()
        {
            this.tracker.TrackAchievement(Dives);
            this.service.Update();
            this.asked = 0;
            this.AWhile();
            this.AWhile();

            Assert.Equal(2, this.asked);
        }

        private RouteParts VisibleOn(int mapId)
        {
            this.LoadMap(mapId);
            this.service.Update();

            if (!this.pathing.TryGetRawInactive("r.dives", out var off) || off)
            {
                return Nothing;
            }

            return (this.point.Hidden ? Nothing : RouteParts.PointsOnly) | (this.path.Hidden ? Nothing : RouteParts.PathsOnly);
        }

        // From whatever the player did before: Show and then Hide on a map that's done leaves the other map as it was, and the buttons say
        // what's visible.
        [Fact]
        public void ShowThenHideOnADoneMapNeverChangesTheOtherMap()
        {
            var random = new System.Random(34);
            this.done.Add((Dives, Arch));
            _ = this.pathing.TrySetInactive("r.dives", true);
            var pairs = 0;

            for (var i = 0; i < 20000; i++)
            {
                var part = random.Next(2) == 0 ? RouteParts.PointsOnly : RouteParts.PathsOnly;

                switch (random.Next(10))
                {
                    case 0:
                        this.tracker.TrackAchievement(Dives);
                        break;
                    case 1:
                        this.tracker.RemoveAchievement(Dives);
                        break;
                    case 2:
                        var old = this.mode;
                        this.mode = old == PackItemsMode.Off ? PackItemsMode.Tracked : PackItemsMode.Off;
                        this.hunt.ModeChanged(old, this.mode);
                        break;
                    case 3:
                        this.tracked = (RouteParts)random.Next(1, 4);
                        break;
                    case 4:
                        _ = this.VisibleOn(Lake);
                        this.service.Toggle(Dives, part);
                        break;
                    case 5:
                        _ = this.VisibleOn(Arch);
                        this.service.Toggle(Dives, part);
                        break;
                    case 6:
                        // In Pathing's own list. A route revealed by hand still counts as on then, on every map.
                        if (this.hunt.IsTrackedRoute(Dives) && !this.hunt.IsRevealed(Dives))
                        {
                            _ = this.pathing.TrySetInactive("r.dives", true);
                        }

                        break;
                    case 7:
                        // A step opens on the map and is done again.
                        _ = this.done.Remove((Dives, Arch));
                        this.LoadMap(Arch);
                        this.AWhile();
                        _ = this.done.Add((Dives, Arch));
                        this.AWhile();
                        break;
                    default:
                        var before = this.VisibleOn(Lake);
                        Assert.True(this.service.Lit(Dives) == before, $"{i}: on the other map the buttons say {this.service.Lit(Dives)}, visible is {before}");
                        var here = this.VisibleOn(Arch);
                        Assert.True(this.service.Lit(Dives) == here, $"{i}: on the done map the buttons say {this.service.Lit(Dives)}, visible is {here}");

                        if ((here & part) != Nothing)
                        {
                            break;
                        }

                        pairs++;
                        this.service.Toggle(Dives, part);
                        Assert.True(this.VisibleOn(Arch) == (here | part), $"{i}: {part} doesn't show after the click");
                        this.service.Toggle(Dives, part);
                        Assert.True(this.VisibleOn(Arch) == here, $"{i}: {part} doesn't go after the second click");
                        Assert.True(this.VisibleOn(Lake) == before, $"{i}: the other map went from {before} to {this.VisibleOn(Lake)} ({this.mode}, tracked {this.tracker.IsBeingTracked(Dives)})");
                        break;
                }
            }

            Assert.True(pairs > 1000);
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

            public void SetHidden(bool hidden) => this.Hidden = hidden;
        }
    }
}
