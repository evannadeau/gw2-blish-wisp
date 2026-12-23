using System.Linq;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class GuideSettingKeysTests
    {
        [Fact]
        public void Keys_AreUniqueAndNonEmpty()
        {
            Assert.Equal(10, GuideSettingKeys.All.Length);   // 0.12.17: ShowDirectionArrows moved to the Target List group
            Assert.Equal(GuideSettingKeys.All.Length, GuideSettingKeys.All.Distinct().Count());
            Assert.All(GuideSettingKeys.All, k => Assert.False(string.IsNullOrWhiteSpace(k)));
        }

        [Fact]
        public void Split_GuideAndSettingsNeverOverlapAndCoverEverything()
        {
            var all = GuideSettingKeys.All.Concat(new[] { "ShowCornerIcon", "EscClosesOverview", "TargetListTextSize", "HereCap", "StorySort", "ToggleTrackWindow" }).ToList();
            var guide = all.Where(GuideSettingKeys.IsGuide).ToList();
            var settings = all.Where(k => !GuideSettingKeys.IsGuide(k)).ToList();
            Assert.Equal(all.Count, guide.Count + settings.Count);
            Assert.Empty(guide.Intersect(settings));
            Assert.Equal(10, guide.Count);
            Assert.Contains("ShowCornerIcon", settings);
        }

        [Fact]
        public void IsGuide_RejectsNullAndUnknown_AndOrderFollowsList()
        {
            Assert.False(GuideSettingKeys.IsGuide(null));
            Assert.False(GuideSettingKeys.IsGuide("AutoSave"));
            Assert.Equal(-1, GuideSettingKeys.OrderOf("ShowDirectionArrows"));   // 0.12.17: a Target List setting now
            Assert.Equal(0, GuideSettingKeys.OrderOf("GuideToNearest"));
            Assert.Equal(-1, GuideSettingKeys.OrderOf("ShowDistance"));   // 0.12.15: a Target List setting now
            Assert.Equal(-1, GuideSettingKeys.OrderOf("nope"));
            Assert.Equal(GuideSettingKeys.OrderOf("GuideToNearest") + 1, GuideSettingKeys.OrderOf("GuideHideInCombat"));
            Assert.Equal(GuideSettingKeys.OrderOf("GuideStyle") + 1, GuideSettingKeys.OrderOf("GuideLayer"));
            Assert.Equal(-1, GuideSettingKeys.OrderOf("UseNexusFeed"));   // 0.17.4: removed
        }
    }
}
