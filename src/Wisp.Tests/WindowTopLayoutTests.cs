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

        // 0.12.17: the intended first content row (title bar 40 + the 20 px inset), with a little slack for the 1 px insets.
        private const int IntendedFirstRow = 60;
        private const int Tolerance = 2;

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
            // 0.12.17: one inset like Blish's own Settings window (about 21-24 px in the operator's screenshot); never the
            // old 40 px band.
            Assert.Equal(WindowTopLayout.TitleBarHeight + WindowTopLayout.ContentInset, WindowTopLayout.ContentTop);
            Assert.InRange(WindowTopLayout.ContentInset, 16, 24);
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
        [InlineData(true, 61)]
        [InlineData(false, 60)]
        public void TargetListFirstRow(bool headingShown, int expected)
        {
            Assert.Equal(expected, WindowTopLayout.TargetListFirstRowY(headingShown));
            Assert.InRange(WindowTopLayout.TargetListFirstRowY(headingShown), IntendedFirstRow - Tolerance, IntendedFirstRow + Tolerance);
        }

        [Fact]
        public void InspectorFirstRow()
        {
            Assert.Equal(61, WindowTopLayout.InspectorFirstRowY);
            Assert.InRange(WindowTopLayout.InspectorFirstRowY, IntendedFirstRow - Tolerance, IntendedFirstRow + Tolerance);
        }

        [Fact]
        public void WispWindowFirstRow()
        {
            // The tab views (Settings menu, Story toolbar, Here header, All search bar) start at the content's top.
            // 0.12.18: the Wisp window's top inset matches its side inset (13 px, the 0.12.16 gap off the tab sidebar),
            // not the 20 px the Target List and the Inspector keep.
            Assert.Equal(53, WindowTopLayout.WispFirstRowY);
            Assert.Equal(WindowTopLayout.TitleBarHeight + WindowTopLayout.WispContentInset, WindowTopLayout.WispContentTop);
            // 0.12.19: the sides moved to 18 px off the sidebar; the top stays at 13.
            Assert.Equal(13, WindowTopLayout.WispContentTop - WindowTopLayout.TitleBarHeight);
        }

        [Fact]
        public void WispFlushUsesItsOwnTop()
        {
            var blishTop = WindowTopLayout.BlishContentTop(Compact[1], Content[1]);
            var (y, height) = WindowTopLayout.Flush(blishTop, 300, WindowTopLayout.WispContentTop);
            Assert.Equal(WindowTopLayout.WispContentTop, y);
            Assert.Equal(blishTop + 300, y + height);
        }

        [Fact]
        public void TargetListAndInspectorTopIsUnchanged()
        {
            Assert.Equal(20, WindowTopLayout.ContentInset);
            Assert.Equal(60, WindowTopLayout.ContentTop);
        }

        // 0.12.17: what Blish makes of ContentRect (ConstructWindow: X = content.X - windowRegion.X, right margin =
        // windowRegion.Right - content.Right).
        private static (int X, int RightMargin) BlishSides(int[] content)
            => (content[0] - Compact[0], (Compact[0] + Compact[2]) - (content[0] + content[2]));

        [Fact]
        public void WispContentLeftIsSixtyFiveFromTheEdge()
        {
            // 0.12.19: operator, "make the left edge 65 px from the window edge" (0.12.18: 60). Content rectangle on the art
            // (105, 71, 804, 605): 65 px from the left edge, 18 px right of the tab sidebar, 44 px right margin unchanged.
            Assert.Equal(47, WindowTopLayout.WispSidebarRight);
            var rect = WindowTopLayout.ContentRect(WindowTopLayout.WispContentLeft, WindowTopLayout.WispContentRight);
            Assert.Equal(new[] { 105, 71, 804, 605 }, rect);
            var sides = BlishSides(rect);
            Assert.Equal(65, sides.X);
            Assert.Equal(WindowTopLayout.WispSideInset, sides.X - WindowTopLayout.WispSidebarRight);
            Assert.Equal(44, sides.RightMargin);
        }

        [Fact]
        public void TargetListSidesAreHalved()
        {
            var sides = BlishSides(WindowTopLayout.ContentRect(WindowTopLayout.TargetListContentLeft, WindowTopLayout.TargetListContentRight));
            Assert.Equal((15, 14), sides);
            // rows: 30 px from the left and 60 from the right before (region 30/44 plus the 16 px scroll reserve)
            Assert.Equal(30 / 2, WindowTopLayout.TargetListRowLeftX);
            Assert.Equal(60 / 2, WindowTopLayout.TargetListRowRightInset);
        }

        [Fact]
        public void InspectorSidesAreHalved()
        {
            var sides = BlishSides(WindowTopLayout.ContentRect(WindowTopLayout.InspectorContentLeft, WindowTopLayout.InspectorContentRight));
            Assert.Equal((10, 20), sides);
            // text: 40 px from the left and 48 from the right before (region 30/44, 10 px pad, 14 px scroll allowance)
            Assert.Equal(40 / 2, WindowTopLayout.InspectorTextLeftX);
            Assert.Equal(48 / 2, WindowTopLayout.InspectorTextRightInset);
        }

        [Fact]
        public void SideRectsKeepTheArtsWindowRegion()
        {
            foreach (var rect in new[]
            {
                WindowTopLayout.ContentRect(WindowTopLayout.WispContentLeft, WindowTopLayout.WispContentRight),
                WindowTopLayout.ContentRect(WindowTopLayout.TargetListContentLeft, WindowTopLayout.TargetListContentRight),
                WindowTopLayout.ContentRect(WindowTopLayout.InspectorContentLeft, WindowTopLayout.InspectorContentRight),
            })
            {
                Assert.True(rect[0] >= Compact[0] && rect[0] + rect[2] <= Compact[0] + Compact[2]);
                Assert.Equal(Content[1], rect[1]);
                Assert.Equal(Content[3], rect[3]);
            }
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
