using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class GuideLineTextTests
    {
        [Theory]
        [InlineData("Dive Master", "Dive Master", true)]
        [InlineData("  dive master ", "Dive Master", true)]
        [InlineData("", "Dive Master", true)]
        [InlineData(null, "Dive Master", true)]
        [InlineData("   ", "Dive Master", true)]
        [InlineData("Vigil Keep", "Dive Master", false)]
        [InlineData("Dive Master II", "Dive Master", false)]
        public void NameRepeatsRule(string objective, string achievement, bool expected)
            => Assert.Equal(expected, GuideLineText.NameRepeats(objective, achievement));

        [Fact]
        public void DecideCoversEveryCase()
        {
            Assert.Equal(RowLineMode.TwoLine, GuideLineText.Decide(false, false, false));
            Assert.Equal(RowLineMode.TwoLine, GuideLineText.Decide(false, true, true));
            Assert.Equal(RowLineMode.Inline, GuideLineText.Decide(true, true, false));
            Assert.Equal(RowLineMode.Inline, GuideLineText.Decide(true, false, true));
            Assert.Equal(RowLineMode.OneLine, GuideLineText.Decide(true, false, false));
        }

        [Fact]
        public void DistanceHonoursTheSetting()
        {
            Assert.Null(GuideLineText.DistanceOrNull(false, "12 m"));
            Assert.Null(GuideLineText.DistanceOrNull(true, " "));
            Assert.Equal("12 m", GuideLineText.DistanceOrNull(true, "12 m"));
            Assert.Equal(" · 12 m", GuideLineText.DistanceSuffix("12 m"));
            Assert.Equal(string.Empty, GuideLineText.DistanceSuffix(null));
        }

        [Fact]
        public void InlineFitsOnlyWithinTheRoom()
        {
            Assert.True(GuideLineText.InlineFits(100, 40, 148));
            Assert.False(GuideLineText.InlineFits(100, 41, 148));
        }

        [Fact]
        public void HeadingTextPinnedAndDistance()
        {
            Assert.Equal("Dive Master", GuideLineText.HeadingName("dive master", " Dive Master"));
            Assert.Equal("Vigil Keep", GuideLineText.HeadingName(" Vigil Keep ", "Dive Master"));
            Assert.Equal(" (pinned) · 12 m", GuideLineText.HeadingSuffix(true, "12 m"));
            Assert.Equal(" · 12 m", GuideLineText.HeadingSuffix(false, "12 m"));
            Assert.Equal(" (pinned)", GuideLineText.HeadingSuffix(true, null));
            Assert.Equal(string.Empty, GuideLineText.HeadingSuffix(false, null));
        }

        [Fact]
        public void TooltipNamesTheAchievementOnlyWhenDifferent()
        {
            Assert.StartsWith("Guiding to: Vigil Keep (Dive Master)", GuideLineText.HeadingTooltip("Vigil Keep", "Dive Master", false));
            Assert.StartsWith("Guiding to: Dive Master.", GuideLineText.HeadingTooltip("Dive Master", "Dive Master", true));
        }
    }
}
