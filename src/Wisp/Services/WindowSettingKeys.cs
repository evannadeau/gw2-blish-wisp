// Which module settings the main window's "Windows" tab shows (0.12.12): everything that only concerns the Target List
// or the Inspector window. Every other setting stays on the Settings tab (the Guide tab keeps its own, GuideSettingKeys).
// Pure (keys only), so the test project compiles it directly.
using System;
using System.Linq;

namespace Wisp.Services
{
    public static class WindowSettingKeys
    {
        public const string TargetListGroup = "Target List";
        public const string InspectorGroup = "Inspector";

        // In display order: the Target List group, then the Inspector group. These are the setting keys passed to
        // DefineSetting; they never change.
        public static readonly string[] TargetList =
        {
            "TargetListOverlay",
            "TargetListOverlayOpacity",
            "TargetListTextSize",
            "TargetListBackground",
            "TargetListHeightMode",
            "TargetListRowLayout",
            "ShowArrowOnListItems",   // 0.12.15: list rows only; the guide heading has its own two (below)
            "ShowDistance",           // 0.12.15: now "Show distance on list items" (list rows only); key unchanged so the saved value stays
            "TargetListHideInCombat",
            "TargetListGuideHeading",
            "ShowArrowOnGuideHeading",    // 0.14.0: directly under the heading switch
            "ShowDistanceOnGuideHeading", // 0.14.0
            "HereInTargetList",
            "ToggleTrackWindow",
        };

        public static readonly string[] Inspector =
        {
            "InspectorOverlay",
            "InspectorOverlayOpacity",
            "InspectorTextSize",
            "InspectorBackground",
            "InspectorHeightMode",
            "ShowInspectorArrow",     // 0.14.0: the Next line's arrow (was part of the old master switch)
            "InspectorHideInCombat",
        };

        // 0.12.14: the three Esc options sit together on the Settings tab (they are not Windows settings), in this order.
        public static readonly string[] Escape =
        {
            "EscClosesOverview",
            "EscClosesTargetList",
            "EscClosesInspector",
        };

        public static readonly string[] All = TargetList.Concat(Inspector).ToArray();

        public static bool IsWindow(string key) => key != null && All.Contains(key, StringComparer.Ordinal);

        public static int OrderOf(string key) => Array.IndexOf(All, key);

        // The heading a setting sits under on the Windows tab; null for a key that is not a Windows setting.
        public static string GroupOf(string key)
            => key == null ? null
            : TargetList.Contains(key, StringComparer.Ordinal) ? TargetListGroup
            : Inspector.Contains(key, StringComparer.Ordinal) ? InspectorGroup
            : null;
    }
}
