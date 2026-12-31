// 0.12.15: the one Settings tab's sections. Every module setting is shown under exactly one heading, in this order;
// inside a heading the existing display order (GuideSettingKeys / WindowSettingKeys, then the lists below) stands. A
// key this file does not know (a setting added later) lands under General, after the known ones, in collection order.
// Pure (keys only), so the test project compiles it directly. No key moves between SettingCollections.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    public static class SettingGroups
    {
        public const string GuideGroup = "Guide wisp";
        public const string TargetListGroup = WindowSettingKeys.TargetListGroup;
        public const string InspectorGroup = WindowSettingKeys.InspectorGroup;
        public const string GeneralGroup = "General";
        public const string HuntEscGroup = "Hunt & Esc";
        public const string ProfilesGroup = "Profiles"; // 0.21.0

        // 0.30.2: the problem report form (docs/DIAGNOSTICS-DESIGN.md). It has no settings, so it's not in Order.
        public const string SupportGroup = "Support";

        // Section order, top to bottom.
        public static readonly string[] Order = { GuideGroup, TargetListGroup, InspectorGroup, GeneralGroup, HuntEscGroup, ProfilesGroup };

        public static readonly string[] General =
        {
            "ShowCornerIcon",
            "StorySort",
            "HereCap",
            "HereGuidanceFilter",
            "HereToast",
            "HereToastDelaySeconds",
        };

        // 0.12.25: keys still defined (so Blish can read the stored value) but never shown. HuntMode is migrated to
        // PackItems on load and kept for a release; the others are for troubleshooting.
        public static readonly string[] Hidden =
        {
            "HuntMode",
            "BitAlignmentValidation", // 0.19.6: troubleshooting only, set in Blish's settings file
            "GuideScreenDiagnostics", // 0.19.6: same
        };

        public static readonly string[] HuntEsc =
        {
            "PackItems",
            "RouteParts", // 0.20.0
            "AutoUntrackCompleted",
            "HuntRevertOnUnload",
            "EscClosesOverview",
            "EscClosesTargetList",
            "EscClosesInspector",
        };

        // 0.21.0 (docs/PER-CHARACTER-DESIGN.md)
        public static readonly string[] Profiles =
        {
            "TargetListPerCharacter",
        };

        private static IReadOnlyList<string> KeysOf(string group)
            => group == GuideGroup ? GuideSettingKeys.All
            : group == TargetListGroup ? WindowSettingKeys.TargetList
            : group == InspectorGroup ? WindowSettingKeys.Inspector
            : group == HuntEscGroup ? HuntEsc
            : group == ProfilesGroup ? Profiles
            : General;

        // The section a key sits under; never null for a non-null key (unknown keys are General).
        public static string GroupOf(string key)
        {
            if (key == null)
            {
                return null;
            }

            foreach (var group in Order)
            {
                if (group != GeneralGroup && KeysOf(group).Contains(key, StringComparer.Ordinal))
                {
                    return group;
                }
            }

            return GeneralGroup;
        }

        // Sort key: section, then position inside it (unknown keys last, so a stable sort keeps their collection order).
        public static int SortKey(string key)
        {
            var group = GroupOf(key);
            var groupIndex = Array.IndexOf(Order, group);
            var pos = KeysOf(group).ToList().FindIndex(k => string.Equals(k, key, StringComparison.Ordinal));
            return (groupIndex * 1000) + (pos < 0 ? 999 : pos);
        }

        // The keys in display order (stable for ties).
        public static IEnumerable<string> Sorted(IEnumerable<string> keys) => keys.OrderBy(SortKey);

        // 0.12.16: the Settings tab is a left menu of these groups (like Blish's own Settings window) and a page on the
        // right showing one group. KeysIn is one page, in display order; every key is on exactly one page.
        public static IEnumerable<string> KeysIn(IEnumerable<string> keys, string group)
            => Sorted(keys).Where(k => !IsHidden(k) && string.Equals(GroupOf(k), group, StringComparison.Ordinal));

        public static bool IsHidden(string key) => key != null && Hidden.Contains(key, StringComparer.Ordinal);

        // The menu's items: the groups that have at least one of the keys, in Order.
        public static IReadOnlyList<string> PresentGroups(IEnumerable<string> keys)
        {
            var groups = new HashSet<string>(keys.Where(k => !IsHidden(k)).Select(GroupOf).Where(g => g != null), StringComparer.Ordinal);
            return Order.Where(groups.Contains).ToList();
        }

        // 0.30.2: the same, with Support last when there's a form to show.
        public static IReadOnlyList<string> MenuItems(IEnumerable<string> keys, bool withSupport)
            => withSupport ? PresentGroups(keys).Concat(new[] { SupportGroup }).ToList() : PresentGroups(keys);

        // The group to show: the one picked last this session while it is still in the menu, else the first.
        public static string ResolveSelected(string remembered, IReadOnlyList<string> present)
        {
            if (present == null || present.Count == 0)
            {
                return null;
            }

            return remembered != null && present.Contains(remembered) ? remembered : present[0];
        }

        // Tune here: the menu's width for a tab width, and the gap between the menu and the page. A quarter of the tab,
        // between 120 and 220 px, so the page keeps at least half the tab on any window size.
        public const int MenuGap = 8;

        public static int MenuWidth(int tabWidth) => Math.Max(120, Math.Min(220, tabWidth / 4));
    }
}
