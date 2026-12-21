using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // 0.12.18: "Closest to done" fell to one column in 0.12.17. The Wisp window's content got 7 px narrower (left inset
    // 60 -> 67), and at the 900 px minimum width that put the card grid under the two-column threshold.
    public class CardColumnsTests
    {
        private static int WispGridWidth(int windowWidth)
            => windowWidth - WindowTopLayout.WispContentLeft - WindowTopLayout.WispContentRight;

        [Theory]
        [InlineData(WindowTopLayout.WispMinWindowWidth)]
        [InlineData(WindowTopLayout.WispDefaultWindowWidth)]
        [InlineData(WindowTopLayout.WispMaxWindowWidth)]
        public void WispWindowShowsTwoColumnsAtEveryAllowedWidth(int windowWidth)
        {
            Assert.True(CardColumns.ColumnsForGrid(WispGridWidth(windowWidth)) >= 2);
        }

        [Fact]
        public void TheOldSeventeenInsetGaveOneColumnAtMinimumWidth()
        {
            // what 0.12.17 shipped: content 67 px from the left edge
            Assert.Equal(1, CardColumns.ColumnsForGrid(900 - 67 - 44));
        }

        [Fact]
        public void SixtyTwoLeftAtNineHundredIsTwoPxShort()
        {
            // 0.12.20: with content 62 px in, a 900 px window gives a 794 px grid, 766 usable; two columns need 768.
            var usable = CardColumns.UsableWidth(900 - WindowTopLayout.WispContentLeft - WindowTopLayout.WispContentRight);
            Assert.Equal(766, usable);
            Assert.Equal(2, (2 * CardColumns.MinCardWidth) + CardColumns.Gutter - usable);
            Assert.Equal(1, CardColumns.ColumnsFor(usable));
        }

        [Fact]
        public void MinimumWidthIsNineHundredTwo()
        {
            Assert.Equal(902, WindowTopLayout.WispMinWindowWidth);
        }

        [Fact]
        public void MinimumWidthIsTheSmallestWithTwoColumns()
        {
            var grid = WindowTopLayout.WispMinWindowWidth - WindowTopLayout.WispContentLeft - WindowTopLayout.WispContentRight;
            Assert.Equal(2, CardColumns.ColumnsForGrid(grid));
            Assert.Equal(1, CardColumns.ColumnsForGrid(grid - 1));
        }

        [Fact]
        public void UsableWidthTakesTheBorderScrollbarAndGutter()
        {
            Assert.Equal(796 - 8 - 12 - 8, CardColumns.UsableWidth(796));
            Assert.Equal(2, CardColumns.ColumnsFor(768));
            Assert.Equal(1, CardColumns.ColumnsFor(767));
        }
    }
}
