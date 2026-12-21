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
            // 0.12.21: the band is Blish's two title-bar textures, the same 40 rows a window's title bar shows (from y -11):
        // "titlebar-inactive" (1024 x 64, dark on the left, fading out to the right) and the "window-topright" cap
        // (128 x 64, drawn 16 px past the edge). 0.12.20 cut the left texture off where the cap starts, like WindowBase2,
        // which at a tab's width stops it while still dark: a hard-edged dark box. It is now scaled, whole, into the space
        // left of the cap, so its fade reaches the cap.
        [Fact]
        public void LeftTextureIsScaledWholeIntoTheSpaceLeftOfTheCap()
        {
            var art = HeadingBarLayout.TitleArt(807, 1024, 64, 128, 64);
            Assert.Equal((2, 11, 1022, 40), art.LeftSrc);
            Assert.Equal((0, 0, 807 - 112, 40), art.LeftDest);
        }

        [Fact]
        public void RightCapShowsWhatAWindowShows()
        {
            var art = HeadingBarLayout.TitleArt(807, 1024, 64, 128, 64);
            Assert.Equal((0, 11, 112, 40), art.RightSrc);
            Assert.Equal((807 - 112, 0, 112, 40), art.RightDest);
        }

        [Fact]
        public void NoGapBetweenTheTwoPieces()
        {
            foreach (var width in new[] { 600, 807, 1094 })
            {
                var art = HeadingBarLayout.TitleArt(width, 1024, 64, 128, 64);
                Assert.Equal(art.RightDest.X, art.LeftDest.X + art.LeftDest.W);
                Assert.Equal(width, art.RightDest.X + art.RightDest.W);
            }
        }

        [Fact]
        public void ShortTextureIsNotReadPastItsBottom()
        {
            var art = HeadingBarLayout.TitleArt(807, 1024, 40, 128, 40);
            Assert.Equal(29, art.LeftSrc.H);
            Assert.Equal(29, art.LeftDest.H);
            Assert.Equal(29, art.RightDest.H);
        }

        [Fact]
        public void BarNarrowerThanTheCapKeepsTheCapsRightEnd()
        {
            var art = HeadingBarLayout.TitleArt(50, 1024, 64, 128, 64);
            Assert.Equal((0, 0, 50, 40), art.RightDest);
            Assert.Equal((112 - 50, 11, 50, 40), art.RightSrc);
            Assert.Equal(0, art.LeftDest.W);
        }
    }
}
