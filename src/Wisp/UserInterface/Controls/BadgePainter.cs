using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wisp.Interfaces;
using Wisp.Models;

namespace Wisp.UserInterface.Controls
{
    // 1.1.0: draws a badge: the game's picture once it's in, Wisp's own until then and if it never comes. Keep it for as long as it's
    // drawn: Blish lets go of a picture that nobody holds.
    public sealed class BadgePainter
    {
        private readonly BadgePicture picture;
        private readonly AsyncTexture2D own;
        private readonly AsyncTexture2D game;

        public BadgePainter(BadgePicture picture, ITextureService textures)
        {
            this.picture = picture;
            this.own = textures?.GetRefTexture(picture.File);

            // Null if Blish doesn't know the id.
            this.game = picture.AssetId == 0 ? null : AsyncTexture2D.FromAssetId(picture.AssetId);
        }

        // Blish puts its error picture in place of one it couldn't load.
        private bool HasGamePicture => this.game != null && this.game.HasSwapped && this.game.Texture != ContentService.Textures.Error;

        public void Draw(SpriteBatch spriteBatch, Control control, Rectangle box)
        {
            if (this.HasGamePicture)
            {
                var source = this.game.Bounds;
                source.Inflate(-this.picture.Margin, -this.picture.Margin);
                spriteBatch.DrawOnCtrl(control, this.game, box, source, this.picture.Tint);
            }
            else if (this.own != null && this.own.HasTexture)
            {
                spriteBatch.DrawOnCtrl(control, this.own, box, IconStyle.Badge);
            }
        }
    }
}
