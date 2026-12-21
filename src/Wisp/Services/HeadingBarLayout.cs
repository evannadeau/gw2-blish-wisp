// 0.12.19: the heading box at the top of each Wisp window tab (UserInterface/Controls/HeadingBar), as plain numbers so the
// test project can check it without Blish or MonoGame types. Modelled on the header of Blish HUD's own module settings
// page: a slightly lighter translucent band the width of the content, the title inset on the left, a thin darker line
// under it.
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

        // The line under the band: (y, height).
        public static (int Y, int Height) Line => (Height - LineThickness, LineThickness);
    }
}
