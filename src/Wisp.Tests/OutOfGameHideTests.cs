using Wisp.Services;
using Xunit;
using Step = Wisp.Services.OutOfGameHide.Step;

namespace Wisp.Tests
{
    public class OutOfGameHideTests
    {
        private static OutOfGameHide Playing()
        {
            var hide = new OutOfGameHide();
            Assert.Equal(Step.None, hide.Update(true, true, true));
            return hide;
        }

        [Fact]
        public void HidesOnce_AndComesBack()
        {
            var hide = Playing();
            Assert.Equal(Step.Hide, hide.Update(true, false, true));
            Assert.Equal(Step.None, hide.Update(true, false, true)); // still fading out
            Assert.Equal(Step.None, hide.Update(true, false, false));
            Assert.Equal(Step.Show, hide.Update(true, true, false));
            Assert.Equal(Step.None, hide.Update(true, true, true));
        }

        [Fact]
        public void ComesBack_WhenGameplayResumesDuringTheFade()
        {
            var hide = Playing();
            hide.Update(true, false, true);
            Assert.Equal(Step.Show, hide.Update(true, true, true));
        }

        [Fact]
        public void AClosedWindow_StaysClosed()
        {
            var hide = Playing();
            Assert.Equal(Step.None, hide.Update(true, false, false));
            Assert.Equal(Step.None, hide.Update(true, true, false));
        }

        [Fact]
        public void Off_NeverHides_ButStillBringsBackWhatItHid()
        {
            var hide = Playing();
            Assert.Equal(Step.None, hide.Update(false, false, true));
            Assert.Equal(Step.None, hide.Update(false, true, true));

            hide.Update(true, false, true);
            hide.Update(true, false, false);
            Assert.Equal(Step.Show, hide.Update(false, true, false));
        }

        [Fact]
        public void OpenedOutsideGameplay_IsLeftAlone_AndStaysClosedIfClosedAgain()
        {
            var atCharacterSelect = new OutOfGameHide();
            Assert.Equal(Step.None, atCharacterSelect.Update(true, false, true));
            Assert.Equal(Step.None, atCharacterSelect.Update(true, true, true));

            var hide = Playing();
            hide.Update(true, false, true);
            hide.Update(true, false, false);
            Assert.Equal(Step.None, hide.Update(true, false, true));
            Assert.Equal(Step.None, hide.Update(true, false, false));
            Assert.Equal(Step.None, hide.Update(true, true, false));
        }
    }
}
