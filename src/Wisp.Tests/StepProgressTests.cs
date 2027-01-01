using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class StepProgressTests
    {
        [Theory]
        [InlineData(false, new[] { 0, 4 }, 4, true)]
        [InlineData(false, new[] { 0, 4 }, 3, false)]
        [InlineData(false, null, 0, false)]
        // A row that couldn't be matched to one of the API's steps.
        [InlineData(false, new[] { 0 }, -1, false)]
        public void AnOpenAchievementsStepsAreTheOnesTheGameLists(bool done, int[] bits, int bit, bool expected)
            => Assert.Equal(expected, StepProgress.IsConfirmed(done, bits, bit));

        // The API no longer lists the steps once the whole achievement is done.
        [Theory]
        [InlineData(null, 0)]
        [InlineData(new int[0], 7)]
        [InlineData(new[] { 0 }, 1)]
        [InlineData(null, -1)]
        public void EveryStepOfAFinishedAchievementIsConfirmed(int[] bits, int bit)
            => Assert.True(StepProgress.IsConfirmed(true, bits, bit));

        // A right-click does nothing on a step without a match in the game's list, so its tooltip doesn't offer one.
        [Theory]
        [InlineData(0, "Not done. Right-click to tick it, and Wisp skips it.")]
        [InlineData(-1, "Not done. Can't be ticked: no match in the game's list.")]
        public void AnOpenStepsTooltipSaysWhetherItCanBeTicked(int bit, string expected)
            => Assert.Equal(expected, StepProgress.OpenTooltip(bit));
    }
}
