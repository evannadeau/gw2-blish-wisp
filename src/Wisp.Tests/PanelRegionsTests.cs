using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class PanelRegionsTests
    {
        [Fact]
        public void RegionsStayInsideTheArt()
        {
            var region = PanelRegions.Background;
            var content = PanelRegions.Content;
            Assert.True(region[0] + region[2] <= PanelRegions.TextureWidth);
            Assert.True(region[1] + region[3] <= PanelRegions.TextureHeight);
            Assert.True(content[1] >= region[1] && content[1] + content[3] <= region[1] + region[3]);
        }

        [Fact]
        public void ClipLeftDropsWhatFallsLeftOfTheWindow()
        {
            // The Wisp window at its default width: the texture at its own size, 40 px out to the left.
            Assert.Equal((0, 984, 40, 984), PanelRegions.ClipLeft(-40, 1024, 1024));

            // Stretched to twice the width, 80 window px are the same 40 texture columns.
            Assert.Equal((0, 1968, 40, 984), PanelRegions.ClipLeft(-80, 2048, 1024));
        }

        [Fact]
        public void ClipLeftLeavesArtInsideTheWindowAlone()
        {
            Assert.Equal((0, 1024, 0, 1024), PanelRegions.ClipLeft(0, 1024, 1024));
            Assert.Equal((12, 500, 0, 1024), PanelRegions.ClipLeft(12, 500, 1024));
        }
    }
}
