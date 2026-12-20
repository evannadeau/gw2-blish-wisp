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

        // 0.12.8: the textured panel both windows use (asset 155985, the main Wisp window's), with its regions.
        public const int PanelAssetId = 155985;
        public static readonly Rectangle PanelBackgroundRegion = new Rectangle(PanelRegions.Background[0], PanelRegions.Background[1], PanelRegions.Background[2], PanelRegions.Background[3]);
        public static readonly Rectangle PanelContentRegion = new Rectangle(PanelRegions.Content[0], PanelRegions.Content[1], PanelRegions.Content[2], PanelRegions.Content[3]);

        // 0.12.14: the Target List and the Inspector crop the panel art's top band, so the content starts just under the
        // 40 px title bar. The full art has 45 px between the region's top and the content (71 - 26) which Blish draws
        // below the title bar, a wide blank band. Cropping all but CompactTopPad of it keeps the frame's sides and
        // bottom, shrinks the window (and Fit to content) by CompactTopTrim, and leaves the content region as it was. The
        // main Wisp window keeps the full PanelBackgroundRegion.
        public static readonly Rectangle CompactBackgroundRegion = new Rectangle(PanelRegions.CompactBackground[0], PanelRegions.CompactBackground[1], PanelRegions.CompactBackground[2], PanelRegions.CompactBackground[3]);

        // 0.12.17: a content rectangle on the panel art with the given left/right insets (WindowTopLayout.ContentRect).
        public static Rectangle ContentRect(int left, int right)
        {
            var r = WindowTopLayout.ContentRect(left, right);
            return new Rectangle(r[0], r[1], r[2], r[3]);
        }

        // The overlay glyph sits left of the close button; its hit box and its painted rectangle are the same.
        public static Rectangle OverlayGlyphRect(int windowWidth) => new Rectangle(windowWidth - 64, 12, GlyphSize, GlyphSize);

        // 0.12.12: the Inspector's Clear (eraser) button, left of the overlay glyph; the title keeps clear of both.
        public static Rectangle InspectorClearRect(int windowWidth) => new Rectangle(TitleBarLayout.InspectorClearX(windowWidth), TitleBarLayout.ButtonY, TitleBarLayout.ButtonSize, TitleBarLayout.ButtonSize);

        public const int InspectorTitleReserve = 132;

        // 0.12.9: the Wisp window's two "open" buttons, left of its close button, painted and hit-tested by the window
        // (Blish clips child controls out of the title bar). 24 px so they stay readable at 4K; the Target List's
        // own overlay glyph (w-64) and the Wisp emblem, title and sidebar are not in this strip.
        public const int OpenButtonSize = TitleBarLayout.ButtonSize;

        public static Rectangle TargetListButtonRect(int windowWidth) => new Rectangle(TitleBarLayout.TargetListX(windowWidth), TitleBarLayout.ButtonY, OpenButtonSize, OpenButtonSize);

        public static Rectangle InspectorButtonRect(int windowWidth) => new Rectangle(TitleBarLayout.InspectorX(windowWidth), TitleBarLayout.ButtonY, OpenButtonSize, OpenButtonSize);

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
