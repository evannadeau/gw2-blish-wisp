using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // 0.12.16: where each window's first content row really lands, in window pixels (y = 0 is the window's top edge,
    // the title bar is 0 to 40). Computed with the same formulas Blish 1.0.0's WindowBase2 uses, so a change to the
    // panel regions or a pad that brings the empty band back fails here instead of in game.
    public class WindowTopLayoutTests
    {
        private static readonly int[] Region = PanelRegions.Background;
        private static readonly int[] Content = PanelRegions.Content;

        // 0.12.17: the intended first content row (title bar 40 + the 20 px inset), with a little slack for the 1 px insets.
        private const int IntendedFirstRow = 60;
        private const int Tolerance = 2;

        [Fact]
        public void BlishAloneLeavesABandUnderTheTitleBar()
        {
            // ConstructWindow puts the content region at 100, 60 px under the 40 px title bar. Cropping 45 px off the
            // art's top (0.12.14 to 0.15.3) only brought that to 80: Blish adds most of the crop back as Padding.Top.
            Assert.Equal(100, WindowTopLayout.BlishContentTop(Region[1], Content[1]));
            Assert.Equal(80, WindowTopLayout.BlishContentTop(Region[1] + 45, Content[1]));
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
            var blishTop = WindowTopLayout.BlishContentTop(Region[1], Content[1]);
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
            var blishTop = WindowTopLayout.BlishContentTop(Region[1], Content[1]);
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
            => (content[0] - Region[0], (Region[0] + Region[2]) - (content[0] + content[2]));

        [Fact]
        public void WispContentLeftIsSixtyTwoFromTheEdge()
        {
            // 0.12.20: operator, "62 px from the window edge" (0.12.19: 65, 0.12.18: 60). Content rectangle on the art
            // (102, 71, 807, 605): 62 px from the left edge, 15 px right of the tab sidebar, 44 px right margin unchanged.
            Assert.Equal(47, WindowTopLayout.WispSidebarRight);
            var rect = WindowTopLayout.ContentRect(WindowTopLayout.WispContentLeft, WindowTopLayout.WispContentRight);
            Assert.Equal(new[] { 102, 71, 807, 605 }, rect);
            var sides = BlishSides(rect);
            Assert.Equal(62, sides.X);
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
                Assert.True(rect[0] >= Region[0] && rect[0] + rect[2] <= Region[0] + Region[2]);
                Assert.Equal(Content[1], rect[1]);
                Assert.Equal(Content[3], rect[3]);
            }
        }

        [Theory]
        [InlineData(200)]
        [InlineData(300)]
        [InlineData(531)]
        [InlineData(691)]
        [InlineData(1100)]
        public void TheArtNeverSticksOutAboveTheTitleBar(int windowHeight)
        {
            // 1100 is the Wisp window's maximum height (AchievementOverviewWindow.MaxWindowSize).
            Assert.InRange(WindowTopLayout.ArtTop(Region, Content, PanelRegions.TextureHeight, windowHeight), 0, WindowTopLayout.TitleBarHeight);
        }

        [Fact]
        public void CroppingTheArtsTopPushesItOutOfTheWindow()
        {
            // What 0.12.14 to 0.15.3 shipped, seen in game: the art started above the title bar.
            var cropped = new[] { Region[0], Region[1] + 45, Region[2], Region[3] - 45 };
            Assert.True(WindowTopLayout.ArtTop(cropped, Content, PanelRegions.TextureHeight, 691) < -20);
        }
    }
}
