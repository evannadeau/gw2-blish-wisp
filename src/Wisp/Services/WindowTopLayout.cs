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

        // Tune here: the inset between the title bar's bottom edge and the first content row in the Target List and the
        // Inspector (the Wisp window has its own, WispContentInset, since 0.12.18). 0.12.17: 2 -> 20, after the operator's screenshot of
        // Blish's own Settings window, whose menu sits about 21-24 logical px from both the title bar and the sidebar.
        public const int ContentInset = 20;

        public const int ContentTopPad = ContentInset;

        public const int ContentTop = TitleBarHeight + ContentTopPad;

        // Blish's own minimum Padding.Top (ConstructWindow).
        private const int BlishMinTopPadding = 11;

        // What WindowBase2.ConstructWindow sets ContentRegion.Y to, for a window region and a content region given in
        // texture pixels.
        public static int BlishContentTop(int windowRegionTop, int contentRegionTop)
            => contentRegionTop + TitleBarHeight - Math.Max(windowRegionTop - TitleBarHeight, BlishMinTopPadding);

        // The content region moved up to ContentTop, its bottom edge kept: (y, height) from Blish's (y, height).
        public static (int Y, int Height) Flush(int blishY, int blishHeight)
            => Flush(blishY, blishHeight, ContentTop);

        // The same, to a given top (the Wisp window uses WispContentTop).
        public static (int Y, int Height) Flush(int blishY, int blishHeight, int top)
            => (top, Math.Max(blishHeight + (blishY - top), 0));

        // 0.12.17: the sides. Blish takes the content region's left and right margins from the content rectangle passed to
        // ConstructWindow (ContentRegion.X = content.X - windowRegion.X; right margin = windowRegion.Right -
        // content.Right, which OnResized keeps), so each window passes ContentRect(left, right) and the art, drawn from the
        // window region alone, does not change.

        // The Wisp window: its tab sidebar ends at x 47 (WindowBase2: title-bar art at x -2, sidebar 3 px in, 46 wide).
        // 0.12.18: operator, after 0.12.17 in game ("too much padding"): the sides go back to 0.12.16 (content 60 px from
        // the left edge, 13 px right of the sidebar; 0.12.17's 20 px also cost "Closest to done" its second column at the
        // 900 px minimum width), and the top inset matches that 13 px. Its own constant: the Target List and the
        // Inspector keep ContentInset (20) at the top.
        // 0.12.19: operator, "make the left edge 65 px from the window edge": the side inset off the sidebar goes 13 -> 18
        // (content 60 -> 65 px from the left edge); the top inset stays 13 and the right margin stays 44. The 5 px it takes
        // from the content width cost "Closest to done" its second column at 900 px, so the minimum width is now 905
        // (WispMinWindowWidth, CardColumnsTests).
        // 0.12.20: operator, "62 px from the window edge": side inset 18 -> 15 (content 65 -> 62 px in); top 13 and right
        // 44 unchanged. Two "Closest to done" columns now fit from 902 px, so the minimum width goes 905 -> 902.
        public const int WispContentInset = 13;
        public const int WispSideInset = 15;
        public const int WispSidebarRight = -2 + 3 + 46;
        public const int WispContentLeft = WispSidebarRight + WispSideInset;
        public const int WispContentRight = 44;
        public const int WispContentTop = TitleBarHeight + WispContentInset;

        // The Wisp window's resize clamp, here so the tests can check its card columns (AchievementOverviewWindow).
        // 0.12.19: 900 -> 905, the smallest width that keeps two "Closest to done" columns with content 65 px in.
        // 0.12.20: 905 -> 902, the same rule with content 62 px in (operator: never below 900).
        public const int WispMinWindowWidth = 902;
        public const int WispDefaultWindowWidth = 913;
        public const int WispMaxWindowWidth = 1200;

        // Target List and Inspector (operator, 0.12.17: "left and right padding reduced, half of what it is now"). Tune
        // here. Target List: content region 30/44 -> 15/14, so the rows (which keep TargetListRowScrollReserve on the
        // right for the scroll bar) go from 30/60 px to 15/30 px off the window's edges.
        public const int TargetListContentLeft = 15;
        public const int TargetListContentRight = 14;
        public const int TargetListRowScrollReserve = 16;

        // Inspector: content region 30/44 -> 10/20; with its 10 px text pad and 14 px scroll-bar allowance, the text goes
        // from 40/48 px to 20/24 px off the window's edges.
        public const int InspectorContentLeft = 10;
        public const int InspectorContentRight = 20;
        public const int InspectorTextPadX = 10;
        public const int InspectorScrollAllowance = 14;

        public static int TargetListRowLeftX => TargetListContentLeft;
        public static int TargetListRowRightInset => TargetListContentRight + TargetListRowScrollReserve;
        public static int InspectorTextLeftX => InspectorContentLeft + InspectorTextPadX;
        // Text is drawn from the text pad, ContentRegion.Width - InspectorScrollAllowance wide, so it ends
        // (InspectorScrollAllowance - InspectorTextPadX) px inside the content region's right edge.
        public static int InspectorTextRightInset => InspectorContentRight + InspectorScrollAllowance - InspectorTextPadX;

        // The content rectangle, in texture pixels, that gives a content region left px from the window's left edge and a
        // right margin of right px, on the panel art's window region (PanelRegions.CompactBackground).
        public static int[] ContentRect(int left, int right)
        {
            var region = PanelRegions.CompactBackground;
            var content = PanelRegions.Content;
            return new[] { region[0] + left, content[1], region[2] - left - right, content[3] };
        }

        // Inside the content region: the Target List's guide heading strip sits 1 px down (AchievementTrackWindow); with
        // the heading hidden the list starts at 0.
        public const int TargetListHeadingY = 1;

        // The Inspector's content inset (its FlowPanel's OuterControlPadding.Y).
        public const int InspectorContentInset = 1;

        public static int TargetListFirstRowY(bool headingShown) => ContentTop + (headingShown ? TargetListHeadingY : 0);

        public static int InspectorFirstRowY => ContentTop + InspectorContentInset;

        // The Wisp window's tab views put their first control at the content's top.
        public static int WispFirstRowY => WispContentTop;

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
