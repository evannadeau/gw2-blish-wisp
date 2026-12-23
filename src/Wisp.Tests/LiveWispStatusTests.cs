using System.Linq;
using Wisp.Guide;
using Xunit;

namespace Wisp.Tests
{
    public class LiveWispStatusTests
    {
        [Theory]
        [InlineData("Gw2Sharp", false)]  // Blish's own client
        [InlineData("SomeModule", true)] // a module's client in its place
        [InlineData(null, false)]
        public void OnlyAClientFromOutsideGw2Sharp_IsLive(string assembly, bool live)
            => Assert.Equal(live, LiveWispStatus.IsLiveClient(assembly, "Gw2Sharp"));

        [Theory]
        [InlineData(true, NexusFeedStatus.NotFound, true)]
        [InlineData(false, NexusFeedStatus.Fresh, true)]
        [InlineData(false, NexusFeedStatus.Stale, false)] // our addon is there but RTAPI isn't sending
        [InlineData(false, NexusFeedStatus.NotFound, false)]
        public void Rtapi_IsOn_WhenEitherWaySendsLivePositions(bool liveFromBlish, NexusFeedStatus addon, bool on)
            => Assert.Equal(on, LiveWispStatus.Items(true, true, liveFromBlish, addon).Single(i => i.Label == "RTAPI").On);

        [Fact]
        public void BhudLens_TellsNotInstalledFromTurnedOff()
        {
            var off = LiveWispStatus.Items(true, false, false, NexusFeedStatus.NotFound)[0];
            var missing = LiveWispStatus.Items(false, false, false, NexusFeedStatus.NotFound)[0];
            Assert.False(off.On);
            Assert.False(missing.On);
            Assert.Contains("turned off", off.Tooltip);
            Assert.Contains("Not installed", missing.Tooltip);
        }
    }
}
