using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class StepProgressTests
    {
        [Theory]
        [InlineData(new[] { 0, 4 }, 4, true)]
        [InlineData(new[] { 0, 4 }, 3, false)]
        [InlineData(null, 0, false)]
        // A row that couldn't be matched to one of the API's steps.
        [InlineData(new[] { 0 }, -1, false)]
        public void AnOpenAchievementsStepsAreTheOnesTheGameLists(int[] bits, int bit, bool expected)
            => Assert.Equal(expected, StepProgress.IsConfirmed(false, bits, bit, needed: 5, listed: 5));

        // The API no longer lists the steps once the whole achievement is done.
        [Theory]
        [InlineData(null, 0)]
        [InlineData(new int[0], 4)]
        [InlineData(null, -1)]
        public void EveryStepIsConfirmedOnceAnAchievementThatNeedsThemAllIsDone(int[] bits, int bit)
            => Assert.True(StepProgress.IsConfirmed(true, bits, bit, needed: 5, listed: 5));

        // Twilight's Idol: 4 of 5. Or its record isn't here yet, so nobody knows how many it needs.
        [Theory]
        [InlineData(4, 5)]
        [InlineData(0, 0)]
        [InlineData(0, 5)]
        public void NoStepIsConfirmedWhenTheGameDoesNotSayWhichOnesCounted(int needed, int listed)
            => Assert.False(StepProgress.IsConfirmed(true, null, 0, needed, listed));

        // If the game does list steps, it's right, also when it calls the achievement done.
        [Theory]
        [InlineData(1, true)]
        [InlineData(2, false)]
        public void ListedStepsWinOverDone(int bit, bool expected)
            => Assert.Equal(expected, StepProgress.IsConfirmed(true, new[] { 1 }, bit, needed: 5, listed: 5));

        // A right-click does nothing on a step without a match in the game's list, nor once the achievement is done, so the
        // tooltip doesn't offer one.
        [Theory]
        [InlineData(false, 0, "Not done. Right-click to tick it, and Wisp skips it.")]
        [InlineData(false, -1, "Not done. Can't be ticked: no match in the game's list.")]
        [InlineData(true, 0, "The achievement is done. The game doesn't say if this step was.")]
        [InlineData(true, -1, "The achievement is done. The game doesn't say if this step was.")]
        public void AGrayStepsTooltipSaysWhetherItCanBeTicked(bool done, int bit, string expected)
            => Assert.Equal(expected, StepProgress.GrayTooltip(done, bit));

        [Theory]
        [InlineData(false, 0, true)]
        [InlineData(false, -1, false)]
        [InlineData(true, 0, false)]
        public void AStepCanBeTickedWhileItsAchievementIsOpenAndItHasAMatch(bool done, int bit, bool expected)
            => Assert.Equal(expected, StepProgress.CanTick(done, bit));
    }
}
