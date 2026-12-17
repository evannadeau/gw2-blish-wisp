// Adapted from Quarry PR #8 by Matsadura (MIT), https://github.com/ArranPell/Quarry/pull/8
// The idea (a small control that reads the camera and the player's position from Mumble every frame and
// shows a dot when you are close) is theirs. Differences: this arrow snaps to eight directions instead of
// rotating freely (a free arrow reads as jitter at this size), and the angle comes from DirectionMath.
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wisp.Services;

namespace Wisp.UserInterface.Controls
{
    // Which way the target is, relative to where the camera looks. Painted each frame from cached numbers
    // (the target, set by the window at its refresh rate) and two Mumble reads, so it follows camera turns
    // smoothly without waiting for the window's refresh. Nothing in Paint allocates.
    public class BearingArrow : Control
    {
        public const int Side = 14;

        private static readonly Color Ink = UiStyle.Accent;
        private static readonly Color Shadow = Color.Black * 0.7f;
        private static readonly Vector2 PixelOrigin = new Vector2(0.5f, 0.5f);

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
            this.strength = dim ? 0.6f : 1f;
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

            var cx = bounds.Width * 0.5f;
            var cy = bounds.Height * 0.5f;

            if (bearing.Arrived)
            {
                Part(spriteBatch, this, cx + 1f, cy + 1f, 5f, 5f, 0f, Shadow * this.strength);
                Part(spriteBatch, this, cx, cy, 5f, 5f, 0f, Ink * this.strength);
                return;
            }

            var theta = DirectionMath.Octant(bearing.RelativeRadians) * ((float)System.Math.PI / 4f);
            this.DrawArrow(spriteBatch, cx + 1f, cy + 1f, theta, Shadow * this.strength);
            this.DrawArrow(spriteBatch, cx, cy, theta, Ink * this.strength);
        }

        // Three rectangles (shaft and two head strokes), laid out for an arrow pointing up and rotated
        // about the centre by theta (clockwise on screen).
        private void DrawArrow(SpriteBatch spriteBatch, float cx, float cy, float theta, Color color)
        {
            Offset(spriteBatch, cx, cy, theta, 0f, 0.5f, 2f, 11f, 0f, color);
            Offset(spriteBatch, cx, cy, theta, 2.1f, -3.9f, 2f, 6f, -(float)(System.Math.PI / 4.0), color);
            Offset(spriteBatch, cx, cy, theta, -2.1f, -3.9f, 2f, 6f, (float)(System.Math.PI / 4.0), color);
        }

        private void Offset(SpriteBatch spriteBatch, float cx, float cy, float theta, float ox, float oy, float width, float height, float partRotation, Color color)
        {
            var sin = (float)System.Math.Sin(theta);
            var cos = (float)System.Math.Cos(theta);
            var x = cx + (ox * cos) - (oy * sin);
            var y = cy + (ox * sin) + (oy * cos);
            Part(spriteBatch, this, x, y, width, height, theta + partRotation, color);
        }

        private static void Part(SpriteBatch spriteBatch, Control control, float x, float y, float width, float height, float rotation, Color color)
        {
            spriteBatch.DrawOnCtrl(control, ContentService.Textures.Pixel, new Rectangle((int)(x + 0.5f), (int)(y + 0.5f), (int)(width + 0.5f), (int)(height + 0.5f)), null, color, rotation, PixelOrigin);
        }
    }
}
