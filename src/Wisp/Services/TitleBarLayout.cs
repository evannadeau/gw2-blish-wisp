namespace Wisp.Services
{
    // 0.12.9: where the Wisp window's two "open" buttons sit in its 40 px title bar, left of the close button (which
    // starts about 48 px in from the right edge). Pure numbers so they are testable; WindowChrome turns them into rectangles.
    public static class TitleBarLayout
    {
        public const int ButtonSize = 24;
        public const int ButtonY = 8;

        public static int TargetListX(int windowWidth) => windowWidth - 104;

        public static int InspectorX(int windowWidth) => windowWidth - 74;
    }
}
