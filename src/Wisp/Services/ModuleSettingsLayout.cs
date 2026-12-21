// 0.12.28 (#88): where the icon and label sit in each cell of Blish's Manage Modules > Wisp > Module Settings panel
// (UserInterface/Views/ModuleSettingsPanelView), as plain numbers so the test project can check it without Blish or
// MonoGame types. The label used to auto-size from the measured text and sat at a fixed offset from the cell's middle,
// and on a 4K display its bottom was cut off. Its box is now the font's full line height plus room for descenders and
// the drop shadow, placed under the icon, and the cell grows if the icon and label would not fit.
using System;

namespace Wisp.Services
{
    public static class ModuleSettingsLayout
    {
        // Tune here: the icon's side, the space between icon and label, the extra rows under the text's line height
        // (descenders and the shadow), the space kept clear above and below, and the narrowest a cell gets.
        public const int IconSize = 128;
        public const int LabelGap = 4;
        public const int LabelPad = 10;
        public const int Margin = 8;
        public const int MinCellWidth = 150;

        // Blish sometimes builds the view before the panel has its height; below this, use DefaultCellHeight.
        public const int MinPanelHeight = 150;
        public const int DefaultCellHeight = 260;

        public static int CellWidth(int panelWidth, int buttonCount)
            => buttonCount <= 0 ? MinCellWidth : Math.Max(MinCellWidth, panelWidth / buttonCount);

        // A cell for a label font lineHeight tall: (cell height, icon y, label y, label height). The icon and label are
        // centred together, so the label always ends inside the cell.
        public static (int Height, int IconY, int LabelY, int LabelHeight) Cell(int panelHeight, int lineHeight)
        {
            var labelHeight = Math.Max(lineHeight, 0) + LabelPad;
            var block = IconSize + LabelGap + labelHeight;
            var height = Math.Max(panelHeight > MinPanelHeight ? panelHeight : DefaultCellHeight, block + 2 * Margin);
            var iconY = (height - block) / 2;
            return (height, iconY, iconY + IconSize + LabelGap, labelHeight);
        }
    }
}
