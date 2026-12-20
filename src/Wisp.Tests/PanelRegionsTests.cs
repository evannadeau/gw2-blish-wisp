using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class PanelRegionsTests
    {
        [Fact]
        public void CompactCropsTheTopBandOnly()
        {
            var full = PanelRegions.Background;
            var compact = PanelRegions.CompactBackground;
            Assert.Equal(45, PanelRegions.CompactTopTrim);   // 0.12.15: pad 0
            Assert.Equal(full[0], compact[0]);
            Assert.Equal(full[2], compact[2]);
            Assert.Equal(full[1] + PanelRegions.CompactTopTrim, compact[1]);
            Assert.Equal(full[3] - PanelRegions.CompactTopTrim, compact[3]);
            // the bottom edge of the art is unchanged
            Assert.Equal(full[1] + full[3], compact[1] + compact[3]);
        }

        [Fact]
        public void CompactStaysInsideTheArtAndAboveTheContent()
        {
            var compact = PanelRegions.CompactBackground;
            var content = PanelRegions.Content;
            Assert.True(compact[0] >= 0 && compact[1] >= 0);
            Assert.True(compact[0] + compact[2] <= PanelRegions.TextureWidth);
            Assert.True(compact[1] + compact[3] <= PanelRegions.TextureHeight);
            // content starts CompactTopPad under the cropped top, and still inside the region
            Assert.Equal(PanelRegions.CompactTopPad, content[1] - compact[1]);
            Assert.True(content[1] + content[3] <= compact[1] + compact[3]);
        }
    }
}
