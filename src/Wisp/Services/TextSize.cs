// Pure text-size steps for the Target List and Inspector (0.12.4). Blish fonts are discrete, so a setting is a
// small ladder of real sizes. No Blish types here, so the test project compiles this file directly.
using System;
using System.ComponentModel;

namespace Wisp.Services
{
    public enum TextSizeStep
    {
        Small = 0,
        Medium = 1,
        Large = 2,
        [Description("Extra large")]
        ExtraLarge = 3,
    }

    public static class TextSize
    {
        // The size every window used before 0.12.4 (UiStyle.BodyFont).
        public const int BasePx = 14;

        // Target List: one step larger than it was (it was Medium). Inspector: one step smaller.
        public const TextSizeStep TargetListDefault = TextSizeStep.Large;
        public const TextSizeStep InspectorDefault = TextSizeStep.Small;

        // Body text pixel size per step. All four exist as regular and bold Menomonia in Blish.
        public static int BodyPx(TextSizeStep step)
        {
            switch (step)
            {
                case TextSizeStep.Small: return 12;
                case TextSizeStep.Large: return 16;
                case TextSizeStep.ExtraLarge: return 18;
                default: return 14;
            }
        }

        // 0.12.14: the Target List's guide heading is two px larger than the list text (14, 16, 18, 20 px); all four are
        // real Menomonia sizes, and 20 is still a size the title already uses.
        public const int HeadingExtraPx = 2;

        public static int HeadingPx(TextSizeStep step) => BodyPx(step) + HeadingExtraPx;

        // The big bold numerals / "+" use the body size plus 4 (18 at Medium, as before).
        public static int NumeralPx(TextSizeStep step) => BodyPx(step) + 4;

        // Out-of-range stored values fall back to Medium rather than throwing.
        public static TextSizeStep Normalize(TextSizeStep step) => Enum.IsDefined(typeof(TextSizeStep), step) ? step : TextSizeStep.Medium;

        // 0.12.6: a window's own title (drawn by us, not Blish's fixed 32 px title) is the body size plus 4: 16, 18,
        // 20, 22. Capped at 22, the largest regular/bold Menomonia size the title needs.
        public const int TitleExtraPx = 4;
        public const int MaxTitlePx = 22;

        public static int TitlePx(TextSizeStep step) => Math.Min(BodyPx(step) + TitleExtraPx, MaxTitlePx);

        // Overlay backdrop opacity setting (0-100 percent) to an alpha 0..1; out-of-range stored values are clamped.
        public static int ClampOpacityPercent(int percent) => Math.Max(0, Math.Min(100, percent));

        public static float OverlayAlpha(int percent) => ClampOpacityPercent(percent) / 100f;

        // A layout measurement authored for the 14 px body (row heights, label heights, label widths) scaled to
        // the chosen size, rounded up so text is never clipped.
        public static int Scale(int basePxMeasure, TextSizeStep step)
            => (int)Math.Ceiling(basePxMeasure * (double)BodyPx(step) / BasePx);
    }
}
