using Wisp.Services;
using Xunit;
using Step = Wisp.Services.WindowHold.Step;

namespace Wisp.Tests
{
    public class WindowHoldTests
    {
        private readonly WindowHold hold = new WindowHold();

        [Theory]
        [InlineData(false, false, false, true)] // Blish just started, at character select
        [InlineData(false, false, true, true)]
        [InlineData(false, true, false, true)] // a loading screen or a cutscene
        [InlineData(true, true, true, true)]   // the world map
        [InlineData(true, true, false, false)]
        [InlineData(true, false, true, false)] // the map isn't known yet
        public void Hidden_out_of_gameplay_and_over_the_map(bool inGame, bool positionKnown, bool mapOpen, bool hidden)
            => Assert.Equal(hidden, GameplayRule.MustHide(inGame, positionKnown, mapOpen));

        [Fact]
        public void Opened_at_startup_out_of_gameplay_it_never_shows_until_gameplay_starts()
        {
            Assert.Equal(Step.None, this.hold.Open(mustHide: true));
            Assert.True(this.hold.IsHeld);
            Assert.Equal(Step.None, this.hold.Update(true, visible: false));
            Assert.Equal(Step.Show, this.hold.Update(false, visible: false));
            Assert.False(this.hold.IsHeld);
            Assert.Equal(Step.None, this.hold.Update(false, visible: true));
        }

        [Fact]
        public void Opened_during_gameplay_it_shows_at_once()
        {
            Assert.Equal(Step.Show, this.hold.Open(mustHide: false));
            Assert.False(this.hold.IsHeld);
        }

        [Fact]
        public void An_open_window_is_hidden_and_comes_back()
        {
            Assert.Equal(Step.Hide, this.hold.Update(true, visible: true));
            Assert.True(this.hold.IsHeld);
            Assert.Equal(Step.None, this.hold.Update(true, visible: false));
            Assert.Equal(Step.Show, this.hold.Update(false, visible: false));
        }

        [Fact]
        public void A_window_the_player_closed_stays_closed()
        {
            Assert.Equal(Step.None, this.hold.Update(true, visible: false));
            Assert.False(this.hold.IsHeld);
            Assert.Equal(Step.None, this.hold.Update(false, visible: false));
        }

        // The map opened and closed again within Blish's fade.
        [Fact]
        public void It_comes_back_after_the_fade_when_the_reason_is_gone_before_it_ends()
        {
            Assert.Equal(Step.Hide, this.hold.Update(true, visible: true));
            Assert.Equal(Step.None, this.hold.Update(false, visible: true));
            Assert.True(this.hold.IsHeld);
            Assert.Equal(Step.Show, this.hold.Update(false, visible: false));
        }
    }
}
