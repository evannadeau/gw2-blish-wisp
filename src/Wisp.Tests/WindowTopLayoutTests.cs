using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // 0.12.16: where each window's first content row really lands, in window pixels (y = 0 is the window's top edge,
    // the title bar is 0 to 40). Computed with the same formulas Blish 1.0.0's WindowBase2 uses, so a change to the
    // panel regions or a pad that brings the empty band back fails here instead of in game.
    public class WindowTopLayoutTests
    {
        private static readonly int[] Compact = PanelRegions.CompactBackground;
        private static readonly int[] Content = PanelRegions.Content;

        [Fact]
        public void BlishAloneLeavesAFortyPixelBandUnderTheTitleBar()
        {
            // What 0.12.15 shipped: ConstructWindow puts the content region at 80, 40 px under the 40 px title bar,
            // however much of the art's top is cropped (it adds back what the crop removes, as Padding.Top).
            Assert.Equal(80, WindowTopLayout.BlishContentTop(Compact[1], Content[1]));
            Assert.Equal(100, WindowTopLayout.BlishContentTop(PanelRegions.Background[1], Content[1]));
        }

        [Fact]
        public void ContentStartsJustUnderTheTitleBar()
        {
            Assert.Equal(40, WindowTopLayout.TitleBarHeight);
            Assert.InRange(WindowTopLayout.ContentTop, WindowTopLayout.TitleBarHeight, WindowTopLayout.TitleBarHeight + 4);
        }

        [Fact]
        public void FlushMovesTheTopUpAndGivesTheRoomToTheContent()
        {
            var blishTop = WindowTopLayout.BlishContentTop(Compact[1], Content[1]);
            var (y, height) = WindowTopLayout.Flush(blishTop, 300);
            Assert.Equal(WindowTopLayout.ContentTop, y);
            // the bottom edge stays where Blish put it
            Assert.Equal(blishTop + 300, y + height);
        }

        [Theory]
        [InlineData(true, 43)]
        [InlineData(false, 42)]
        public void TargetListFirstRow(bool headingShown, int expected)
        {
            Assert.Equal(expected, WindowTopLayout.TargetListFirstRowY(headingShown));
            Assert.True(WindowTopLayout.TargetListFirstRowY(headingShown) <= 45);
        }

        [Fact]
        public void InspectorFirstRow()
        {
            Assert.Equal(43, WindowTopLayout.InspectorFirstRowY);
            Assert.True(WindowTopLayout.InspectorFirstRowY <= 45);
        }

        [Fact]
        public void WispWindowFirstRow()
        {
            // The tab views (Settings menu, Story toolbar, Here header, All search bar) start at the content's top.
            Assert.Equal(42, WindowTopLayout.WispFirstRowY);
            Assert.True(WindowTopLayout.WispFirstRowY <= 45);
        }

        [Theory]
        [InlineData(200)]
        [InlineData(300)]
        [InlineData(531)]
        [InlineData(691)]
        [InlineData(1000)]
        public void TheArtsContentEdgeSitsAtTheTitleBarAtEveryHeight(int windowHeight)
        {
            // The panel art is stretched to the window, but its content edge (y 71 in the texture) always lands on the
            // title bar's bottom, so the flushed content sits on the art's content area, not on its frame.
            var artTop = WindowTopLayout.ArtContentTop(Compact, Content, PanelRegions.TextureHeight, windowHeight);
            Assert.InRange(artTop, WindowTopLayout.TitleBarHeight - 1, WindowTopLayout.ContentTop);
        }
    }
}
