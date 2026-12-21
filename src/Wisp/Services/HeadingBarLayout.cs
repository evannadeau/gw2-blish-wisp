// 0.12.19: the heading box at the top of each Wisp window tab (UserInterface/Controls/HeadingBar), as plain numbers so the
// test project can check it without Blish or MonoGame types. 0.12.20: operator, "the same box that is used for the title
// bar on the Target List and Inspector": the band is now that GW2 title-bar art (TitleArt). Height, title inset and
// button centring are unchanged from 0.12.19; the art is cut to the same 40 rows a window's title bar shows.
using System;

namespace Wisp.Services
{
    public static class HeadingBarLayout
    {
        // Tune here: the band's height, the title's inset from its left edge, the line under it.
        public const int Height = 40;
        public const int TextInsetX = 10;
        public const int LineThickness = 1;

        // Space between the band and what the tab shows under it.
        public const int BodyGap = 4;

        // Where a tab's body starts, under the band.
        public const int BodyTop = Height + BodyGap;

        // The title's box inside the band: (x, width, height), the line kept clear and rightReserve px left free on the
        // right for the tab's own controls (Refresh, Target these, Show hidden).
        public static (int X, int Width, int Height) TitleBox(int barWidth, int rightReserve)
            => (TextInsetX, Math.Max(barWidth - TextInsetX - Math.Max(rightReserve, 0), 0), Height - LineThickness);

        // The y that centres a control controlHeight tall in the band (above the line).
        public static int CenteredY(int controlHeight) => Math.Max((Height - LineThickness - controlHeight) / 2, 0);

        // The line under the band: (y, height). Since 0.12.20 not drawn (the art has its own bottom edge); it still keeps
        // the title and the centred controls 1 px off the band's bottom, as in 0.12.19.
        public static (int Y, int Height) Line => (Height - LineThickness, LineThickness);

        // 0.12.20: Blish 1.0.0's WindowBase2 draws a window's 40 px title bar from "titlebar-inactive" (left, from x -2)
        // and "window-topright" (right cap, 16 px past the edge), both from y -11 (decompiled, RecalculateLayout).
        // 0.12.21: operator, after 0.12.20 in game, "it looks like the previous box was left in place as well": the right
        // cap is the window's top-right frame corner, lighter and edged, so inside a tab it read as a second box at the
        // band's right end. The band is now the left texture alone, the same 40 rows, across the full width.
        public const int ArtTopOffset = 11;
        public const int ArtLeftOffset = 2;

        // Source and destination rectangles (x, y, w, h) for the left title-bar texture in a band barWidth wide, its
        // size read at run time. Stretched when the band is wider than the texture.
        public static ((int X, int Y, int W, int H) Src, (int X, int Y, int W, int H) Dest)
            TitleArt(int barWidth, int textureWidth, int textureHeight)
        {
            barWidth = Math.Max(barWidth, 0);
            var h = Clamp(textureHeight - ArtTopOffset, 0, Height);
            var srcW = Math.Min(barWidth, Math.Max(textureWidth - ArtLeftOffset, 0));
            return ((ArtLeftOffset, ArtTopOffset, srcW, h), (0, 0, barWidth, h));
        }

        private static int Clamp(int value, int min, int max) => Math.Min(Math.Max(value, min), max);
    }
}
