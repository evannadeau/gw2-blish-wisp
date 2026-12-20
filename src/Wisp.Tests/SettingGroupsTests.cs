using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class SettingGroupsTests
    {
        [Fact]
        public void KnownListsDoNotOverlap()
        {
            var all = GuideSettingKeys.All.Concat(WindowSettingKeys.All).Concat(SettingGroups.General).Concat(SettingGroups.HuntEsc).ToList();
            Assert.Equal(all.Count, all.Distinct().Count());
        }

        [Fact]
        public void EveryKeyIsInExactlyOneGroup()
        {
            foreach (var key in GuideSettingKeys.All.Concat(WindowSettingKeys.All).Concat(SettingGroups.General).Concat(SettingGroups.HuntEsc))
            {
                Assert.Contains(SettingGroups.GroupOf(key), SettingGroups.Order);
            }

            Assert.Equal("Guide wisp", SettingGroups.GroupOf("ShowDirectionArrows"));
            Assert.Equal("Target List", SettingGroups.GroupOf("ToggleTrackWindow"));
            Assert.Equal("Inspector", SettingGroups.GroupOf("InspectorHideInCombat"));
            Assert.Equal("Hunt & Esc", SettingGroups.GroupOf("EscClosesInspector"));
            Assert.Equal("General", SettingGroups.GroupOf("ShowCornerIcon"));
            Assert.Equal("General", SettingGroups.GroupOf("SomethingNew"));
            Assert.Null(SettingGroups.GroupOf(null));
        }

        [Fact]
        public void SectionsAreContiguousAndInOrder()
        {
            var keys = new[] { "HereCap", "InspectorTextSize", "EscClosesOverview", "TargetListOverlay", "SomethingNew", "ShowDirectionArrows", "HuntMode" };
            var sorted = SettingGroups.Sorted(keys).ToList();
            var groups = sorted.Select(SettingGroups.GroupOf).ToList();
            Assert.Equal(groups.OrderBy(g => Array.IndexOf(SettingGroups.Order, g)), groups);
            Assert.Equal("ShowDirectionArrows", sorted[0]);
            Assert.Equal("SomethingNew", sorted[sorted.IndexOf("HereCap") + 1]);
            Assert.Equal(sorted.Count, sorted.Distinct().Count());
        }

        [Fact]
        public void ListItemSwitchesSitInTheTargetListGroup()
        {
            Assert.Equal("Target List", SettingGroups.GroupOf("ShowArrowOnListItems"));
            Assert.Equal("Target List", SettingGroups.GroupOf("ShowDistance"));
        }

        [Fact]
        public void RowsStayTidyWithArrowAndDistanceHidden()
        {
            // 0.12.16: the arrow slot stays reserved with the arrow hidden, so the name keeps its indent; the distance
            // column still collapses.
            var slot = RowLayout.ArrowSlot(14);
            var single = RowLayout.SingleLine(400, slot, 0, 40, 16, 16);
            Assert.Equal(RowLayout.EdgePad + slot, single.NameX);
            Assert.Equal(0, single.DistanceWidth);
            Assert.Equal(single.ProgressX - 4, single.NameX + single.NameWidth);
            var two = RowLayout.TwoLines(400, slot, 40, 16, 16);
            Assert.Equal(RowLayout.EdgePad + slot, two.DistanceX);
        }

        [Fact]
        public void EveryDefinedSettingGetsASection()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Wisp", "Module.cs")))
            {
                dir = dir.Parent;
            }

            if (dir == null)
            {
                return;
            }

            var source = File.ReadAllText(Path.Combine(dir.FullName, "Wisp", "Module.cs"));
            var keys = Regex.Matches(source, "DefineSetting(?:<[^>]*>)?\\(\\s*\"([A-Za-z]+)\"").Cast<Match>().Select(m => m.Groups[1].Value).ToList();
            Assert.True(keys.Count >= 30);
            Assert.All(keys, k => Assert.Contains(SettingGroups.GroupOf(k), SettingGroups.Order));

            var explicitKeys = GuideSettingKeys.All.Concat(WindowSettingKeys.All).Concat(SettingGroups.General).Concat(SettingGroups.HuntEsc);
            Assert.All(explicitKeys, k => Assert.Contains(k, keys));
        }
    }
}
