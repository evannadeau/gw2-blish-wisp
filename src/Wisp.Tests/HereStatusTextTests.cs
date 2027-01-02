using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class HereStatusTextTests
    {
        [Fact]
        public void WithPacksKeepsTheGuidedOnlyLine()
        {
            Assert.Equal("Lion's Arch: only guided achievements shown here.", HereStatusText.NoCategory("Lion's Arch", indexReady: true, packsInstalled: true));
        }

        [Fact]
        public void WithoutPacksSaysSoAndRecommendsInstalling()
        {
            var text = HereStatusText.NoCategory("Lion's Arch", indexReady: true, packsInstalled: false);
            Assert.Equal(HereStatusText.NoPacks, text);
            Assert.Contains("No path packs installed", text);
            Assert.Contains("Install", text);
            Assert.DoesNotContain("\u2014", text);   // no em dash
        }

        [Fact]
        public void BeforeTheIndexIsReadySaysThePacksAreBeingRead()
        {
            Assert.Equal("Lion's Arch: still reading your marker packs.", HereStatusText.NoCategory("Lion's Arch", indexReady: false, packsInstalled: false));
        }

        [Fact]
        public void NoPacksTooltipNamesTheMarkersFolder()
        {
            Assert.Contains("markers", HereStatusText.NoPacksTooltip);
            Assert.DoesNotContain("\u2014", HereStatusText.NoPacksTooltip);
        }
    }
}
