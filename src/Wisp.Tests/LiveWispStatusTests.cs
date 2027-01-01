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

        [Fact]
        public void Dots_FollowTheirOwnThing()
        {
            var items = LiveWispStatus.Items(true, true, false);
            Assert.Equal(new[] { "BhudLens", "RTAPI" }, new[] { items[0].Label, items[1].Label });
            Assert.True(items[0].On);
            Assert.False(items[1].On);
            Assert.True(LiveWispStatus.Items(true, true, true)[1].On);
        }

        [Fact]
        public void BhudLens_TellsNotInstalledFromTurnedOff()
        {
            var off = LiveWispStatus.Items(true, false, false)[0];
            var missing = LiveWispStatus.Items(false, false, false)[0];
            Assert.False(off.On);
            Assert.False(missing.On);
            Assert.Contains("turned off", off.Tooltip);
            Assert.Contains("Not installed", missing.Tooltip);
        }

        [Fact]
        public void Note_SaysWhyThe2DOptionsShowUnderWorld()
        {
            Assert.Equal(LiveWispStatus.NoLivePositions, LiveWispStatus.Note(GuideStyle.World, false));
            Assert.Contains("2D wisp and its options", LiveWispStatus.NoLivePositions);
            Assert.Null(LiveWispStatus.Note(GuideStyle.Screen, false));
            Assert.Null(LiveWispStatus.Note(GuideStyle.Screen, true));

            // Only seen on a page that was opened without live positions. Its room is made for the other text.
            Assert.Equal(LiveWispStatus.LiveNow, LiveWispStatus.Note(GuideStyle.World, true));
            Assert.True(LiveWispStatus.LiveNow.Length < LiveWispStatus.NoLivePositions.Length);
        }
    }
}
