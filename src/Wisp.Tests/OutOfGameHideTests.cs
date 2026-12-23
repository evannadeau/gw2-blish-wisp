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
            Assert.Equal(Step.None, hide.Update(0.02, true, true, true));
            return hide;
        }

        [Fact]
        public void HidesOnce_AndComesBack()
        {
            var hide = Playing();
            Assert.Equal(Step.Hide, hide.Update(0.02, true, false, true));
            Assert.Equal(Step.None, hide.Update(0.02, true, false, true)); // still fading out
            Assert.Equal(Step.None, hide.Update(0.02, true, false, false));
            Assert.Equal(Step.Show, hide.Update(0.02, true, true, false));
            Assert.Equal(Step.None, hide.Update(0.02, true, true, true));
        }

        // Blish ignores Show() on a window that is still fading out, so it has to wait for the fade to end.
        [Fact]
        public void GameplayBackDuringTheFade_ShowsOnlyOnceItIsGone()
        {
            var hide = Playing();
            hide.Update(0.02, true, false, true);
            Assert.Equal(Step.None, hide.Update(0.02, true, true, true));
            Assert.Equal(Step.None, hide.Update(0.02, true, true, true));
            Assert.Equal(Step.Show, hide.Update(0.02, true, true, false));
            Assert.Equal(Step.None, hide.Update(0.02, true, true, true));
        }

        // Asked to hide while it was fading in, Blish leaves it open.
        [Fact]
        public void StillOpenAfterTheFade_IsHiddenAgain_OrLeftAloneOnceGameplayIsBack()
        {
            var hide = Playing();
            hide.Update(0.02, true, false, true);
            Assert.Equal(Step.Hide, hide.Update(0.6, true, false, true));
            Assert.Equal(Step.None, hide.Update(0.6, true, true, true));
            Assert.Equal(Step.None, hide.Update(0.02, true, true, false)); // closed by the player
        }

        [Fact]
        public void AClosedWindow_StaysClosed()
        {
            var hide = Playing();
            Assert.Equal(Step.None, hide.Update(0.02, true, false, false));
            Assert.Equal(Step.None, hide.Update(0.02, true, true, false));
        }

        [Fact]
        public void Off_NeverHides_ButStillBringsBackWhatItHid()
        {
            var hide = Playing();
            Assert.Equal(Step.None, hide.Update(0.02, false, false, true));
            Assert.Equal(Step.None, hide.Update(0.02, false, true, true));

            hide.Update(0.02, true, false, true);
            hide.Update(0.02, true, false, false);
            Assert.Equal(Step.Show, hide.Update(0.02, false, true, false));
        }

        [Fact]
        public void OpenedOutsideGameplay_IsLeftAlone_AndStaysClosedIfClosedAgain()
        {
            var atCharacterSelect = new OutOfGameHide();
            Assert.Equal(Step.None, atCharacterSelect.Update(0.02, true, false, true));
            Assert.Equal(Step.None, atCharacterSelect.Update(0.02, true, true, true));

            var hide = Playing();
            hide.Update(0.02, true, false, true);
            hide.Update(0.02, true, false, false);
            Assert.Equal(Step.None, hide.Update(0.02, true, false, true));
            Assert.Equal(Step.None, hide.Update(0.02, true, false, false));
            Assert.Equal(Step.None, hide.Update(0.02, true, true, false));
        }
    }
}
