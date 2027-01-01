// Which module settings the main window's "Guide" tab shows (0.12.5); every other setting is on the Settings tab.
// Pure (keys only), so the test project compiles it directly.
using System;
using System.Linq;

namespace Wisp.Services
{
    public static class GuideSettingKeys
    {
        // In display order. These are the setting keys passed to DefineSetting; they never change.
        public static readonly string[] All =
        {
            // 0.12.17: "ShowDirectionArrows" moved to WindowSettingKeys.TargetList; 0.14.0: removed (per-place arrow switches replace it).
            "GuideToNearest",
            "GuideHideInCombat",
            "GuideStyle",
            "GuideLayer",   // 0.17.5: World style only, so it sits under the style
            "GuideWorldSizePct",   // 0.19.4: World style only
            "GuideWorldFrontMetres",   // 0.26.0: World style only
            "GuideWorldBackMetres",   // 0.26.0: World style only
            "GuideTrailing",   // 0.18.0: World style only
            "GuideScreenBoxPct",
            "GuideScreenSpritePct",
            "GuideScreenOffsetX",
            "GuideScreenOffsetY",
        };

        // 0.32.0: the options of one wisp only; the Settings tab shows the ones of the wisp in use (GuideOptions). The 2D ones
        // are last in All, so they can be added to an open page without moving another row.
        public static readonly string[] World =
        {
            "GuideLayer",
            "GuideWorldSizePct",
            "GuideWorldFrontMetres",
            "GuideWorldBackMetres",
            "GuideTrailing",
        };

        public static readonly string[] Screen =
        {
            "GuideScreenBoxPct",
            "GuideScreenSpritePct",
            "GuideScreenOffsetX",
            "GuideScreenOffsetY",
            "GuideScreenDiagnostics",   // never on the page anyway (SettingGroups.Hidden)
        };

        public static bool IsGuide(string key) => key != null && All.Contains(key, StringComparer.Ordinal);

        public static int OrderOf(string key) => Array.IndexOf(All, key);
    }
}
