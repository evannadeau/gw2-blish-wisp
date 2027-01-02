using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class CategoryListPlaceTests
    {
        private static readonly Guid Story = Guid.NewGuid();
        private static readonly Guid Fractals = Guid.NewGuid();

        [Fact]
        public void OnlyAnOpenGroupsCategoriesTakeALine()
        {
            var groups = new[] { (Story, (IEnumerable<int>)new[] { 1, 2 }), (Fractals, new[] { 3 }) };

            Assert.Equal(new[] { (Story, (int?)null), (Story, 1), (Story, 2), (Fractals, null) }, CategoryListPlace.Lines(groups, g => g == Story));
        }

        // Lines of 40 px: the list is scrolled so that "c" is the first in view, 10 px of it above the edge.
        [Theory]
        [InlineData("abcdef", 90)]
        [InlineData("acdef", 50)]
        [InlineData("axxbcdef", 170)]
        [InlineData("abdef", 50)]
        [InlineData("f", 0)]
        [InlineData("ab", 90)]
        public void TheFirstLineInViewThatsStillThereStaysWhereItIs(string after, int expected)
        {
            // Each line once: the x's are new ones.
            var lines = after.Select((c, i) => c == 'x' ? $"x{i}" : c.ToString()).ToList();

            Assert.Equal(expected, CategoryListPlace.Offset("abcdef".Select(c => c.ToString()).ToList(), lines, 90, 40));
        }

        [Fact]
        public void AListAtTheTopStaysThere()
            => Assert.Equal(0, CategoryListPlace.Offset(new[] { "b" }, new[] { "a", "b" }, 0, 40));
    }
}
