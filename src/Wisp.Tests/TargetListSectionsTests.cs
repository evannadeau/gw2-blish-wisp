using System.Linq;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class TargetListSectionsTests
    {
        private static TargetListSections With(bool folded, params int[] forAll)
        {
            var sections = new TargetListSections { Folded = folded };
            sections.Update(true, forAll);
            return sections;
        }

        [Fact]
        public void AllCharactersComesLast_EachPartNearestToDoneFirst()
        {
            var rows = new[]
            {
                new TargetListSections.Row(1, true, 0, "a"),
                new TargetListSections.Row(2, false, 0.2, "b"),
                new TargetListSections.Row(3, false, 0.9, "c"),
                new TargetListSections.Row(4, false, 1, "d"),
                new TargetListSections.Row(5, false, 0.9, "B"),
                new TargetListSections.Row(6, true, 0, "z"),
            };

            Assert.Equal(new int?[] { 5, 3, 1, null, 4, 2, 6 }, With(false, 2, 4, 6).Order(rows));
            Assert.Equal(new int?[] { 5, 3, 1, null, 4, 2, 6 }, With(true, 2, 4, 6).Order(rows));
            Assert.Equal(new int?[] { 4, 5, 3, 2, 1, 6, null }, With(false).Order(rows));
        }

        [Fact]
        public void TheHeading()
        {
            Assert.Equal("> All characters  3  (1 on this map)", With(true, 1).Heading(3, 1));
            Assert.Equal("> All characters  3", With(true, 1).Heading(3, 0));
            Assert.Equal("v All characters  3", With(false, 1).Heading(3, 1));
        }

        [Fact]
        public void FoldingHidesOnlyThoseRows()
        {
            var rows = new[] { 1, 2, 3 };
            var folded = With(true, 2, 3, 9);
            Assert.Equal(new[] { 1 }, rows.Where(folded.IsShown));
            Assert.Equal(2, folded.CountForAll(rows));
            Assert.Equal(24 + 20, folded.Height(rows, 20, 16, 4));
            Assert.Equal((3 * 24) + 20, With(false, 2, 3).Height(rows, 20, 16, 4));
        }

        [Fact]
        public void WithTheSettingOffOrNothingInItThereIsNoSection()
        {
            var sections = With(true, 1, 2);
            sections.Update(false, new[] { 1, 2 });
            Assert.True(sections.IsShown(1));
            Assert.Equal(0, sections.CountForAll(new[] { 1, 2 }));
            Assert.Equal(48, sections.Height(new[] { 1, 2 }, 20, 16, 4));
            Assert.Equal(24, With(true).Height(new[] { 1 }, 20, 16, 4));
        }

        // What it's given comes from every row, folded ones too.
        [Fact]
        public void TheClosestCanBeAFoldedOne()
        {
            var folded = With(true, 2);
            var closest = TargetListSections.Closest(new[] { (1, 50d), (2, 10d), (3, 10d) });
            Assert.Equal(2, closest);
            Assert.False(folded.IsShown(closest.Value));
            Assert.Null(TargetListSections.Closest(new (int, double)[0]));
        }
    }
}
