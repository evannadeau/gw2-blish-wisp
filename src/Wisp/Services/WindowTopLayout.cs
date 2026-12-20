// 0.12.16: where the content of the Wisp window, the Target List and the Inspector starts, as plain numbers so the test
// project can check it without Blish or MonoGame types.
//
// The real source of the band under the title bar (found 0.12.16, from Blish 1.0.0's WindowBase2 decompiled): the
// ConstructWindow call sets Padding.Top = max(windowRegion.Top - 40, 11) and ContentRegion.Y = contentRegion.Y + 40 -
// Padding.Top. With our cropped region (windowRegion.Top == contentRegion.Y == 71) that is 71 + 40 - 31 = 80: the
// content starts 40 px under the 40 px title bar, and cropping more of the art's top only raises Padding.Top by the same
// amount, which is why the 0.12.14 and 0.12.15 crops never closed it. The art itself is drawn so that its content edge
// lands on y = 40 (ArtContentTop). So each window moves its ContentRegion up to ContentTop right after ConstructWindow;
// WindowBase2.OnResized keeps the region's X and Y and recomputes only its size, so it stays there.
using System;

namespace Wisp.Services
{
    public static class WindowTopLayout
    {
        // WindowBase2's private STANDARD_TITLEBAR_HEIGHT: the title bar (drag area, title, emblem, close) is y 0 to 40.
        public const int TitleBarHeight = 40;

        // Tune here: the gap between the title bar's bottom edge and the first content row, in all three windows.
        public const int ContentTopPad = 2;

        public const int ContentTop = TitleBarHeight + ContentTopPad;

        // Blish's own minimum Padding.Top (ConstructWindow).
        private const int BlishMinTopPadding = 11;

        // What WindowBase2.ConstructWindow sets ContentRegion.Y to, for a window region and a content region given in
        // texture pixels.
        public static int BlishContentTop(int windowRegionTop, int contentRegionTop)
            => contentRegionTop + TitleBarHeight - Math.Max(windowRegionTop - TitleBarHeight, BlishMinTopPadding);

        // The content region moved up to ContentTop, its bottom edge kept: (y, height) from Blish's (y, height).
        public static (int Y, int Height) Flush(int blishY, int blishHeight)
            => (ContentTop, Math.Max(blishHeight + (blishY - ContentTop), 0));

        // Inside the content region: the Target List's guide heading strip sits 1 px down (AchievementTrackWindow); with
        // the heading hidden the list starts at 0.
        public const int TargetListHeadingY = 1;

        // The Inspector's content inset (its FlowPanel's OuterControlPadding.Y).
        public const int InspectorContentInset = 1;

        public static int TargetListFirstRowY(bool headingShown) => ContentTop + (headingShown ? TargetListHeadingY : 0);

        public static int InspectorFirstRowY => ContentTop + InspectorContentInset;

        // The Wisp window's tab views put their first control at the content's top.
        public static int WispFirstRowY => ContentTop;

        // Where WindowBase2 draws the art's content edge (contentRegion.Top in the texture) once the window is
        // windowHeight tall and its content region has been flushed: the same arithmetic as ConstructWindow and
        // CalculateWindow. region and content are { x, y, width, height } in texture pixels.
        public static int ArtContentTop(int[] region, int[] content, int textureHeight, int windowHeight)
        {
            var blishY = BlishContentTop(region[1], content[1]);
            var marginY = (region[1] + region[3]) - (content[1] + content[3]);
            var heightRatio = (float)(content[3] + marginY + blishY - TitleBarHeight) / textureHeight;
            var contentHeight = windowHeight - ContentTop - marginY;
            var drawnHeight = (int)((float)(contentHeight + marginY + ContentTop - TitleBarHeight) / heightRatio);
            var drawnTop = (int)Math.Floor((-(float)region[1] / textureHeight * drawnHeight) + TitleBarHeight);
            return drawnTop + (int)Math.Round((float)content[1] * drawnHeight / textureHeight);
        }
    }
}
