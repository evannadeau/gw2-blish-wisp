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

        // 0.33.2. A finished step is only ever dropped further, never brought back: that's what Undo is for.
        [Theory]
        [InlineData(RouteKind.None, false, "Confirmed by the API")]
        [InlineData(RouteKind.Trail, false, "Confirmed by the API. Right-click to stop guiding to the trail you're at.")]
        [InlineData(RouteKind.Pin, false, "Confirmed by the API. Right-click to stop guiding to the pin you're at.")]
        [InlineData(RouteKind.None, true, "Confirmed by the API. Wisp no longer guides you to it.")]
        [InlineData(RouteKind.Trail, true, "Confirmed by the API. Right-click to stop guiding to the trail you're at.")]
        public void AFinishedStepsTooltipSaysWhatARightClickDoes(RouteKind here, bool dropped, string expected)
        {
            Assert.Equal(expected, StepProgress.Tooltip(false, 6, confirmed: true, ticked: false, here, dropped));
            Assert.Equal(here == RouteKind.None ? StepProgress.Click.Nothing : StepProgress.Click.Drop, StepProgress.RightClick(false, 6, confirmed: true, ticked: false, here));
        }

        [Theory]
        [InlineData(RouteKind.None, "Not done. Right-click to tick it, and Wisp skips it.", StepProgress.Click.Tick)]
        [InlineData(RouteKind.Trail, "Not done. Right-click to tick it. Wisp then skips it and the trail you're at.", StepProgress.Click.TickAndDrop)]
        [InlineData(RouteKind.Pin, "Not done. Right-click to tick it. Wisp then skips it and the pin you're at.", StepProgress.Click.TickAndDrop)]
        public void TickingAStepAlsoDropsTheTrailThePlayerIsAt(RouteKind here, string tooltip, StepProgress.Click click)
        {
            Assert.Equal(tooltip, StepProgress.Tooltip(false, 6, confirmed: false, ticked: false, here, dropped: false));
            Assert.Equal(click, StepProgress.RightClick(false, 6, confirmed: false, ticked: false, here));
        }

        [Theory]
        [InlineData(RouteKind.None, false, "Ticked by you. Wisp skips it. Right-click to undo.")]
        [InlineData(RouteKind.Trail, false, "Ticked by you. Wisp skips it. Right-click to undo.")]
        [InlineData(RouteKind.Trail, true, "Ticked by you, and Wisp no longer guides you to it. Right-click to undo both.")]
        public void ARightClickOnATickedStepUnticks(RouteKind here, bool dropped, string expected)
        {
            Assert.Equal(expected, StepProgress.Tooltip(false, 6, confirmed: false, ticked: true, here, dropped));
            Assert.Equal(StepProgress.Click.Untick, StepProgress.RightClick(false, 6, confirmed: false, ticked: true, here));
        }

        // A second click in one spot doesn't take the next trail there; at another one it does. A gray step has nothing dropped that counts.
        [Theory]
        [InlineData(true, true, RouteKind.None)]
        [InlineData(true, false, RouteKind.Trail)]
        [InlineData(false, true, RouteKind.Trail)]
        public void WhereAStepHasItsTrailDroppedNothingMoreGoes(bool confirmed, bool atDropped, RouteKind reach)
            => Assert.Equal(reach, StepProgress.Reach(confirmed, RouteKind.Trail, atDropped));

        [Theory]
        [InlineData(false, RouteKind.None, "")]
        [InlineData(false, RouteKind.Trail, "\nTicking also stops the guiding to the trail you're at.")]
        [InlineData(false, RouteKind.Pin, "\nTicking also stops the guiding to the pin you're at.")]
        [InlineData(true, RouteKind.Trail, "")]
        public void TheTickBoxSaysItToo(bool ticked, RouteKind here, string more)
            => Assert.Equal("Wisp skips ticked steps and leads to the next closest one." + more, StepProgress.TickBoxTooltip(ticked, here));

        // Without a match in the game's list, or with the achievement done, nothing changes.
        [Theory]
        [InlineData(true, 6, true, "Confirmed by the API")]
        [InlineData(true, -1, true, "Confirmed by the API")]
        [InlineData(false, -1, false, "Not done. Can't be ticked: no match in the game's list.")]
        [InlineData(true, 6, false, "The achievement is done. The game doesn't say if this step was.")]
        public void WhereNothingCanBeTickedNothingIsOffered(bool done, int bit, bool confirmed, string expected)
        {
            Assert.Equal(expected, StepProgress.Tooltip(done, bit, confirmed, false, RouteKind.Trail, dropped: false));
            Assert.Equal(StepProgress.Click.Nothing, StepProgress.RightClick(done, bit, confirmed, false, RouteKind.Trail));
        }

        // Both colors: only on a step the game confirms, and only while something is dropped for it.
        [Theory]
        [InlineData(true, true, true)]
        [InlineData(true, false, false)]
        [InlineData(false, true, false)]
        public void TheBlueBarNeedsBoth(bool confirmed, bool dropped, bool expected)
            => Assert.Equal(expected, StepProgress.HasBar(confirmed, dropped));
    }
}
