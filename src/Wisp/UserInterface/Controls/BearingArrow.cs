// Adapted from Quarry PR #8 by Matsadura (MIT), https://github.com/ArranPell/Quarry/pull/8
// The idea and the drawing (a free-rotating line arrow, a tail-to-tip shaft and two head strokes at +-0.55
// rad, redrawn every frame from Mumble, a dot when you are close) are theirs. The angle comes from
// DirectionMath, which Wisp shares with any later in-world guide.
using System;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wisp.Services;

namespace Wisp.UserInterface.Controls
{
    // Which way the target is, relative to where the camera looks. Paint runs every frame (nothing here is
    // cached into a texture) and reads the camera and player from Mumble, so the arrow turns with the camera
    // on the very frame it moves. The Target only changes at the owner's refresh rate. Nothing in Paint
    // allocates, and the angle is never quantised.
    public class BearingArrow : Control
    {
        public const int Side = Wisp.Models.IconStyle.ArrowSize;

        private const float Thickness = 2f;
        private const float HeadAngle = 0.55f;

        // The spot isn't exact.
        public const float FaintStrength = 0.6f;

        private static readonly Color Ink = UiStyle.Accent;
        private static readonly Color Shadow = Color.Black * 0.7f;

        private Vector3 target;
        private bool heightKnown;
        private float strength = 1f;
        private bool hasTarget;

        public BearingArrow()
        {
            this.Size = new Point(Side, Side);
        }

        // dim: the position is only a wiki ground coordinate, so the direction is good but not exact.
        public void SetTarget(Vector3 position, bool heightKnown, bool dim)
        {
            this.target = position;
            this.heightKnown = heightKnown;
            this.strength = dim ? FaintStrength : 1f;
            this.hasTarget = true;
        }

        public void ClearTarget() => this.hasTarget = false;

        protected override CaptureType CapturesInput() => CaptureType.None;

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds)
        {
            if (!this.hasTarget || !GameService.Gw2Mumble.IsAvailable)
            {
                return;
            }

            var player = GameService.Gw2Mumble.PlayerCharacter.Position;
            var facing = GameService.Gw2Mumble.PlayerCamera.Forward;
            var bearing = DirectionMath.Compute(player.X, player.Y, player.Z, facing.X, facing.Y, this.target.X, this.target.Y, this.target.Z, this.heightKnown);

            Draw(spriteBatch, this.AbsoluteBounds, bearing.Arrived ? (float?)null : bearing.RelativeRadians, this.AbsoluteOpacity() * this.strength);
        }

        // Also for the help window. abs: on the screen. radians: 0 = up, positive = clockwise; null draws the dot for "you're there".
        public static void Draw(SpriteBatch spriteBatch, Rectangle abs, float? radians, float opacity)
        {
            var centre = new Vector2(abs.X + (abs.Width * 0.5f), abs.Y + (abs.Height * 0.5f));
            var radius = (Math.Min(abs.Width, abs.Height) * 0.5f) - 1f;
            var ink = Ink * opacity;
            var shadow = Shadow * opacity;

            if (radians is null)
            {
                Line(spriteBatch, centre + Vector2.One - new Vector2(2.5f, 0f), centre + Vector2.One + new Vector2(2.5f, 0f), shadow, 5f);
                Line(spriteBatch, centre - new Vector2(2.5f, 0f), centre + new Vector2(2.5f, 0f), ink, 5f);
                return;
            }

            DrawArrow(spriteBatch, centre + Vector2.One, radius, radians.Value, shadow);
            DrawArrow(spriteBatch, centre, radius, radians.Value, ink);
        }

        // theta: 0 = up, positive = clockwise on screen.
        private static void DrawArrow(SpriteBatch spriteBatch, Vector2 centre, float radius, float theta, Color color)
        {
            var dir = new Vector2((float)Math.Sin(theta), -(float)Math.Cos(theta));
            var tip = centre + (dir * radius);
            var tail = centre - (dir * radius);
            var head = radius * 0.6f;

            Line(spriteBatch, tail, tip, color, Thickness);
            Line(spriteBatch, tip, tip + (Rotate(-dir, HeadAngle) * head), color, Thickness);
            Line(spriteBatch, tip, tip + (Rotate(-dir, -HeadAngle) * head), color, Thickness);
        }

        private static Vector2 Rotate(Vector2 v, float radians)
        {
            var cos = (float)Math.Cos(radians);
            var sin = (float)Math.Sin(radians);
            return new Vector2((v.X * cos) - (v.Y * sin), (v.X * sin) + (v.Y * cos));
        }

        // A 1x1 pixel stretched and rotated: float position, so a slow camera turn moves it sub-pixel.
        private static void Line(SpriteBatch spriteBatch, Vector2 from, Vector2 to, Color color, float thickness)
        {
            var delta = to - from;
            var angle = (float)Math.Atan2(delta.Y, delta.X);
            spriteBatch.Draw(ContentService.Textures.Pixel, from, null, color, angle, new Vector2(0f, 0.5f), new Vector2(delta.Length(), thickness), SpriteEffects.None, 0f);
        }
    }
}
