using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Wisp.UserInterface.Controls
{
    // 1.1.0: the heading of a part of the Target List that folds: a band that lights up under the mouse, with the game's own arrow for
    // folding, as on Blish's panels. It was a typed "v" or ">". The text is a Label on top.
    public class SectionHeading : Panel
    {
        // Points down. The arrow itself is the middle of the picture, 18 of its 32 px.
        private const int ArrowAssetId = 155953;
        private static readonly Rectangle ArrowSource = new Rectangle(8, 7, 18, 18);

        private readonly AsyncTexture2D arrow = AsyncTexture2D.FromAssetId(ArrowAssetId);

        public bool Folded { get; set; }

        // Where the text starts.
        public int TextLeft => this.Height + 2;

        public override void PaintBeforeChildren(SpriteBatch spriteBatch, Rectangle bounds)
        {
            base.PaintBeforeChildren(spriteBatch, bounds);
            spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, bounds, this.MouseOver ? UiStyle.CardBackgroundHover : UiStyle.CardBackground);

            if (this.arrow?.HasTexture != true)
            {
                return;
            }

            // Turned around its middle, so it's placed by that.
            var size = this.Height - 4;
            spriteBatch.DrawOnCtrl(
                this,
                this.arrow,
                new Rectangle(this.Height / 2, this.Height / 2, size, size),
                ArrowSource,
                this.MouseOver ? Color.White : UiStyle.Accent,
                this.Folded ? -MathHelper.PiOver2 : 0f,
                new Vector2(ArrowSource.Width / 2f, ArrowSource.Height / 2f));
        }
    }
}
