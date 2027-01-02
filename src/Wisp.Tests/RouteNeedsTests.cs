using System.Collections.Generic;
using System.Linq;
using Wisp.Models;
using Wisp.Models.Markers;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // 0.35.0 (docs/PACK-ITEMS-DESIGN.md): which categories a route needs on in Pathing.
    public class RouteNeedsTests
    {
        private const int Arch = 50;
        private const int Lake = 15;
        private const RouteParts Nothing = 0;

        private static readonly Dictionary<int, RouteParts> NoneDone = new Dictionary<int, RouteParts>();

        private static RoutePacks Route(params (string Namespace, bool IsTrail, int MapId, int Bit)[] objectives)
            => new RoutePacks(new AchievementRoute
            {
                Objectives = objectives.Select(o => new AchievementObjective { Namespace = o.Namespace, IsTrail = o.IsTrail, MapId = o.MapId, Bit = o.Bit }).ToList(),
            });

        private static string[] Leaves(RoutePacks route, RouteParts on, Dictionary<int, RouteParts> done = null, params string[] unloaded)
        {
            var needs = route.Choose(ns => !unloaded.Contains(RoutePacks.PackOf(ns))).Needs(on, done ?? NoneDone);
            return route.Namespaces.Where(needs.Has).OrderBy(x => x).ToArray();
        }

        [Fact]
        public void OnlyTheKindsThatAreOn()
        {
            var route = Route(("p.points", false, Arch, -1), ("p.paths", true, Arch, -1), ("p.both", false, Arch, -1), ("p.both", true, Arch, -1));

            Assert.Equal(new[] { "p.both", "p.points" }, Leaves(route, RouteParts.PointsOnly));
            Assert.Equal(new[] { "p.both", "p.paths" }, Leaves(route, RouteParts.PathsOnly));
            Assert.Equal(new[] { "p.both", "p.paths", "p.points" }, Leaves(route, RouteParts.PointsAndPaths));
            Assert.Empty(Leaves(route, Nothing));
        }

        [Fact]
        public void ThePackThatCoversTheMost_AndOthersOnlyForTheRest()
        {
            // other has both maps, legs one map and the steps, tw_guides nothing of its own.
            var route = Route(
                ("other.a", false, Arch, 0), ("other.b", false, Lake, 1), ("other.b", false, Lake, 2),
                ("legs.a", false, Arch, 0), ("legs.a", false, Arch, 3),
                ("tw_guides.a", false, Arch, 0), ("tw_guides.b", false, Lake, 1));

            Assert.Equal(new[] { "legs.a", "other.a", "other.b" }, Leaves(route, RouteParts.PointsOnly));
            Assert.Equal(new[] { "legs.a", "tw_guides.a", "tw_guides.b" }, Leaves(route, RouteParts.PointsOnly, null, "other"));
        }

        [Fact]
        public void PointsAndPathsCanComeFromDifferentPacks()
        {
            var route = Route(("legs.points", false, Arch, 0), ("tw_guides.points", false, Arch, 0), ("tw_guides.paths", true, Arch, -1));

            Assert.Equal(new[] { "legs.points", "tw_guides.paths" }, Leaves(route, RouteParts.PointsAndPaths));
            Assert.Equal(new[] { "legs.points" }, Leaves(route, RouteParts.PointsOnly));
        }

        // The other pack's points are the same spots again.
        [Fact]
        public void ACategoryUsedForItsPathsOnlySaysSo()
        {
            var choice = Route(("legs.points", false, Arch, 0), ("tw_guides.all", false, Arch, 0), ("tw_guides.all", true, Arch, -1)).Choose(_ => true);

            Assert.Equal(RouteParts.PathsOnly, choice.Uses("tw_guides.all"));
            Assert.Equal(RouteParts.PointsOnly, choice.Uses("legs.points"));
            Assert.Equal(Nothing, choice.Uses("reactif.points"));
            Assert.True(choice.LeavesPartOut);
        }

        [Fact]
        public void EqualPacksGoByTheOrder()
        {
            var packs = new[] { "ReActif", "zebra", "aardvark", "tw_guides", "legs", "leag" };
            var route = Route(packs.Select(p => (p + ".x", false, Arch, 0)).ToArray());

            foreach (var gone in new[] { "", "leag", "legs", "tw_guides", "aardvark", "zebra" }.Select((_, i) => new[] { "", "leag", "legs", "tw_guides", "aardvark", "zebra" }.Take(i + 1).ToArray()))
            {
                var expected = new[] { "leag", "legs", "tw_guides", "aardvark", "zebra", "ReActif" }.First(p => !gone.Contains(p));
                Assert.Equal(new[] { expected + ".x" }, Leaves(route, RouteParts.PointsOnly, null, gone));
            }
        }

        [Fact]
        public void AMapThatIsDoneTakesItsCategoriesAway_ButForWhatIsShownThereAgain()
        {
            var route = Route(("p.arch", false, Arch, 0), ("p.lake", false, Lake, 1), ("p.all", false, Arch, 2), ("p.all", false, Lake, 2), ("p.path", true, Arch, -1));

            Assert.Equal(new[] { "p.all", "p.lake" }, Leaves(route, RouteParts.PointsOnly, new Dictionary<int, RouteParts> { [Arch] = Nothing }));
            Assert.Empty(Leaves(route, RouteParts.PointsOnly, new Dictionary<int, RouteParts> { [Arch] = Nothing, [Lake] = Nothing }));
            Assert.Equal(new[] { "p.all", "p.arch" }, Leaves(route, RouteParts.PointsOnly, new Dictionary<int, RouteParts> { [Arch] = RouteParts.PointsOnly, [Lake] = Nothing }));

            // Asked for there, though paths are off everywhere else.
            Assert.Equal(new[] { "p.all", "p.lake", "p.path" }, Leaves(route, RouteParts.PointsOnly, new Dictionary<int, RouteParts> { [Arch] = RouteParts.PathsOnly }));
        }

        [Fact]
        public void RestingIsWhatComesBackWithTheMap()
        {
            var choice = Route(("p.a.arch", false, Arch, 0), ("p.b.lake", false, Lake, 1), ("p.a.path", true, Arch, -1)).Choose(_ => true);
            var needs = choice.Needs(RouteParts.PointsOnly, new Dictionary<int, RouteParts> { [Arch] = Nothing });

            Assert.Equal(new[] { "p", "p.b", "p.b.lake" }, needs.Categories);
            Assert.Equal(new[] { "p.a", "p.a.arch" }, needs.Resting.OrderBy(x => x));
            Assert.Equal(new[] { "p.a.arch" }, needs.RestingLeaves);
            Assert.False(needs.IsSwitchedOff);
            Assert.True(choice.Needs(Nothing, NoneDone).IsSwitchedOff);
        }

        [Fact]
        public void NoPackLoadedIsNotTheSameAsNothingNeeded()
        {
            var route = Route(("p.a", false, Arch, 0));

            Assert.False(route.Choose(_ => false).Needs(RouteParts.PointsOnly, NoneDone).Known);
            Assert.True(route.Choose(_ => true).Needs(RouteParts.PathsOnly, NoneDone).Known);
        }
    }
}
