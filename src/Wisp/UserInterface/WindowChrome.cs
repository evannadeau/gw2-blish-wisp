using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wisp.Services;

namespace Wisp.UserInterface
{
    // 0.12.6: what the Target List and the Inspector share. Both blank Blish's fixed 32 px title and draw their own
    // at a size that follows the window's text-size setting; both have a "overlay" mode (no window body, an optional
    // see-through backdrop) flipped by a title-bar glyph.
    public static class WindowChrome
    {
        // Where the title starts: right of the emblem, inside the 40 px title bar.
        public const int TitleX = 58;
        public const int TitleBarHeight = 40;
        public const int GlyphSize = 20;

        // The overlay glyph sits left of the close button; its hit box and its painted rectangle are the same.
        public static Rectangle OverlayGlyphRect(int windowWidth) => new Rectangle(windowWidth - 64, 12, GlyphSize, GlyphSize);

        // Draws the title at the font for the step, trimmed with an ellipsis (measured with that same font) so it
        // never runs under the title-bar buttons. rightReserve is the width kept free on the right.
        public static void DrawTitle(SpriteBatch spriteBatch, Control window, string title, TextSizeStep step, int rightReserve)
        {
            var font = UiStyle.TitleFontFor(step);
            var width = System.Math.Max(window.Width - TitleX - rightReserve, 20);
            var text = StringUtils.TrimNameToWidth(title, width, font);
            spriteBatch.DrawStringOnCtrl(window, text, font, new Rectangle(TitleX, 0, width, TitleBarHeight - 2), UiStyle.TextPrimary, false, false, 0, HorizontalAlignment.Left, VerticalAlignment.Middle);
        }

        // Overlay mode's only backdrop: the body region at opacity percent (0 = nothing drawn).
        public static void PaintOverlayBackdrop(SpriteBatch spriteBatch, Control window, int opacityPercent)
        {
            var alpha = TextSize.OverlayAlpha(opacityPercent);

            if (alpha > 0f)
            {
                spriteBatch.DrawOnCtrl(window, ContentService.Textures.Pixel, WindowBodyPainter.BodyRegion(window), new Color(12, 11, 9) * alpha);
            }
        }
    }
}
