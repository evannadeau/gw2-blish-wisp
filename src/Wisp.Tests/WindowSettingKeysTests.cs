using System.Linq;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class WindowSettingKeysTests
    {
        [Fact]
        public void KeysAreUniqueAndNonEmpty()
        {
            Assert.Equal(16, WindowSettingKeys.All.Length);
            Assert.Equal(WindowSettingKeys.All.Length, WindowSettingKeys.All.Distinct().Count());
            Assert.All(WindowSettingKeys.All, k => Assert.False(string.IsNullOrWhiteSpace(k)));
        }

        [Fact]
        public void NoOverlapWithTheGuideKeys()
        {
            Assert.Empty(WindowSettingKeys.All.Intersect(GuideSettingKeys.All));
        }

        [Fact]
        public void EverythingElseStaysOnSettings()
        {
            var other = new[] { "ShowCornerIcon", "EscClosesOverview", "HuntMode", "LimitAchievements", "HereCap", "StorySort", "HereToast", "ShowDirectionArrows", "ShowDistance" };
            Assert.All(other, k => Assert.False(WindowSettingKeys.IsWindow(k)));
            Assert.True(WindowSettingKeys.IsWindow("InspectorTextSize"));
            Assert.False(WindowSettingKeys.IsWindow(null));
        }

        [Fact]
        public void TheThreeEscOptionsStayTogetherOnSettings()
        {
            Assert.Equal(3, WindowSettingKeys.Escape.Length);
            Assert.All(WindowSettingKeys.Escape, k => Assert.False(WindowSettingKeys.IsWindow(k)));
            Assert.All(WindowSettingKeys.Escape, k => Assert.False(GuideSettingKeys.IsGuide(k)));
            Assert.Contains("TargetListRowLayout", WindowSettingKeys.TargetList);
        }

        [Fact]
        public void EveryKeyIsOnExactlyOneTab()
        {
            var tabs = new[] { GuideSettingKeys.All, WindowSettingKeys.All, WindowSettingKeys.Escape };
            var all = tabs.SelectMany(t => t).ToList();
            Assert.Equal(all.Count, all.Distinct().Count());
        }

        [Fact]
        public void TargetListGroupComesBeforeInspectorGroupAndGroupsMatch()
        {
            var lastTarget = WindowSettingKeys.TargetList.Max(WindowSettingKeys.OrderOf);
            var firstInspector = WindowSettingKeys.Inspector.Min(WindowSettingKeys.OrderOf);
            Assert.True(lastTarget < firstInspector);
            Assert.All(WindowSettingKeys.TargetList, k => Assert.Equal("Target List", WindowSettingKeys.GroupOf(k)));
            Assert.All(WindowSettingKeys.Inspector, k => Assert.Equal("Inspector", WindowSettingKeys.GroupOf(k)));
            Assert.Null(WindowSettingKeys.GroupOf("HereCap"));
        }
    }
}
