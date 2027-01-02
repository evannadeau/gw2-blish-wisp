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

        // Null if Blish doesn't know the id.
        private readonly AsyncTexture2D game;
        private readonly AsyncTexture2D over;

        public BadgePainter(BadgePicture picture, ITextureService textures)
        {
            this.picture = picture;
            this.own = textures?.GetRefTexture(picture.File);
            this.game = AsyncTexture2D.FromAssetId(picture.AssetId);
            this.over = picture.Over is null ? null : AsyncTexture2D.FromAssetId(picture.Over.AssetId);
        }

        public void Draw(SpriteBatch spriteBatch, Control control, Rectangle box)
        {
            if (IsIn(this.game))
            {
                DrawGame(spriteBatch, control, box, this.game, this.picture);

                if (IsIn(this.over))
                {
                    DrawGame(spriteBatch, control, box, this.over, this.picture.Over);
                }
            }
            else if (this.own != null && this.own.HasTexture)
            {
                spriteBatch.DrawOnCtrl(control, this.own, box, IconStyle.Badge);
            }
        }

        // Blish puts its error picture in place of one it couldn't load.
        private static bool IsIn(AsyncTexture2D texture) => texture != null && texture.HasSwapped && texture.Texture != ContentService.Textures.Error;

        private static void DrawGame(SpriteBatch spriteBatch, Control control, Rectangle box, AsyncTexture2D texture, BadgePicture picture)
        {
            var source = texture.Bounds;
            source.Inflate(-picture.Margin, -picture.Margin);
            spriteBatch.DrawOnCtrl(control, texture, box, source, picture.Tint);
        }
    }
}
