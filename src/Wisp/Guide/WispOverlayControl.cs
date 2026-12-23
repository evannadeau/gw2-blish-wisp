using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Wisp.Guide
{
    /// <summary>
    /// Paints the in-world wisp on Blish's flat UI layer, where WispGuideEntity says it is on screen this frame.
    /// Used only while BhudLens captures Blish's 3D layer and the wisp is set to Over Game UI: see WispGuideEntity.Render.
    /// </summary>
    internal sealed class WispOverlayControl : Control
    {
        private WispLayerPicture[] pictures;
        private bool pending;
        private Vector2 centre;
        private float sizePx;

        public WispOverlayControl()
        {
            this.SpriteBatchParameters = new SpriteBatchParameters(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp);
            this.Parent = GameService.Graphics.SpriteScreen;
            this.Location = Point.Zero;
            this.Size = GameService.Graphics.SpriteScreen.Size;
            this.ZIndex = 0; // under Blish's windows
            this.ClipsBounds = false;
            GameService.Graphics.SpriteScreen.Resized += this.SpriteScreen_Resized;
        }

        // The 3D world renders before the UI paints, so what is set here is painted in the same frame, once.
        public void Show(WispLayerPicture[] pictures, float x, float y, float size)
        {
            this.pictures = pictures;
            this.centre = new Vector2(x, y);
            this.sizePx = size;
            this.pending = true;
        }

        public void Clear() => this.pending = false;

        protected override CaptureType CapturesInput() => CaptureType.None;

        protected override void DisposeControl()
        {
            GameService.Graphics.SpriteScreen.Resized -= this.SpriteScreen_Resized;
            base.DisposeControl();
        }

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds)
        {
            if (!this.pending)
            {
                return;
            }

            this.pending = false;
            // The control sits at the SpriteScreen origin, so absolute and local coordinates coincide.
            WispArt.Draw(spriteBatch, this.pictures, this.centre, this.sizePx, 1f);
        }

        private void SpriteScreen_Resized(object sender, ResizedEventArgs e) => this.Size = e.CurrentSize;
    }
}
