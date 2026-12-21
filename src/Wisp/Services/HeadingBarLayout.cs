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

        // 0.12.20: how Blish 1.0.0's WindowBase2 places its title-bar textures ("titlebar-inactive" on the left,
        // "window-topright" on the right) in a window's 40 px title bar (decompiled, RecalculateLayout): both drawn at
        // y -11 at their own size, the left piece from x -2 and min(its width, right cap x - 2) wide, the right cap at
        // width - its width + 16. Height is that same 40 px, so the heading shows the same rows of the same art.
        public const int ArtTopOffset = 11;
        public const int ArtLeftOffset = 2;
        public const int ArtRightOverhang = 16;
        public const int ArtSeam = 2;

        // Source and destination rectangles (x, y, w, h) for the two textures in a band barWidth wide, the textures'
        // sizes read at run time. The left piece is stretched when the band is wider than its texture (a window would
        // show a gap; Blish's windows never get that wide).
        public static ((int X, int Y, int W, int H) LeftSrc, (int X, int Y, int W, int H) LeftDest,
            (int X, int Y, int W, int H) RightSrc, (int X, int Y, int W, int H) RightDest)
            TitleArt(int barWidth, int leftWidth, int leftHeight, int rightWidth, int rightHeight)
        {
            barWidth = Math.Max(barWidth, 0);

            var leftH = Clamp(leftHeight - ArtTopOffset, 0, Height);
            var rightH = Clamp(rightHeight - ArtTopOffset, 0, Height);

            // The right cap's part inside the band, its right end kept when the band is narrower than it.
            var capShown = Math.Max(rightWidth - ArtRightOverhang, 0);
            var capW = Math.Min(capShown, barWidth);
            var rightSrc = (capShown - capW, ArtTopOffset, capW, rightH);
            var rightDest = (barWidth - capW, 0, capW, rightH);

            // The left piece: from x -2 to (right cap x - 2) in window terms, i.e. 0 to capX - 4 here.
            var leftDestW = Math.Max(barWidth - capW - ArtSeam - ArtLeftOffset, 0);
            var leftSrcW = Math.Min(leftDestW, Math.Max(leftWidth - ArtLeftOffset, 0));
            var leftSrc = (ArtLeftOffset, ArtTopOffset, leftSrcW, leftH);
            var leftDest = (0, 0, leftDestW, leftH);

            return (leftSrc, leftDest, rightSrc, rightDest);
        }

        private static int Clamp(int value, int min, int max) => Math.Min(Math.Max(value, min), max);
    }
}
