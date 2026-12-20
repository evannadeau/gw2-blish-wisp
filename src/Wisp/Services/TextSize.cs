// Pure text-size steps for the Target List and Inspector (0.12.4). Blish fonts are discrete, so a setting is a
// small ladder of real sizes. No Blish types here, so the test project compiles this file directly.
using System;

namespace Wisp.Services
{
    public enum TextSizeStep
    {
        Small = 0,
        Medium = 1,
        Large = 2,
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

        // The big bold numerals / "+" use the body size plus 4 (18 at Medium, as before).
        public static int NumeralPx(TextSizeStep step) => BodyPx(step) + 4;

        // Out-of-range stored values fall back to Medium rather than throwing.
        public static TextSizeStep Normalize(TextSizeStep step) => Enum.IsDefined(typeof(TextSizeStep), step) ? step : TextSizeStep.Medium;

        // A layout measurement authored for the 14 px body (row heights, label heights, label widths) scaled to
        // the chosen size, rounded up so text is never clipped.
        public static int Scale(int basePxMeasure, TextSizeStep step)
            => (int)Math.Ceiling(basePxMeasure * (double)BodyPx(step) / BasePx);
    }
}
