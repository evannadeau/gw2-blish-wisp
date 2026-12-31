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
            var all = GuideSettingKeys.All.Concat(WindowSettingKeys.All).Concat(SettingGroups.General).Concat(SettingGroups.HuntEsc).Concat(SettingGroups.Profiles).ToList();
            Assert.Equal(all.Count, all.Distinct().Count());
        }

        [Fact]
        public void EveryKeyIsInExactlyOneGroup()
        {
            foreach (var key in GuideSettingKeys.All.Concat(WindowSettingKeys.All).Concat(SettingGroups.General).Concat(SettingGroups.HuntEsc).Concat(SettingGroups.Profiles))
            {
                Assert.Contains(SettingGroups.GroupOf(key), SettingGroups.Order);
            }

            Assert.Equal("Target List", SettingGroups.GroupOf("ShowArrowOnGuideHeading"));   // 0.14.0
            Assert.Equal("Target List", SettingGroups.GroupOf("ShowDistanceOnGuideHeading"));
            Assert.Equal("Guide wisp", SettingGroups.GroupOf("GuideToNearest"));
            Assert.Equal("Target List", SettingGroups.GroupOf("ToggleTrackWindow"));
            Assert.Equal("Inspector", SettingGroups.GroupOf("InspectorHideInCombat"));
            Assert.Equal("Hunt & Esc", SettingGroups.GroupOf("EscClosesInspector"));
            Assert.Equal("Profiles", SettingGroups.GroupOf("TargetListPerCharacter"));
            Assert.Equal("General", SettingGroups.GroupOf("ShowCornerIcon"));
            Assert.Equal("General", SettingGroups.GroupOf("SomethingNew"));
            Assert.Null(SettingGroups.GroupOf(null));
        }

        [Fact]
        public void SectionsAreContiguousAndInOrder()
        {
            var keys = new[] { "HereCap", "InspectorTextSize", "EscClosesOverview", "TargetListOverlay", "SomethingNew", "GuideToNearest", "PackItems" };
            var sorted = SettingGroups.Sorted(keys).ToList();
            var groups = sorted.Select(SettingGroups.GroupOf).ToList();
            Assert.Equal(groups.OrderBy(g => Array.IndexOf(SettingGroups.Order, g)), groups);
            Assert.Equal("GuideToNearest", sorted[0]);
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

        // 0.12.16: the left menu. Each group's page lists only its own keys; across the pages every key shows exactly once.
        [Fact]
        public void EveryKeyIsOnExactlyOnePage()
        {
            var keys = GuideSettingKeys.All.Concat(WindowSettingKeys.All).Concat(SettingGroups.General).Concat(SettingGroups.HuntEsc).Concat(SettingGroups.Profiles).Concat(new[] { "SomethingNew" }).ToList();
            var pages = SettingGroups.PresentGroups(keys).SelectMany(g => SettingGroups.KeysIn(keys, g)).ToList();
            Assert.Equal(keys.Count, pages.Count);
            Assert.Equal(keys.OrderBy(k => k), pages.OrderBy(k => k));
            Assert.All(SettingGroups.KeysIn(keys, SettingGroups.HuntEscGroup), k => Assert.Equal(SettingGroups.HuntEscGroup, SettingGroups.GroupOf(k)));
            Assert.Equal("SomethingNew", SettingGroups.KeysIn(keys, SettingGroups.GeneralGroup).Last());
        }

        [Fact]
        public void MenuListsOnlyGroupsThatHaveSettingsInOrder()
        {
            Assert.Equal(SettingGroups.Order, SettingGroups.PresentGroups(GuideSettingKeys.All.Concat(WindowSettingKeys.All).Concat(SettingGroups.General).Concat(SettingGroups.HuntEsc).Concat(SettingGroups.Profiles)));
            Assert.Equal(new[] { SettingGroups.GuideGroup, SettingGroups.HuntEscGroup }, SettingGroups.PresentGroups(new[] { "PackItems", "GuideToNearest" }));
            Assert.Equal(new[] { SettingGroups.GuideGroup }, SettingGroups.PresentGroups(new[] { "HuntMode", "GuideToNearest" }));
        }

        [Fact]
        public void SupportIsLastInTheMenuAndHasNoSettings()
        {
            var keys = GuideSettingKeys.All.Concat(WindowSettingKeys.All).Concat(SettingGroups.General).Concat(SettingGroups.HuntEsc).Concat(SettingGroups.Profiles).ToList();
            var menu = SettingGroups.MenuItems(keys, withSupport: true);

            Assert.Equal(SettingGroups.Order.Concat(new[] { "Support" }), menu);
            Assert.Empty(SettingGroups.KeysIn(keys, SettingGroups.SupportGroup));
            Assert.Equal(SettingGroups.SupportGroup, SettingGroups.ResolveSelected(SettingGroups.SupportGroup, menu));
            Assert.Equal(SettingGroups.GuideGroup, SettingGroups.ResolveSelected(null, menu));
        }

        [Fact]
        public void NoSupportInTheMenuWithoutItsForm()
        {
            Assert.Equal(new[] { SettingGroups.GuideGroup }, SettingGroups.MenuItems(new[] { "GuideToNearest" }, withSupport: false));
        }

        [Fact]
        public void RemembersTheLastGroupWhileItExists()
        {
            var present = SettingGroups.Order;
            Assert.Equal(SettingGroups.GuideGroup, SettingGroups.ResolveSelected(null, present));
            Assert.Equal(SettingGroups.InspectorGroup, SettingGroups.ResolveSelected(SettingGroups.InspectorGroup, present));
            Assert.Equal(SettingGroups.GuideGroup, SettingGroups.ResolveSelected("Gone", present));
            Assert.Null(SettingGroups.ResolveSelected("Gone", new string[0]));
        }

        [Theory]
        [InlineData(400)]
        [InlineData(796)]
        [InlineData(1100)]
        public void MenuFitsTheTabAndLeavesRoomForTheSettings(int tabWidth)
        {
            var menu = SettingGroups.MenuWidth(tabWidth);
            Assert.InRange(menu, 120, 220);
            Assert.True(tabWidth - menu - SettingGroups.MenuGap >= tabWidth / 2);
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

            // 0.19.9: a disable turns Wisp's routes off before the save; closing Blish keeps the records for the next start.
            Assert.Contains("this.huntRevertOnUnload.Value && !this.BlishIsClosing()", source, StringComparison.Ordinal);
            var unload = source.Substring(source.IndexOf("override void Unload()", StringComparison.Ordinal));
            Assert.InRange(unload.IndexOf("RevertAllForUnload()", StringComparison.Ordinal), 0, unload.IndexOf("this.SavePersistentInformation()", StringComparison.Ordinal));

            // 0.21.0: no save before every service has its saved state back.
            var container = File.ReadAllText(Path.Combine(dir.FullName, "Wisp", "Services", "DependencyInjectionContainer.cs"));
            var restored = container.IndexOf(".MarkRestored()", StringComparison.Ordinal);
            Assert.InRange(container.LastIndexOf(".Load(", StringComparison.Ordinal), 0, restored);

            // 0.19.7: the defaults the operator picked.
            var defaults = Regex.Matches(source, "DefineSetting\\(\"([A-Za-z]+)\", ([^,]+),").Cast<Match>().ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
            foreach (var on in new[] { "GuideToNearest", "GuideHideInCombat", "TargetListHideInCombat", "InspectorHideInCombat" })
            {
                Assert.Equal("true", defaults[on]);
            }

            foreach (var off in new[] { "EscClosesTargetList", "HereInTargetList", "ShowArrowOnListItems", "ShowDistance", "HuntRevertOnUnload", "TargetListPerCharacter" })
            {
                Assert.Equal("false", defaults[off]);
            }

            Assert.EndsWith(".TwoLines", defaults["TargetListRowLayout"]);
            Assert.EndsWith(".StoryOrder", defaults["StorySort"]);
            Assert.Equal(50, Wisp.Guide.ScreenWispMath.DefaultBoxPct);
            Assert.Equal(200, Wisp.Guide.ScreenWispMath.DefaultSpritePct);

            var explicitKeys = GuideSettingKeys.All.Concat(WindowSettingKeys.All).Concat(SettingGroups.General).Concat(SettingGroups.HuntEsc).Concat(SettingGroups.Profiles);
            Assert.All(explicitKeys, k => Assert.Contains(k, keys));

            // 0.25.0: gone. Blish keeps what was saved for them, and the Settings tab shows only what this run defines, so a saved
            // value does nothing; a new setting under one of these keys would pick it up.
            Assert.DoesNotContain("LimitAchievements", keys);
            Assert.DoesNotContain("HideInCutscenes", keys);
        }

        [Fact]
        public void HiddenKeysAreOnNoPage()
        {
            Assert.Equal(new[] { "HuntMode", "BitAlignmentValidation", "GuideScreenDiagnostics" }, SettingGroups.Hidden);
            var keys = SettingGroups.HuntEsc.Concat(SettingGroups.Hidden).ToList();
            foreach (var group in SettingGroups.Order)
            {
                Assert.All(SettingGroups.Hidden, k => Assert.DoesNotContain(k, SettingGroups.KeysIn(keys, group)));
            }

            Assert.Equal("PackItems", SettingGroups.KeysIn(keys, SettingGroups.HuntEscGroup).First());
        }
    }
}
