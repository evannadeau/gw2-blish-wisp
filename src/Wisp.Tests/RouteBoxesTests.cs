using System;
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
    // 0.35.0 (docs/PACK-ITEMS-DESIGN.md): the boxes in Pathing follow what's left of a route: one pack, the parts that are on, and the maps
    // that aren't done.
    public class RouteBoxesTests
    {
        private const int Dives = 1;
        private const int Single = 2;
        private const int PathsOnlyRoute = 3;
        private const int Sharing = 4;
        private const int Arch = 50;
        private const int Lake = 15;
        private const RouteParts Nothing = 0;

        private readonly FakePathingBridge pathing = new FakePathingBridge();
        private readonly FakePackIndex index = new FakePackIndex();
        private readonly HashSet<(int Id, int Map)> done = new HashSet<(int, int)>();
        private readonly List<string> log = new List<string>();
        private readonly List<Item> items = new List<Item>();
        private FakeTracker tracker = new FakeTracker();
        private FakeMap mapSource = new FakeMap();
        private HuntService hunt;
        private RoutePartsService service;
        private PackItemsMode mode = PackItemsMode.Tracked;
        private RouteParts setting = RouteParts.PointsOnly;
        private bool known = true;
        private int map = Arch;

        public RouteBoxesTests()
        {
            // Two packs with the same dives; legs has a category per map, and its paths apart.
            this.AddRoute(Dives, ("legs.arch", false, Arch, 0), ("legs.lake", false, Lake, 1), ("legs.path", true, Arch, -1), ("tw_guides.all", false, Arch, 0), ("tw_guides.all", false, Lake, 1), ("tw_guides.all", true, Arch, -1));
            this.AddRoute(Single, ("legs.single", false, Arch, 0), ("legs.single", true, Arch, 0));
            this.AddRoute(PathsOnlyRoute, ("legs.run", true, Arch, -1));
            this.AddRoute(Sharing, ("legs.arch", false, Arch, 5));
            this.pathing.Inactive.UnionWith(new[] { "legs", "legs.arch", "legs.lake", "legs.path", "legs.single", "legs.run", "tw_guides", "tw_guides.all" });
            this.Start();
            this.Go(Arch);
        }

        private void AddRoute(int id, params (string Namespace, bool IsTrail, int MapId, int Bit)[] objectives)
        {
            this.index.Add(id);
            _ = this.index.TryGet(id, out var route);
            route.Objectives.AddRange(objectives.Select(o => new AchievementObjective { Namespace = o.Namespace, IsTrail = o.IsTrail, MapId = o.MapId, Bit = o.Bit }));
        }

        private void Start()
        {
            this.hunt = new HuntService(this.pathing, this.index, this.tracker, this.mapSource, () => this.mode, null, null);
            this.service = new RoutePartsService(this.pathing, this.hunt, this.index, this.tracker, () => this.setting, () => this.map, (id, m) => this.known ? this.done.Contains((id, m)) : (bool?)null, this.log.Add);
        }

        // Blish closes and starts again. older leaves out what 0.34.0 didn't save.
        private void Restart(bool revertFirst = false, bool older = false, Action meanwhile = null)
        {
            var (records, reveals, hand) = (this.hunt.HuntEnabledNamespaces, this.hunt.PackItemsRevealed, this.hunt.RevealedIds);
            var (unticked, choices, doneMaps) = (this.hunt.UntickedAsDone, this.service.Choices, this.service.DoneMaps);
            var tracked = this.tracker.ActiveAchievements.ToList();
            meanwhile?.Invoke();
            this.hunt.Dispose();
            this.tracker = new FakeTracker();
            tracked.ForEach(this.tracker.Restore);
            this.mapSource = new FakeMap();
            this.Start();
            this.service.Load(choices, older ? null : doneMaps);
            this.hunt.Load(records, reveals, revertFirst, hand, older ? null : unticked);
            this.hunt.SettleLastSession();
            this.Go(this.map);
        }

        // Pathing makes new markers for every map.
        private void Go(int mapId)
        {
            this.map = mapId;
            this.items.Clear();

            foreach (var id in new[] { Dives, Single, PathsOnlyRoute, Sharing })
            {
                _ = this.index.TryGet(id, out var route);
                this.items.AddRange(route.Objectives.Where(o => o.MapId == mapId && !this.pathing.Unloaded.Contains(RoutePacks.PackOf(o.Namespace))).Select(o => new Item(o.Namespace, o.IsTrail)));
            }

            this.pathing.Pathables = new PathableSnapshot(this.items.ToArray<IPathable>());
            this.AWhile();
        }

        private void AWhile()
        {
            for (var i = 0; i < 2 * RoutePartsService.LooksPerCheck; i++)
            {
                this.service.Update();
            }
        }

        // The player's own clicks in Pathing.
        private void Tick(string ns) => this.pathing.Inactive.Remove(ns);

        private void Untick(string ns) => this.pathing.Inactive.Add(ns);

        private void AssertOn(params string[] on)
            => Assert.Equal(on.OrderBy(x => x), new[] { "legs", "legs.arch", "legs.lake", "legs.path", "legs.single", "legs.run", "tw_guides", "tw_guides.all" }.Where(this.pathing.IsOn).OrderBy(x => x));

        private string[] Drawn()
            => this.items.Where(i => !i.Hidden && RouteNeeds.WithParents(i.Namespace).All(this.pathing.IsOn)).Select(i => i.Namespace + (i.IsPath ? "/path" : string.Empty)).Distinct().OrderBy(x => x).ToArray();

        [Fact]
        public void TrackingTurnsOnOnePack_AndOnlyThePartsThatAreOn()
        {
            this.tracker.TrackAchievement(Dives);
            this.AssertOn("legs", "legs.arch", "legs.lake");

            this.service.Toggle(Dives, RouteParts.PathsOnly);
            this.AssertOn("legs", "legs.arch", "legs.lake", "legs.path");

            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.AssertOn("legs", "legs.path");

            this.tracker.RemoveAchievement(Dives);
            this.AssertOn();
        }

        [Fact]
        public void TheSettingForTrackedRoutesIsFollowed()
        {
            this.tracker.TrackAchievement(Dives);
            this.setting = RouteParts.PathsOnly;
            this.service.SettingChanged();
            this.AWhile();
            this.AssertOn("legs", "legs.path");
        }

        [Fact]
        public void AMapThatIsDoneIsUnticked_AndTickedWhenItOpensAgain()
        {
            this.tracker.TrackAchievement(Dives);
            this.done.Add((Dives, Arch));
            this.log.Clear();
            this.AWhile();
            this.AssertOn("legs", "legs.lake");
            Assert.Single(this.log, l => l.StartsWith("On map 50, categories switched in Pathing") && l.EndsWith("1 (1 off)"));

            // On another map it stays off: what's done there is remembered.
            this.Go(Lake);
            this.AssertOn("legs", "legs.lake");

            this.done.Add((Dives, Lake));
            this.AWhile();
            this.AssertOn();

            // The daily starts again: each map when the player gets there.
            this.done.Clear();
            this.AWhile();
            this.AssertOn("legs", "legs.lake");
            this.Go(Arch);
            this.AssertOn("legs", "legs.arch", "legs.lake");

            this.tracker.RemoveAchievement(Dives);
            this.AssertOn();
        }

        // Most achievements have one map: nothing of theirs is on then, and the buttons still have to work.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ASingleMapRouteThatIsDoneStillHasItsButtons(bool restart)
        {
            this.tracker.TrackAchievement(Single);
            this.done.Add((Single, Arch));
            this.AWhile();
            this.AssertOn();

            if (restart)
            {
                this.Restart();
                this.AssertOn();
            }

            Assert.Equal(RouteParts.PointsAndPaths, this.service.DoneHere(Single));
            Assert.Equal(Nothing, this.service.Lit(Single));

            this.service.Toggle(Single, RouteParts.PointsOnly);
            Assert.Equal(new[] { "legs.single" }, this.Drawn());
            Assert.Equal(RouteParts.PointsOnly, this.service.Lit(Single));
            Assert.Equal(RouteParts.PointsAndPaths, this.service.DoneHere(Single));
            Assert.Empty(this.service.Choices);
            this.AWhile();
            Assert.Equal(new[] { "legs.single" }, this.Drawn());

            this.service.Toggle(Single, RouteParts.PointsOnly);
            this.AssertOn();
            Assert.Equal(Nothing, this.service.Lit(Single));
            Assert.Equal(RouteParts.PointsAndPaths, this.service.DoneHere(Single));

            this.done.Clear();
            this.AWhile();
            this.AssertOn("legs", "legs.single");
            this.tracker.RemoveAchievement(Single);
            this.AssertOn();
        }

        // Shown by hand, with Pack items Off.
        [Fact]
        public void ARevealedRouteThatIsDoneStillHasItsButtons()
        {
            this.mode = PackItemsMode.Off;
            this.service.Toggle(Single, RouteParts.PointsOnly);
            this.done.Add((Single, Arch));
            this.AWhile();
            this.AssertOn();
            Assert.Equal(RouteParts.PointsAndPaths, this.service.DoneHere(Single));

            this.service.Toggle(Single, RouteParts.PointsOnly);
            Assert.Equal(new[] { "legs.single" }, this.Drawn());
            this.service.Toggle(Single, RouteParts.PointsOnly);
            this.AssertOn();
            Assert.True(this.hunt.IsRevealed(Single));
        }

        [Fact]
        public void PointsOnlyWhereThereAreOnlyPaths_TurnsOnNothingUntilAClick()
        {
            this.tracker.TrackAchievement(PathsOnlyRoute);
            this.AWhile();
            this.AssertOn();
            Assert.Equal(Nothing, this.service.Lit(PathsOnlyRoute));

            this.service.Toggle(PathsOnlyRoute, RouteParts.PathsOnly);
            this.AssertOn("legs", "legs.run");
            Assert.Equal(RouteParts.PathsOnly, this.service.Lit(PathsOnlyRoute));

            this.service.Toggle(PathsOnlyRoute, RouteParts.PathsOnly);
            this.AssertOn();
            this.tracker.RemoveAchievement(PathsOnlyRoute);
            this.AssertOn();
        }

        // Both switches off: the route is still Wisp's, as before, so a click on a done map changes that map only.
        [Fact]
        public void BothPartsOff_AClickOnADoneMapShowsItThereOnly()
        {
            this.Go(Lake);
            this.tracker.TrackAchievement(Dives);
            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.AssertOn();
            var choices = this.service.Choices;

            this.done.Add((Dives, Arch));
            this.Go(Arch);
            Assert.NotEqual(Nothing, this.service.DoneHere(Dives));
            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.AssertOn("legs", "legs.arch");
            Assert.Equal(choices, this.service.Choices);

            this.service.Toggle(Dives, RouteParts.PointsOnly);
            this.AssertOn();
        }

        [Fact]
        public void WhatThePlayerHadOnIsHiddenOneByOne_AndNeverUnticked()
        {
            this.Tick("legs");
            this.Tick("legs.arch");
            this.tracker.TrackAchievement(Dives);
            this.done.Add((Dives, Arch));
            this.AWhile();
            this.AssertOn("legs", "legs.arch", "legs.lake");
            Assert.Empty(this.Drawn());

            this.Restart();
            this.AssertOn("legs", "legs.arch", "legs.lake");
            Assert.Empty(this.Drawn());

            this.tracker.RemoveAchievement(Dives);
            this.AssertOn("legs", "legs.arch");
            this.AWhile();
            Assert.Contains("legs.arch", this.Drawn());
        }

        // While Wisp runs, or while it's off.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TickedAgainInPathing_ItShows_AndItIsThePlayersFromThenOn(bool whileWispIsOff)
        {
            this.tracker.TrackAchievement(Dives);
            this.done.Add((Dives, Arch));
            this.AWhile();
            Assert.Empty(this.Drawn());

            if (whileWispIsOff)
            {
                this.Restart(meanwhile: () => this.Tick("legs.arch"));
            }
            else
            {
                this.Tick("legs.arch");
                this.AWhile();
            }

            Assert.Equal(new[] { "legs.arch" }, this.Drawn());
            Assert.Equal(RouteParts.PointsOnly, this.service.Lit(Dives));

            this.service.Toggle(Dives, RouteParts.PointsOnly);
            Assert.Empty(this.Drawn());
            this.AssertOn("legs", "legs.arch", "legs.lake");
            this.tracker.RemoveAchievement(Dives);
            Assert.True(this.pathing.IsOn("legs.arch"));
        }

        // Wisp unticked its parent too, and turns that on for it.
        [Fact]
        public void TickedAgainUnderAParentThatWispUnticked_ItShows()
        {
            this.tracker.TrackAchievement(Single);
            this.done.Add((Single, Arch));
            this.AWhile();
            this.AssertOn();

            this.Tick("legs.single");
            this.AWhile();
            Assert.Equal(new[] { "legs.single" }, this.Drawn());

            this.tracker.RemoveAchievement(Single);
            this.AssertOn("legs.single");
        }

        [Fact]
        public void WhatThePlayerUntickedStaysOff_WhenItsMapOpensAgain()
        {
            this.tracker.TrackAchievement(Dives);
            this.Untick("legs.arch");
            this.AWhile();
            this.done.Add((Dives, Arch));
            this.AWhile();
            this.done.Clear();
            this.AWhile();
            this.AssertOn("legs", "legs.lake");

            // Also after a start in between.
            this.done.Add((Dives, Arch));
            this.AWhile();
            this.Restart();
            this.done.Clear();
            this.AWhile();
            this.AssertOn("legs", "legs.lake");
        }

        [Fact]
        public void WhatThePlayerUntickedStaysOff_WhenItsPackWasAwayMeanwhile()
        {
            this.tracker.TrackAchievement(Dives);
            this.Untick("legs.arch");
            this.AWhile();
            this.done.Add((Dives, Arch));
            this.AWhile();
            this.Restart();

            this.pathing.Unloaded.Add("legs");
            this.AWhile();
            this.pathing.Unloaded.Clear();
            this.AWhile();
            this.done.Clear();
            this.AWhile();
            Assert.False(this.pathing.IsOn("legs.arch"));
        }

        [Fact]
        public void WhatThePlayerUntickedStaysOff_WhenItsMapWasDoneWhileThePartWasOff()
        {
            this.tracker.TrackAchievement(Dives);
            this.Untick("legs.arch");
            this.setting = RouteParts.PathsOnly;
            this.AWhile();
            this.done.Add((Dives, Arch));
            this.AWhile();
            this.setting = RouteParts.PointsOnly;
            this.AWhile();
            this.Restart();
            this.done.Clear();
            this.AWhile();
            this.AssertOn("legs", "legs.lake");
        }

        // Nothing it needs is known then: that isn't the same as needing nothing.
        [Fact]
        public void WithoutItsPackATrackedRouteIsNotShown()
        {
            this.tracker.TrackAchievement(Single);
            this.pathing.Unloaded.Add("legs");
            this.AWhile();
            Assert.False(this.hunt.IsShownByTracking(Single));
        }

        [Fact]
        public void WhatThePlayerUntickedStaysOff_WhenThePartIsSwitchedOffAndOnByTheSetting()
        {
            this.tracker.TrackAchievement(Dives);
            this.Untick("legs.arch");
            this.setting = RouteParts.PathsOnly;
            this.AWhile();
            this.setting = RouteParts.PointsOnly;
            this.AWhile();
            this.AssertOn("legs", "legs.lake");
        }

        [Fact]
        public void AStartDoesNotTickDoneMapsAgain()
        {
            this.tracker.TrackAchievement(Dives);
            this.done.Add((Dives, Arch));
            this.AWhile();
            this.Go(Lake);
            this.pathing.Sets.Clear();

            this.Restart();
            this.AssertOn("legs", "legs.lake");
            Assert.Empty(this.pathing.Sets);

            // With the routes turned off at the start, too.
            this.Restart(revertFirst: true);
            this.AssertOn("legs", "legs.lake");
            Assert.DoesNotContain(("legs.arch", false), this.pathing.Sets);

            this.done.Clear();
            this.Go(Arch);
            this.AssertOn("legs", "legs.arch", "legs.lake");
        }

        // A daily that reset while Blish was closed, on the map he logs in on.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AMapThatOpenedBeforeTheStartIsTickedAgain(bool revertFirst)
        {
            this.tracker.TrackAchievement(Dives);
            this.done.Add((Dives, Arch));
            this.AWhile();
            this.AssertOn("legs", "legs.lake");

            this.Restart(revertFirst, meanwhile: () => this.done.Clear());
            this.AssertOn("legs", "legs.arch", "legs.lake");
        }

        // The same, but he had unticked it himself before the map was done.
        [Fact]
        public void AMapThatOpenedBeforeTheStartStaysOffIfThePlayerUntickedIt()
        {
            this.tracker.TrackAchievement(Dives);
            this.AWhile();
            this.Untick("legs.arch");
            this.done.Add((Dives, Arch));
            this.AWhile();

            this.Restart(meanwhile: () => this.done.Clear());
            this.AssertOn("legs", "legs.lake");
        }

        // The pack's own box stays on for another route when a map is done. Unticked by the player then, it's off for good.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void APackThePlayerUntickedStaysOffWhenAMapOpens(bool restart)
        {
            this.tracker.TrackAchievement(Dives);
            this.tracker.TrackAchievement(Single);
            this.done.Add((Dives, Arch));
            this.done.Add((Dives, Lake));
            this.AWhile();
            this.Go(Lake);
            this.Go(Arch);
            this.AssertOn("legs", "legs.single");
            this.Untick("legs");
            this.AWhile();

            if (restart)
            {
                this.Restart(meanwhile: () => this.done.Clear());
            }

            this.done.Clear();
            this.AWhile();
            Assert.False(this.pathing.IsOn("legs"));
        }

        // The other way round: Wisp itself turned it off, later, with the other route.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void APackThatWentOffWithAnotherRouteComesBackWhenAMapOpens(bool restart)
        {
            this.tracker.TrackAchievement(Dives);
            this.tracker.TrackAchievement(Single);
            this.done.Add((Dives, Arch));
            this.done.Add((Dives, Lake));
            this.AWhile();
            this.Go(Lake);
            this.Go(Arch);
            this.tracker.RemoveAchievement(Single);
            this.AWhile();
            this.AssertOn();

            if (restart)
            {
                this.Restart();
                this.AssertOn();
            }

            this.done.Clear();
            this.AWhile();
            this.Go(Lake);
            this.AssertOn("legs", "legs.arch", "legs.lake");
        }

        // Until the progress and the map's data are in, a map isn't taken to be open again. But not for ever.
        [Fact]
        public void NotKnownYetKeepsAMapThatWasDone_ForAWhile()
        {
            this.tracker.TrackAchievement(Dives);
            this.done.Add((Dives, Arch));
            this.AWhile();
            this.known = false;
            this.Restart();
            this.AssertOn("legs", "legs.lake");

            for (var i = 0; i < RoutePartsService.ChecksToKnow; i++)
            {
                this.AWhile();
            }

            this.AssertOn("legs", "legs.arch", "legs.lake");
        }

        // 0.34.0 turned on every pack and both parts.
        [Fact]
        public void AfterTheUpdateTheExtraPacksGo_AndWhatThePlayerUntickedStaysOff()
        {
            this.tracker.TrackAchievement(Dives);
            var all = new[] { "legs", "legs.arch", "legs.lake", "legs.path", "tw_guides", "tw_guides.all" };
            this.pathing.Inactive.ExceptWith(all);
            this.Untick("legs.lake");
            var (tracked, choices) = (this.tracker, this.service.Choices);
            this.hunt.Dispose();
            this.Start();
            this.service.Load(choices);
            this.hunt.Load(new Dictionary<int, List<string>> { [Dives] = all.ToList() }, null, false, Array.Empty<int>());
            this.hunt.SettleLastSession();
            this.AWhile();
            this.AssertOn("legs", "legs.arch");

            this.tracker.RemoveAchievement(Dives);
            this.AssertOn();
        }

        // In 0.34.0 the way to see a path once was to untick the other pack. Its pack going off as well would leave nothing.
        [Fact]
        public void AfterTheUpdate_APackThePlayerUntickedWholeIsNotTheOneThatIsKept()
        {
            this.setting = RouteParts.PointsAndPaths;
            this.tracker.TrackAchievement(Dives);
            var held = new[] { "legs", "legs.arch", "legs.lake", "legs.path", "tw_guides", "tw_guides.all" };
            this.pathing.Inactive.UnionWith(held);
            this.Tick("tw_guides");
            this.Tick("tw_guides.all");
            this.hunt.Dispose();
            this.Start();
            this.hunt.Load(new Dictionary<int, List<string>> { [Dives] = held.ToList() }, null, false, Array.Empty<int>());
            this.hunt.SettleLastSession();
            this.AWhile();
            this.AssertOn("tw_guides", "tw_guides.all");
            Assert.Equal(new[] { "tw_guides.all", "tw_guides.all/path" }, this.Drawn());

            // And so at the next start.
            this.Restart();
            this.AssertOn("tw_guides", "tw_guides.all");
            this.tracker.RemoveAchievement(Dives);
            this.AssertOn();
        }

        [Fact]
        public void ItFollowsThePacksPathingHas()
        {
            _ = this.pathing.Unloaded.Add("legs");
            this.tracker.TrackAchievement(Dives);
            this.AssertOn("tw_guides", "tw_guides.all");

            this.pathing.Unloaded.Clear();
            this.AWhile();
            this.AssertOn("legs", "legs.arch", "legs.lake");

            // What's on in a pack that isn't there has no box, and comes back as it was.
            _ = this.pathing.Unloaded.Add("legs");
            this.Untick("legs.lake");
            this.AWhile();
            Assert.True(this.pathing.IsOn("tw_guides.all"));
            this.pathing.Unloaded.Clear();
            this.AWhile();
            this.AssertOn("legs", "legs.arch");

            this.tracker.RemoveAchievement(Dives);
            this.AssertOn();
        }

        // The player took a pack out while Blish was closed: the other one is off because Wisp never needed it.
        [Fact]
        public void APackThatIsGoneAfterAStartIsReplaced()
        {
            this.tracker.TrackAchievement(Dives);
            this.Restart(meanwhile: () => this.pathing.Unloaded.Add("legs"));
            Assert.True(this.pathing.IsOn("tw_guides.all"));
            Assert.Equal(new[] { "tw_guides.all" }, this.Drawn());

            this.Restart(meanwhile: () => this.pathing.Unloaded.Clear());
            this.AssertOn("legs", "legs.arch", "legs.lake");
            this.tracker.RemoveAchievement(Dives);
            this.AssertOn();
        }

        // None of its packs is there at the start, which says nothing about what was applied.
        [Fact]
        public void TrackedWithoutAPack_ItComesOnWhenThePackDoes()
        {
            _ = this.pathing.Unloaded.Add("legs");
            this.tracker.TrackAchievement(Single);
            this.AWhile();
            Assert.Empty(this.hunt.HuntEnabledNamespaces);

            this.pathing.Unloaded.Clear();
            this.AWhile();
            this.AssertOn("legs", "legs.single");
        }

        [Fact]
        public void AnotherRouteKeepsWhatTheyShare_AndItGoesWithThatOne()
        {
            this.tracker.TrackAchievement(Dives);
            this.tracker.TrackAchievement(Sharing);
            this.done.Add((Dives, Arch));
            this.AWhile();
            this.AssertOn("legs", "legs.arch", "legs.lake");
            Assert.Equal(new[] { "legs.arch" }, this.Drawn());

            this.tracker.RemoveAchievement(Sharing);
            this.AssertOn("legs", "legs.lake");

            this.done.Clear();
            this.AWhile();
            this.AssertOn("legs", "legs.arch", "legs.lake");
        }

        // Nothing may be written then, and nothing is lost: it's done once it can.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void WhatCannotBeWrittenIsTriedAgain(bool loading)
        {
            this.tracker.TrackAchievement(Dives);
            this.done.Add((Dives, Arch));
            this.pathing.IsLoading = loading;
            this.pathing.FailSets = !loading;
            this.AWhile();
            this.AssertOn("legs", "legs.arch", "legs.lake");
            Assert.Empty(this.Drawn());

            this.pathing.IsLoading = this.pathing.FailSets = false;
            this.AWhile();
            this.AssertOn("legs", "legs.lake");

            this.done.Clear();
            this.pathing.FailSets = true;
            this.AWhile();
            this.pathing.FailSets = false;
            this.AWhile();
            this.AssertOn("legs", "legs.arch", "legs.lake");
        }

        // Pathing starts loading just after the map changes, and can lose what was written just before.
        [Fact]
        public void NothingIsSwitchedRightAfterAMapChange()
        {
            this.tracker.TrackAchievement(Dives);
            this.AWhile();
            this.done.Add((Dives, Lake));
            this.pathing.Sets.Clear();

            for (var look = 0; look < RoutePartsService.LooksPerCheck; look++)
            {
                this.service.Update();
                this.map = Lake;
            }

            Assert.Empty(this.pathing.Sets);
            this.AWhile();
            Assert.NotEmpty(this.pathing.Sets);
        }

        [Fact]
        public void UntrackingForgetsTheMaps_AndSoDoesFinishingIt()
        {
            this.tracker.TrackAchievement(Dives);
            this.done.Add((Dives, Arch));
            this.AWhile();
            Assert.Equal(new[] { Arch }, this.service.DoneMaps[Dives]);
            Assert.Equal(new[] { "legs.arch" }, this.hunt.UntickedAsDone[Dives]);

            this.tracker.RemoveAchievement(Dives);
            Assert.Empty(this.service.DoneMaps);
            Assert.Empty(this.hunt.UntickedAsDone);

            this.tracker.TrackAchievement(Dives);
            this.AWhile();
            this.Go(Lake);
            this.hunt.RevertForCompletion(Dives);
            this.AWhile();
            Assert.Empty(this.service.DoneMaps);
            Assert.Empty(this.hunt.UntickedAsDone);

            this.done.Clear();
            this.hunt.StartAgain(Dives);
            this.AssertOn("legs", "legs.arch", "legs.lake");
        }

        // The profile says how the boxes go on: one that's on there is the player's, and the rest comes back with the map.
        [Fact]
        public void AfterAProfileSwap_WhatIsOnForADoneMapIsTheProfilesChoice()
        {
            this.tracker.TrackAchievement(Dives);
            this.done.Add((Dives, Arch));
            this.AWhile();

            this.hunt.HoldRoutes();
            _ = this.hunt.ForgetRoutes(new HashSet<string> { "legs", "legs.arch", "legs.lake" }, new[] { "legs.lake" });
            this.AWhile();
            this.Tick("legs.arch");
            this.hunt.ReleaseRoutes();
            this.AWhile();
            Assert.Empty(this.Drawn());
            this.AssertOn("legs", "legs.arch", "legs.lake");

            this.hunt.HoldRoutes();
            _ = this.hunt.ForgetRoutes(new HashSet<string> { "legs", "legs.arch", "legs.lake" }, new[] { "legs.lake", "legs.arch" });
            this.Untick("legs.arch");
            this.hunt.ReleaseRoutes();
            this.AWhile();
            this.done.Clear();
            this.AWhile();
            this.AssertOn("legs", "legs.arch", "legs.lake");
        }

        // A restore turns on what was on before a hide: that isn't the player asking for a done map.
        [Fact]
        public void AHideAndARestoreLeaveADoneMapHidden()
        {
            this.Tick("legs");
            this.Tick("legs.arch");
            this.tracker.TrackAchievement(Dives);
            this.done.Add((Dives, Arch));
            this.AWhile();

            this.Untick("legs");
            this.Untick("legs.arch");
            this.Untick("legs.lake");
            this.hunt.ReapplyAfterHide();
            this.AWhile();
            this.AssertOn("legs", "legs.lake");

            this.Tick("legs.arch");
            this.hunt.DropFromRecords(new[] { "legs", "legs.arch" });
            this.AWhile();
            Assert.Empty(this.Drawn());
            this.tracker.RemoveAchievement(Dives);
            this.AssertOn("legs", "legs.arch");
        }

        // A pack used for its paths only, because another has the points: its points would be the same spots again.
        [Fact]
        public void ThePointsOfAPackUsedForItsPathsAreHidden()
        {
            this.AddRoute(Single, ("legs.single", false, Arch, 0), ("tw_guides.all", false, Arch, 0), ("tw_guides.all", true, Arch, 0));
            this.setting = RouteParts.PointsAndPaths;
            this.tracker.TrackAchievement(Single);
            this.Go(Arch);

            Assert.Equal(new[] { "legs.single", "tw_guides.all/path" }, this.Drawn());
        }

        [Fact]
        public void NothingIsWorkedOutAtMostLooks()
        {
            this.tracker.TrackAchievement(Dives);
            this.AWhile();
            var needs = this.hunt.Needs(Dives);
            this.AWhile();
            Assert.Same(needs, this.hunt.Needs(Dives));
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
