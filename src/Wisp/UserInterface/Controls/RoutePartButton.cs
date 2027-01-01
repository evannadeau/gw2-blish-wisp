using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wisp.Models;

namespace Wisp.UserInterface.Controls
{
    // 0.20.1: a card's switch for one part of its route, the points or the paths. When on, bright blue in a lit box, so
    // the color isn't the only sign. 0.33.0: gray when off, no longer in the guidance color, which looked like a third meaning.
    public class RoutePartButton : Control
    {
        public const int ButtonSize = IconStyle.RoutePartSize;
        private const int IconInset = 3;

        private readonly AsyncTexture2D icon;

        public RoutePartButton(AsyncTexture2D icon)
        {
            this.icon = icon;
            this.Size = new Point(ButtonSize, ButtonSize);
        }

        public bool Lit { get; set; }

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds)
            => Draw(spriteBatch, this, this.icon, bounds, this.Lit, this.MouseOver);

        // Also for the help window.
        public static void Draw(SpriteBatch spriteBatch, Control control, AsyncTexture2D icon, Rectangle box, bool lit, bool mouseOver)
        {
            if (lit)
            {
                spriteBatch.DrawOnCtrl(control, ContentService.Textures.Pixel, box, UiStyle.RouteShowing * 0.55f);
                spriteBatch.DrawOnCtrl(control, ContentService.Textures.Pixel, new Rectangle(box.X + 1, box.Y + 1, box.Width - 2, box.Height - 2), IconStyle.RouteOnBox);
            }

            if (icon != null && icon.HasTexture)
            {
                var color = lit ? UiStyle.RouteShowing : mouseOver ? UiStyle.TextSecondary : UiStyle.RouteOff;
                spriteBatch.DrawOnCtrl(control, icon, new Rectangle(box.X + IconInset, box.Y + IconInset, box.Width - (2 * IconInset), box.Height - (2 * IconInset)), color);
            }
        }
    }
}
