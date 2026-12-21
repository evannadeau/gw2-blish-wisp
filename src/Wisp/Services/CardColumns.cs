// 0.12.18: CardGrid's column arithmetic as plain numbers, so the test project can check that the Wisp window keeps two
// columns of cards at every width it allows (0.12.17 dropped to one at the 900 px minimum).
using System;

namespace Wisp.Services
{
    public static class CardColumns
    {
        // Phase 40: 380 gives the place row ("Arborstone · 172 m") the width it needs.
        public const int MinCardWidth = 380;

        // Breathing room between cards and between rows.
        public const int Gutter = 8;

        // Panel parents its scrollbar to the panel's *parent* and straddles the right edge
        // (Scrollbar.Right = panel.Right - Width / 2), so roughly half of it sits over the content.
        public const int ScrollbarAllowance = 12;

        // Blish 1.0.0 Panel with ShowBorder: LEFT_PADDING 4 + RIGHT_PADDING 4 off the content region.
        public const int PanelBorderWidth = 8;

        // The row width a grid's cards share, from its content region's width (net of scrollbar and outer padding).
        public static int UsableWidthFromContent(int contentWidth) => contentWidth - ScrollbarAllowance - Gutter;

        // The same, from the bordered grid's own width.
        public static int UsableWidth(int gridWidth) => UsableWidthFromContent(gridWidth - PanelBorderWidth);

        public static int ColumnsFor(int usableWidth) => Math.Max(1, (usableWidth + Gutter) / (MinCardWidth + Gutter));

        public static int ColumnsForGrid(int gridWidth) => ColumnsFor(UsableWidth(gridWidth));
    }
}
