using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // 0.12.19: the heading box at the top of each Wisp window tab.
    public class HeadingBarLayoutTests
    {
        [Fact]
        public void BandIsAboutFortyPxWithAThinLine()
        {
            Assert.Equal(40, HeadingBarLayout.Height);
            Assert.Equal((39, 1), HeadingBarLayout.Line);
        }

        [Fact]
        public void TitleIsInsetOnTheLeftAndKeepsTheLineClear()
        {
            var box = HeadingBarLayout.TitleBox(800, 0);
            Assert.Equal(HeadingBarLayout.TextInsetX, box.X);
            Assert.Equal(790, box.Width);
            Assert.Equal(39, box.Height);
        }

        [Fact]
        public void TitleLeavesRoomForTheTabsOwnControls()
        {
            Assert.Equal(800 - 10 - 110, HeadingBarLayout.TitleBox(800, 110).Width);
            Assert.Equal(0, HeadingBarLayout.TitleBox(50, 110).Width);
            Assert.Equal(790, HeadingBarLayout.TitleBox(800, -5).Width);
        }

        [Fact]
        public void ControlsAreCentredInTheBand()
        {
            // A 26 px button: 6 px above it and 7 px between it and the line.
            Assert.Equal(6, HeadingBarLayout.CenteredY(26));
            Assert.Equal(9, HeadingBarLayout.CenteredY(20));
            Assert.Equal(0, HeadingBarLayout.CenteredY(60));
        }

        [Fact]
        public void BodyStartsUnderTheBand()
        {
            Assert.True(HeadingBarLayout.BodyTop > HeadingBarLayout.Height);
        }
            // 0.12.21: the band is the left title-bar texture ("titlebar-inactive") alone, across the full width, showing the
        // same 40 rows a window's title bar shows (drawn from y -11, x -2). 0.12.20 also drew the right cap
        // ("window-topright"), which is the window's top-right frame corner: inside a tab it read as a second box.
        // The texture sizes here are made up; the real ones are read at run time.
        [Fact]
        public void ArtShowsTheSameRowsAsAWindowTitleBar()
        {
            var art = HeadingBarLayout.TitleArt(800, 1024, 64);
            Assert.Equal((2, 11, 800, 40), art.Src);
            Assert.Equal((0, 0, 800, 40), art.Dest);
        }

        [Fact]
        public void ArtFillsTheWholeBandWithNoRightCap()
        {
            var art = HeadingBarLayout.TitleArt(1094, 1024, 64);
            Assert.Equal(0, art.Dest.X);
            Assert.Equal(1094, art.Dest.W);
        }

        [Fact]
        public void NarrowTextureIsStretchedToTheBarWidth()
        {
            var art = HeadingBarLayout.TitleArt(1400, 1024, 64);
            Assert.Equal(1022, art.Src.W);
            Assert.Equal(1400, art.Dest.W);
        }

        [Fact]
        public void ShortTextureIsNotReadPastItsBottom()
        {
            var art = HeadingBarLayout.TitleArt(800, 1024, 40);
            Assert.Equal(29, art.Src.H);
            Assert.Equal(29, art.Dest.H);
        }

        [Fact]
        public void ZeroWidthDrawsNothing()
        {
            var art = HeadingBarLayout.TitleArt(0, 1024, 64);
            Assert.Equal(0, art.Dest.W);
            Assert.Equal(0, art.Src.W);
        }
    }
}
