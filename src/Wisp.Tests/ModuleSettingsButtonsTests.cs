using System.Linq;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // 0.12.22: Blish's Module Settings panel for Wisp has exactly three buttons, each opening a Wisp window tab.
    public class ModuleSettingsButtonsTests
    {
        [Fact]
        public void ThreeButtonsInOrder()
        {
            Assert.Equal(new[] { "Open Settings", "Open Story", "Open Here" }, ModuleSettingsButtons.All.Select(b => b.Label));
        }

        [Fact]
        public void EachButtonOpensItsTab()
        {
            Assert.Equal(
                new[] { MainWindowTabs.Settings, MainWindowTabs.Story, MainWindowTabs.Here },
                ModuleSettingsButtons.All.Select(b => b.Tab));
        }

        [Fact]
        public void EveryTargetIsARealTab()
        {
            Assert.All(ModuleSettingsButtons.All, b => Assert.Contains(b.Tab, MainWindowTabs.Names));
        }
    }
}
