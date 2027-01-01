namespace Wisp.Services
{
    // 0.12.9: where the Wisp window's two "open" buttons sit in its 40 px title bar, left of the close button (which
    // starts about 48 px in from the right edge). Pure numbers so they are testable; WindowChrome turns them into rectangles.
    public static class TitleBarLayout
    {
        // 0.33.0: the "?" (HelpText). Left of the two open buttons in the Wisp window and of Clear in the Inspector; in the Target
        // List where the waypoint icon was, which only shows at times and moved left of it.
        public const int HelpIconSize = 20;
        public const int HelpIconY = 12;

        public static int WispHelpX(int windowWidth) => windowWidth - 134;

        public static int TargetListHelpX(int windowWidth) => windowWidth - 128;

        public static int TargetListWaypointX(int windowWidth) => windowWidth - 148;

        public static int InspectorHelpX(int windowWidth) => windowWidth - 120;

        // What the Target List's title leaves free on the right.
        public static int TargetListTitleReserve(bool waypointShows) => waypointShows ? 148 : 140;

        public const int ButtonSize = 24;
        public const int ButtonY = 8;

        public static int TargetListX(int windowWidth) => windowWidth - 104;

        public static int InspectorX(int windowWidth) => windowWidth - 74;

        // 0.12.12: the Inspector's own title bar: the overlay glyph is 20 px at w-64; the Clear (eraser) button sits left of it.
        public const int OverlayGlyphX = 64;
        public const int OverlayGlyphWidth = 20;

        public static int InspectorClearX(int windowWidth) => windowWidth - OverlayGlyphX - 8 - ButtonSize;
    }
}
