// The textured panel's regions as plain numbers (0.12.14), so the crop the Target List and the Inspector use can be
// tested without Blish or MonoGame types. WindowChrome turns these into Rectangles.
namespace Wisp.Services
{
    public static class PanelRegions
    {
        public const int TextureWidth = 913 + 40 + 40;   // the art is wider than the background region on each side
        public const int TextureHeight = 26 + 691 + 26;

        // x, y, width, height
        public static readonly int[] Background = { 40, 26, 913, 691 };
        public static readonly int[] Content = { 70, 71, 839, 605 };

        // 0.12.15: content sits flush under the title bar in the cropped windows (was 4 in 0.12.14). Tune here: raise it
        // if content touches the title bar's lower edge in game. All three windows (Wisp, Target List, Inspector) use it.
        public const int CompactTopPad = 0;

        public static int CompactTopTrim => Content[1] - Background[1] - CompactTopPad;

        public static int[] CompactBackground => new[] { Background[0], Background[1] + CompactTopTrim, Background[2], Background[3] - CompactTopTrim };
    }
}
