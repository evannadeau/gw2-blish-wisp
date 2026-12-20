using System;
using System.Diagnostics;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wisp.Services;
using Wisp.UserInterface;

namespace Wisp.Guide
{
    /// <summary>
    /// The 2D wisp (0.12.0): a full-screen, transparent, mouse-transparent Blish control on SpriteScreen that
    /// paints the wisp in a fixed box. The box is anchored to a fixed screen position (not the character, so
    /// the box does not move with the camera). The angle is camera yaw vs the ground bearing to the target
    /// (DirectionMath) and the vertical angle is target elevation vs camera pitch; the motion is ScreenWispMotion (pure, tested).
    /// </summary>
    internal sealed class ScreenWispControl : Control
    {
        private readonly AsyncTexture2D texture;
        private readonly SettingEntry<int> boxPct;
        private readonly SettingEntry<int> spritePct;
        private readonly SettingEntry<int> offsetX;
        private readonly SettingEntry<int> offsetY;
        private static readonly Logger Logger = Logger.GetLogger<ScreenWispControl>();

        private readonly SettingEntry<int> smoothingMs;
        private readonly SettingEntry<bool> diagnostics;
        private readonly LogGate logGate = new LogGate(1.0);
        private readonly ScreenWispMotion motion = new ScreenWispMotion();
        private readonly Stopwatch stopwatch = Stopwatch.StartNew();
        private bool hasTarget;
        private Vector3 target;
        private bool heightKnown;
        private double lastSeconds = -1;

        public ScreenWispControl(AsyncTexture2D texture, SettingEntry<int> boxPct, SettingEntry<int> spritePct, SettingEntry<int> offsetX, SettingEntry<int> offsetY, SettingEntry<int> smoothingMs, SettingEntry<bool> diagnostics)
        {
            this.texture = texture;
            this.boxPct = boxPct;
            this.spritePct = spritePct;
            this.offsetX = offsetX;
            this.offsetY = offsetY;
            this.smoothingMs = smoothingMs;
            this.diagnostics = diagnostics;
            this.Parent = GameService.Graphics.SpriteScreen;
            this.Location = Point.Zero;
            this.Size = GameService.Graphics.SpriteScreen.Size;
            this.ClipsBounds = false;
            GameService.Graphics.SpriteScreen.Resized += this.SpriteScreen_Resized;
        }

        public void SetTarget(Vector3 position, bool heightKnown)
        {
            this.target = position;
            this.heightKnown = heightKnown;
            this.hasTarget = true;
        }

        public void ClearTarget() => this.hasTarget = false;

        public void NotifyMapChanged() => this.motion.Reset();

        protected override CaptureType CapturesInput() => CaptureType.None;

        protected override void DisposeControl()
        {
            GameService.Graphics.SpriteScreen.Resized -= this.SpriteScreen_Resized;
            base.DisposeControl();
        }

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds)
        {
            var mumble = GameService.Gw2Mumble;
            if (!this.hasTarget || !mumble.IsAvailable || !GameService.GameIntegration.Gw2Instance.IsInGame || mumble.UI.IsMapOpen)
            {
                // Out of sight: restart the easing so it does not glide in from a stale spot.
                this.motion.Reset();
                this.lastSeconds = -1;
                return;
            }

            var tex = this.texture?.Texture;
            if (tex == null || tex.IsDisposed)
            {
                return;
            }

            var now = this.stopwatch.Elapsed.TotalSeconds;
            var dt = this.lastSeconds < 0 ? 0f : (float)(now - this.lastSeconds);
            this.lastSeconds = now;

            // The raw position steps on the same Mumble ticks as the camera, so the bearing is self-consistent.
            var rawMumble = mumble.RawClient.AvatarPosition;
            var player = MumbleSpace.ToWorld(rawMumble.X, rawMumble.Y, rawMumble.Z);
            var fwd = mumble.PlayerCamera.Forward;
            var bearing = DirectionMath.Compute(player.X, player.Y, player.Z, fwd.X, fwd.Y, this.target.X, this.target.Y, this.target.Z, this.heightKnown);
            var pitch = ScreenWispMath.CameraPitch(fwd.X, fwd.Y, fwd.Z);
            float? vertical = bearing.HeightDelta.HasValue ? ScreenWispMath.Elevation(bearing.GroundMetres, bearing.HeightDelta) - pitch : (float?)null;

            // Sizes follow the screen height, read every frame, so a resize or UI scale change just works.
            var screen = GameService.Graphics.SpriteScreen.Size;
            var box = ScreenWispMath.BoxPx(this.boxPct != null ? this.boxPct.Value : ScreenWispMath.DefaultBoxPct, screen.Y);
            var basis = ScreenWispMath.SpriteBasisPx(this.spritePct != null ? this.spritePct.Value : ScreenWispMath.DefaultSpritePct, screen.Y);
            var smoothing = ScreenWispMath.ClampSmoothing(this.smoothingMs != null ? this.smoothingMs.Value : ScreenWispMath.DefaultSmoothingMs);
            var frame = this.motion.Update(dt, smoothing, bearing.RelativeRadians, vertical, bearing.GroundMetres, bearing.DistanceMetres, bearing.Arrived, box, basis);

            if (this.diagnostics != null && this.diagnostics.Value && this.logGate.TryPass(now))
            {
                Logger.Info("Wisp screen: target (" + this.target.X.ToString("F1") + ", " + this.target.Y.ToString("F1") + ", " + this.target.Z.ToString("F1") + "), player ("
                    + player.X.ToString("F1") + ", " + player.Y.ToString("F1") + ", " + player.Z.ToString("F1") + "), bearingRel " + bearing.RelativeRadians.ToString("F3")
                    + " rad, elevation " + ScreenWispMath.Elevation(bearing.GroundMetres, bearing.HeightDelta).ToString("F3") + ", pitch " + pitch.ToString("F3") + ", vertical " + (vertical.HasValue ? vertical.Value.ToString("F3") : "n/a") + ", nudge " + ScreenWispMath.NudgeFraction(vertical).ToString("F3")
                    + ", ground " + bearing.GroundMetres.ToString("F1") + " m, arrived " + bearing.Arrived + ", pos (" + frame.OffsetX.ToString("F0") + ", " + frame.OffsetY.ToString("F0") + ") px");
            }

            ScreenWispMath.AnchorCentre(screen.X, screen.Y, this.offsetX != null ? this.offsetX.Value : 0, this.offsetY != null ? this.offsetY.Value : 0, out var cx, out var cy);

            var origin = new Vector2(tex.Width * 0.5f, tex.Height * 0.5f);
            var scale = frame.SizePx / Math.Max(1, Math.Max(tex.Width, tex.Height));
            var pos = new Vector2(cx + frame.OffsetX, cy + frame.OffsetY);
            // The control sits at the SpriteScreen origin, so absolute and local coordinates coincide.
            spriteBatch.Draw(tex, pos, null, UiStyle.ProgressFill * frame.Alpha, 0f, origin, scale, SpriteEffects.None, 0f);
        }

        private void SpriteScreen_Resized(object sender, ResizedEventArgs e) => this.Size = e.CurrentSize;
    }
}
