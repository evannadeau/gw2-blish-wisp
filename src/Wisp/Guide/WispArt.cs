using System.Diagnostics;
using Blish_HUD.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wisp.Interfaces;

namespace Wisp.Guide
{
    // One picture of the wisp, to be drawn over the ones before it. Centre and size are in units of the wisp's own size, from its
    // middle, Y down; Source is the part of the texture (0 to 1).
    internal readonly struct WispLayerPicture
    {
        public WispLayerPicture(Texture2D texture, Vector2 centre, float size, float alpha, Vector2 sourceMin, Vector2 sourceMax)
        {
            this.Texture = texture;
            this.Centre = centre;
            this.Size = size;
            this.Alpha = alpha;
            this.SourceMin = sourceMin;
            this.SourceMax = sourceMax;
        }

        public Texture2D Texture { get; }

        public Vector2 Centre { get; }

        public float Size { get; }

        public float Alpha { get; }

        public Vector2 SourceMin { get; }

        public Vector2 SourceMax { get; }
    }

    // 0.19.1: the animated wisp as a stack of pictures: a halo behind, the flame (one frame fading into the next) and the light
    // on top. Every way of drawing the wisp uses this, so it looks the same in 3D and 2D.
    internal sealed class WispArt
    {
        // The drawing leaves room around the flame for its glow, so it is drawn this much larger than the old icon was.
        public const float Scale = 1.2f;

        // The middle of the orb, below the middle of the picture.
        private const float OrbY = 0.24f;

        private readonly AsyncTexture2D flame;
        private readonly AsyncTexture2D light;
        private readonly AsyncTexture2D halo;
        private readonly WispAnimation animation = new WispAnimation(System.Environment.TickCount);
        private readonly Stopwatch stopwatch = Stopwatch.StartNew();

        public WispArt(ITextureService textures)
        {
            this.flame = textures.GetRefTexture("wisp_flame.png");
            this.light = textures.GetRefTexture("wisp_light.png");
            this.halo = textures.GetRefTexture("wisp_halo.png");
        }

        // The pictures for this moment, back to front, into a list the caller keeps. False while a texture isn't there.
        public bool TryGet(WispLayerPicture[] pictures)
        {
            if (!IsReady(this.flame) || !IsReady(this.light) || !IsReady(this.halo))
            {
                return false;
            }

            var pose = this.animation.At(this.stopwatch.Elapsed.TotalSeconds);
            pictures[0] = Whole(this.halo.Texture, new Vector2(0, OrbY * Scale), Scale * (1.05f + (0.3f * pose.Light)), 0.45f + (0.5f * pose.Light));
            pictures[1] = this.Flame(pose.Frame, 1f);
            pictures[2] = this.Flame(pose.NextFrame, pose.Mix);
            pictures[3] = Whole(this.light.Texture, Vector2.Zero, Scale, 0.15f + (0.85f * pose.Light));
            return true;
        }

        public const int PictureCount = 4;

        public static void Draw(SpriteBatch spriteBatch, WispLayerPicture[] pictures, Vector2 centre, float size, float alpha)
        {
            foreach (var picture in pictures)
            {
                var w = picture.Texture.Width;
                var h = picture.Texture.Height;
                var min = picture.SourceMin;
                var max = picture.SourceMax;
                var source = new Rectangle((int)System.Math.Round(min.X * w), (int)System.Math.Round(min.Y * h), (int)System.Math.Round((max.X - min.X) * w), (int)System.Math.Round((max.Y - min.Y) * h));
                var scale = size * picture.Size / source.Width;
                spriteBatch.Draw(picture.Texture, centre + (picture.Centre * size), source, Color.White * (picture.Alpha * alpha), 0f, new Vector2(source.Width * 0.5f, source.Height * 0.5f), scale, SpriteEffects.None, 0f);
            }
        }

        private static bool IsReady(AsyncTexture2D texture) => texture?.Texture != null && !texture.Texture.IsDisposed;

        private static WispLayerPicture Whole(Texture2D texture, Vector2 centre, float size, float alpha)
            => new WispLayerPicture(texture, centre, size, alpha, Vector2.Zero, Vector2.One);

        private WispLayerPicture Flame(int frame, float alpha)
        {
            const float Cell = 1f / WispAnimation.Columns;
            var min = new Vector2(frame % WispAnimation.Columns * Cell, frame / WispAnimation.Columns * Cell);
            return new WispLayerPicture(this.flame.Texture, Vector2.Zero, Scale, alpha, min, min + new Vector2(Cell));
        }
    }
}
