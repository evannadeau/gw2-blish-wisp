using System;
using System.Linq;
using System.Numerics;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class TrailPathsTests
    {
        // A point every metre, as packs have them.
        private static Vector3[] Line(float from, float to, float y = 0)
            => Enumerable.Range(0, (int)Math.Abs(to - from) + 1).Select(i => new Vector3(from + (Math.Sign(to - from) * i), y, 9)).ToArray();

        // As in index files before 0.33.2, so that what was dismissed there is still found.
        [Fact]
        public void ASectionKeepsItsEndsAndAPointEvery25Metres()
            => Assert.Equal(new[] { 0f, 25, 50, 75, 90 }, TrailPaths.Sample(Line(0, 90)).Select(p => p.X));

        [Theory]
        [InlineData(1600)]
        [InlineData(6300)]
        [InlineData(6400)]
        [InlineData(20000)]
        [InlineData(20001)]
        public void ALongSectionIsCoveredToItsEnd(int metres)
        {
            var points = TrailPaths.Sample(Line(0, metres));
            var gaps = points.Zip(points.Skip(1), (a, b) => b.X - a.X).ToList();

            Assert.Equal(metres, points.Last().X);
            Assert.InRange(points.Count, 2, TrailPaths.MaxPointsPerSection);
            Assert.InRange(gaps.Max(), 1, Math.Max(25, (metres / 250f) + 1));
        }

        [Fact]
        public void ASectionOfOnePointOrNoneIsNoProblem()
        {
            Assert.Single(TrailPaths.Sample(new[] { new Vector3(1, 2, 3) }));
            Assert.Empty(TrailPaths.Sample(new Vector3[0]));
            Assert.Single(TrailPaths.Of(new[] { new Vector3[0], Line(0, 30) }));
        }

        // Dive Master in Lion's Arch: the way to the goggles is a long section and short ones that go on where it stops.
        [Fact]
        public void SectionsThatGoOnWhereTheLastOneStoppedAreOnePath()
        {
            var paths = TrailPaths.Of(new[] { Line(0, 100), Line(102, 103), Line(120, 200), Line(221, 260) });

            Assert.Equal(new[] { (0f, 200f), (221f, 260f) }, paths.Select(p => (p[0].X, p.Last().X)));
            Assert.Equal(new[] { 0f, 25, 50, 75, 100, 102, 103, 120, 145, 170, 195, 200 }, paths[0].Select(p => p.X));
        }

        // Two ways from one waypoint.
        [Fact]
        public void SectionsThatOnlyStartOrEndTogetherAreTwo()
        {
            Assert.Equal(2, TrailPaths.Of(new[] { Line(0, 100), Line(0, -100) }).Count);
            Assert.Equal(2, TrailPaths.Of(new[] { Line(0, 100), Line(200, 100) }).Count);
        }
    }
}
