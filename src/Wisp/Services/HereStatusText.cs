// 0.12.18: the Here tab's header when the map has no achievement category, as plain text so the test project can check
// it without Blish types.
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
    }
}
