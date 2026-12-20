// Pure width arithmetic for the Target List and Inspector rows (0.12.10). No Blish or MonoGame types, so the test
// project compiles this file directly. The text is measured by the caller (with the font it is drawn in); this only
// decides how wide each column is, so a name is trimmed against the width it really has.
using System;
using System.ComponentModel;

namespace Wisp.Services
{
    // 0.12.14: how a Target List row is laid out.
    public enum TargetListRowLayout
    {
        [Description("Single line")]
        SingleLine = 0,

        [Description("Two lines")]
        TwoLines = 1,
    }

    // Where a tracked row's columns go (x positions within the row, widths in px).
    public struct RowColumns
    {
        public int ArrowX;
        public int NameX;
        public int NameWidth;
        public int DistanceX;
        public int DistanceWidth;
        public int ProgressX;
        public int ProgressWidth;
        public int EyeX;
        public int IconX;
    }

    public static class RowLayout
    {
        public const int EdgePad = 4;

        // 0.12.16: the arrow slot (the arrow plus a 4 px gap), reserved on every row whether the arrow shows or not, so the
        // name (single line) and the second line's text (two lines) start at the same x either way.
        public static int ArrowSlot(int arrowSide) => Math.Max(arrowSide, 0) + 4;

        // Single line, left to right: [arrow slot][name][distance] ... [count][eye][wisp icon]. The icon column is always
        // reserved, so every row's name starts and ends in the same places; the distance column is as wide as the widest
        // distance on any row (0 when none shows). The name takes everything left over, never below the minimum.
        public static RowColumns SingleLine(int rowWidth, int arrowSlot, int distanceColumn, int progressWidth, int eyeSize, int iconSize)
        {
            var c = new RowColumns();
            c.IconX = rowWidth - iconSize - 2;
            c.EyeX = c.IconX - 4 - eyeSize;
            c.ProgressWidth = progressWidth;
            c.ProgressX = c.EyeX - 4 - progressWidth;
            c.DistanceWidth = Math.Max(distanceColumn, 0);
            c.DistanceX = c.ProgressX - 6 - c.DistanceWidth;
            c.ArrowX = EdgePad;
            c.NameX = EdgePad + Math.Max(arrowSlot, 0);
            var right = c.DistanceWidth > 0 ? c.DistanceX - 6 : c.ProgressX - 4;
            c.NameWidth = Math.Max(right - c.NameX, MinNameWidth);
            return c;
        }

        // Two lines: the name has the full width on line 1; line 2 is [arrow slot][text: objective, distance] ... [count]
        // [eye][wisp icon]. NameX/NameWidth are line 1; DistanceX/DistanceWidth are line 2's text.
        public static RowColumns TwoLines(int rowWidth, int arrowSlot, int progressWidth, int eyeSize, int iconSize)
        {
            var c = new RowColumns();
            c.IconX = rowWidth - iconSize - 2;
            c.EyeX = c.IconX - 4 - eyeSize;
            c.ProgressWidth = progressWidth;
            c.ProgressX = c.EyeX - 4 - progressWidth;
            c.ArrowX = EdgePad;
            c.NameX = EdgePad;
            c.NameWidth = Math.Max(rowWidth - (2 * EdgePad), MinNameWidth);
            c.DistanceX = EdgePad + Math.Max(arrowSlot, 0);
            c.DistanceWidth = Math.Max(c.ProgressX - 4 - c.DistanceX, MinNameWidth);
            return c;
        }

        public const int MinNameWidth = 20;

        // Gap kept between the name column and what sits to its right.
        public const int ColumnGap = 8;

        // The progress column ("2 / 5") is as wide as its text needs, within [minWidth, maxWidth]. A fixed wide column
        // (0.12.9 and before) pushed the name's right edge far left of the text it was trimmed against.
        public static int ProgressColumnWidth(int measuredTextWidth, int minWidth, int maxWidth)
        {
            var wanted = Math.Max(measuredTextWidth, 0) + 6;
            return Math.Max(minWidth, Math.Min(wanted, Math.Max(minWidth, maxWidth)));
        }

        // The name column: everything left of the right-hand columns, minus the gap, never below the minimum.
        public static int NameWidth(int rowWidth, int rightColumnsWidth, int gap = ColumnGap)
            => Math.Max(rowWidth - Math.Max(rightColumnsWidth, 0) - gap, MinNameWidth);

        // A full-width line (Next line, hint) with an indent on the left and a reserve on the right.
        public static int LineWidth(int rowWidth, int leftIndent, int rightReserve)
            => Math.Max(rowWidth - Math.Max(leftIndent, 0) - Math.Max(rightReserve, 0), MinNameWidth);

        // Pixels the text of a line may use when it is trimmed: the label width less a small inset.
        public static int TrimWidth(int labelWidth, int inset = 4)
            => Math.Max(labelWidth - Math.Max(inset, 0), MinNameWidth);
    }

    // Which achievement the default Inspector shows, and when that must be dropped (0.12.10). The Inspector clears
    // itself when what it shows leaves the Target List (dropped, or finished and auto-untracked), so reopening it does
    // not bring back something the player is no longer working on.
    public sealed class InspectorSelection
    {
        public int? ShownId { get; private set; }

        public bool HasShown => this.ShownId.HasValue;

        public void Show(int achievementId) => this.ShownId = achievementId;

        public void Clear() => this.ShownId = null;

        // Clear applies to the default Inspector only; a pinned copy (which also stops being the default) keeps what it
        // shows, and shows no Clear button anyway.
        // Clear shows only for something shown, in a window made as the default, that has never been pinned.
        public static bool ClearVisible(bool hasContent, bool createdAsDefault, bool everPinned) => hasContent && createdAsDefault && !everPinned;

        public static bool ShouldClear(bool isDefaultWindow, bool isPinned) => isDefaultWindow && !isPinned;

        // True when the untracked id was the shown one, which is then cleared.
        public bool OnUntracked(int achievementId)
        {
            if (this.ShownId == achievementId)
            {
                this.ShownId = null;
                return true;
            }

            return false;
        }
    }
}
