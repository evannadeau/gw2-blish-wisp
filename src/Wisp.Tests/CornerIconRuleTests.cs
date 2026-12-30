using Wisp.Services;
using Xunit;
using Step = Wisp.Services.CornerIconRule.Step;

namespace Wisp.Tests
{
    public class CornerIconRuleTests
    {
        [Theory]
        [InlineData(true, false, Step.None)]   // a loading screen, and Blish hides its icons there
        [InlineData(true, true, Step.Create)]
        [InlineData(false, false, Step.Create)] // Blish shows its icons on loading screens
        [InlineData(false, true, Step.Create)]
        public void A_wanted_icon_is_made_once_Blish_would_show_it(bool blishHides, bool inGame, Step expected)
            => Assert.Equal(expected, CornerIconRule.Next(wanted: true, exists: false, blishHides, inGame));

        [Theory]
        [InlineData(true, false)]
        [InlineData(true, true)]
        [InlineData(false, false)]
        [InlineData(false, true)]
        public void Once_made_it_is_left_to_Blish(bool blishHides, bool inGame)
            => Assert.Equal(Step.None, CornerIconRule.Next(wanted: true, exists: true, blishHides, inGame));

        [Theory]
        [InlineData(true, false)]
        [InlineData(true, true)]
        [InlineData(false, true)]
        public void Turned_off_it_goes_or_is_never_made(bool blishHides, bool inGame)
        {
            Assert.Equal(Step.Remove, CornerIconRule.Next(wanted: false, exists: true, blishHides, inGame));
            Assert.Equal(Step.None, CornerIconRule.Next(wanted: false, exists: false, blishHides, inGame));
        }

        [Fact]
        public void Turned_off_and_on_again_while_loading_it_still_waits()
        {
            Assert.Equal(Step.None, CornerIconRule.Next(true, false, true, false));
            Assert.Equal(Step.None, CornerIconRule.Next(false, false, true, false));
            Assert.Equal(Step.None, CornerIconRule.Next(true, false, true, false));
            Assert.Equal(Step.Create, CornerIconRule.Next(true, false, true, true));
        }
    }
}
