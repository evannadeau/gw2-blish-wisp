// 0.12.18: the Here tab's header when the map has no achievement category, as plain text so the test project can check
// it without Blish types.
using Wisp.Models;

namespace Wisp.Services
{
    public static class HereStatusText
    {
        // Short: the header label leaves room for the buttons on its right (about 50 characters at 18 pt). The map name
        // is left out since it does not matter here.
        public const string NoPacks = "No path packs installed. Install some to use this tab.";

        public const string NoPacksTooltip =
            NoPacks + "\n\nWisp reads path packs (.taco or .zip) from Blish HUD's markers folder, the same folder the Pathing module uses. "
            + "With packs installed, the Here tab lists the achievements they guide on this map.";

        public static string NoCategory(string mapName, bool indexReady, bool packsInstalled)
        {
            if (!indexReady)
            {
                return $"{mapName}: still reading your marker packs.";
            }

            return packsInstalled
                ? $"{mapName}: only guided achievements shown here."
                : NoPacks;
        }

        // 1.1.0: nothing to do in the list with the badge filter on. The counts are of matches that Here leaves out for another reason. There can
        // be more that are hidden, or of a kind Here never lists (like PvP), so it never says that there's nothing left on the map.
        public static string NoMatch(string mapName, BadgeFilter filter, int underGuidance, int withoutRoute, int locked)
        {
            var with = BadgeFilterRule.With(filter);

            return underGuidance > 0 ? $"{mapName}: {underGuidance} {with} here, none guided well enough for your settings."
                : withoutRoute > 0 ? $"{mapName}: {withoutRoute} {with} here, no route known."
                : locked > 0 ? $"{mapName}: only locked ones {with} to show here."
                : $"{mapName}: nothing {with} to show here.";
        }
    }
}
