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

        // Section order, top to bottom.
        public static readonly string[] Order = { GuideGroup, TargetListGroup, InspectorGroup, GeneralGroup, HuntEscGroup };

        public static readonly string[] General =
        {
            "ShowCornerIcon",
            "LimitAchievements",
            "StorySort",
            "HereCap",
            "HereGuidanceFilter",
            "HereToast",
            "HereToastDelaySeconds",
            "BitAlignmentValidation",
        };

        public static readonly string[] HuntEsc =
        {
            "HuntMode",
            "AutoUntrackCompleted",
            "HuntRevertOnUnload",
            "EscClosesOverview",
            "EscClosesTargetList",
            "EscClosesInspector",
        };

        private static IReadOnlyList<string> KeysOf(string group)
            => group == GuideGroup ? GuideSettingKeys.All
            : group == TargetListGroup ? WindowSettingKeys.TargetList
            : group == InspectorGroup ? WindowSettingKeys.Inspector
            : group == HuntEscGroup ? HuntEsc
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
    }
}
