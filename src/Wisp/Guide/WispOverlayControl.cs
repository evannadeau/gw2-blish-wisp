using System;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wisp.UserInterface;

namespace Wisp.Guide
{
    /// <summary>
    /// Paints the in-world wisp on Blish's flat UI layer, where WispGuideEntity says it is on screen this frame.
    /// Used only while BhudLens captures Blish's 3D layer and the wisp is set to Over Game UI: see WispGuideEntity.Render.
    /// </summary>
    internal sealed class WispOverlayControl : Control
    {
        private readonly AsyncTexture2D texture;
        private bool pending;
        private Vector2 centre;
        private float sizePx;

        public WispOverlayControl(AsyncTexture2D texture)
        {
            this.texture = texture;
            this.Parent = GameService.Graphics.SpriteScreen;
            this.Location = Point.Zero;
            this.Size = GameService.Graphics.SpriteScreen.Size;
            this.ZIndex = 0; // under Blish's windows
            this.ClipsBounds = false;
            GameService.Graphics.SpriteScreen.Resized += this.SpriteScreen_Resized;
        }

        // The 3D world renders before the UI paints, so what is set here is painted in the same frame, once.
        public void Show(float x, float y, float size)
        {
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
            var tex = this.texture?.Texture;
            if (!this.pending || tex == null || tex.IsDisposed)
            {
                return;
            }

            this.pending = false;
            var origin = new Vector2(tex.Width * 0.5f, tex.Height * 0.5f);
            var scale = new Vector2(this.sizePx / Math.Max(1, tex.Width), this.sizePx / Math.Max(1, tex.Height));

            // The control sits at the SpriteScreen origin, so absolute and local coordinates coincide.
            spriteBatch.Draw(tex, this.centre, null, UiStyle.ProgressFill, 0f, origin, scale, SpriteEffects.None, 0f);
        }

        private void SpriteScreen_Resized(object sender, ResizedEventArgs e) => this.Size = e.CurrentSize;
    }
}
