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
    }
}
