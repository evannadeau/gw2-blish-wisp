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
            // 0.12.20: the band is the GW2 title-bar box (Blish's "titlebar-inactive" + "window-topright" textures), cut the
        // way WindowBase2 shows it in a window's 40 px title bar: textures drawn at y -11, the left piece at x -2, the
        // right cap 16 px past the edge. The textures here are made-up sizes; the real ones are read at run time.
        [Fact]
        public void ArtShowsTheSameRowsAsAWindowTitleBar()
        {
            var art = HeadingBarLayout.TitleArt(800, 1024, 64, 128, 64);
            Assert.Equal((2, 11, art.LeftDest.W, 40), art.LeftSrc);
            Assert.Equal((0, 11, 112, 40), art.RightSrc);
            Assert.Equal(0, art.LeftDest.Y);
            Assert.Equal(40, art.LeftDest.H);
            Assert.Equal((800 - 112, 0, 112, 40), art.RightDest);
        }

        [Fact]
        public void LeftPieceEndsWhereBlishEndsIt()
        {
            // WindowBase2: left width = min(leftW, rightCapX - 2) from x -2; right cap at barWidth - rightW + 16.
            var art = HeadingBarLayout.TitleArt(800, 1024, 64, 128, 64);
            var rightCapX = 800 - 128 + 16;
            Assert.Equal((0, 0, rightCapX - 2 - 2, 40), art.LeftDest);
        }

        [Fact]
        public void NarrowLeftTextureIsStretchedToTheBarWidth()
        {
            // A bar wider than the left texture: the whole texture (less its 2 px) is stretched rather than leaving a gap.
            var art = HeadingBarLayout.TitleArt(1400, 1024, 64, 128, 64);
            Assert.Equal(1022, art.LeftSrc.W);
            Assert.Equal(1400 - 112 - 4, art.LeftDest.W);
        }

        [Fact]
        public void ShortTextureIsNotReadPastItsBottom()
        {
            var art = HeadingBarLayout.TitleArt(800, 1024, 40, 128, 40);
            Assert.Equal(29, art.LeftSrc.H);
            Assert.Equal(29, art.LeftDest.H);
            Assert.Equal(29, art.RightDest.H);
        }

        [Fact]
        public void TinyBarDrawsNothingNegative()
        {
            // Narrower than the right cap: the cap keeps its right end, the left piece is empty.
            var art = HeadingBarLayout.TitleArt(50, 1024, 64, 128, 64);
            Assert.Equal((0, 0, 50, 40), art.RightDest);
            Assert.Equal((112 - 50, 11, 50, 40), art.RightSrc);
            Assert.Equal(0, art.LeftDest.W);
        }
    }
}
