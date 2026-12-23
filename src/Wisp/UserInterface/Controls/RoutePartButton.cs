using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Wisp.UserInterface.Controls
{
    // 0.20.1: a card's switch for one part of its route, the points or the paths. Dim when off; when on, bright in a lit box,
    // so the color isn't the only sign.
    public class RoutePartButton : Control
    {
        public const int ButtonSize = 22;
        private const int IconInset = 3;

        private readonly AsyncTexture2D icon;
        private readonly Color offColor;

        public RoutePartButton(AsyncTexture2D icon, Color offColor)
        {
            this.icon = icon;
            this.offColor = offColor;
            this.Size = new Point(ButtonSize, ButtonSize);
        }

        public bool Lit { get; set; }

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds)
        {
            if (this.Lit)
            {
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, bounds, UiStyle.RouteShowing * 0.55f);
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(1, 1, bounds.Width - 2, bounds.Height - 2), new Color(10, 40, 48));
            }

            if (this.icon != null && this.icon.HasTexture)
            {
                var color = this.Lit ? UiStyle.RouteShowing : this.offColor * (this.MouseOver ? 1f : 0.6f);
                spriteBatch.DrawOnCtrl(this, this.icon, new Rectangle(IconInset, IconInset, bounds.Width - (2 * IconInset), bounds.Height - (2 * IconInset)), color);
            }
        }
    }
}
