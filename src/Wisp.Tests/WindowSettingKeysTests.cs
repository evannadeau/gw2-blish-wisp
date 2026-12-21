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
            Assert.Equal(20, WindowSettingKeys.All.Length);   // 0.14.0: - ShowDirectionArrows, + 2 guide heading switches; 0.15.0: no Inspector arrow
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
            var other = new[] { "ShowCornerIcon", "EscClosesOverview", "HuntMode", "LimitAchievements", "HereCap", "StorySort", "HereToast" };
            Assert.All(other, k => Assert.False(WindowSettingKeys.IsWindow(k)));
            Assert.True(WindowSettingKeys.IsWindow("InspectorTextSize"));
            // 0.14.0: the old master arrows switch is gone; the heading's two switches sit directly under the heading switch.
            Assert.False(WindowSettingKeys.IsWindow("ShowDirectionArrows"));
            var t = WindowSettingKeys.TargetList;
            var heading = System.Array.IndexOf(t, "TargetListGuideHeading");
            Assert.Equal("ShowArrowOnGuideHeading", t[heading + 1]);
            Assert.Equal("ShowDistanceOnGuideHeading", t[heading + 2]);
            Assert.Contains("ShowArrowOnListItems", t);
            Assert.Contains("ShowDistance", t);
            Assert.DoesNotContain("ShowInspectorArrow", WindowSettingKeys.Inspector);   // 0.15.0: the Inspector has no arrow
            Assert.False(WindowSettingKeys.IsWindow("ShowInspectorArrow"));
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
