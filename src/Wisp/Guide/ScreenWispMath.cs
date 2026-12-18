// The pure part of the screen-space wisp (0.12.0): where it sits inside its box, how big it is, and how it
// is eased toward that every render frame. No Blish or MonoGame types (plain floats), so the test project
// compiles this file directly.
//
// The box is a window onto the target's direction in camera space. Horizontal angle = ground bearing to the
// target minus camera yaw (DirectionMath.RelativeRadians, the arrows' angle). Vertical angle = elevation from
// the player to the target (height difference over ground distance) minus camera pitch. The wisp is a compass
// dot: it sits at the direction of that (horizontal, vertical) pair round the box centre, at a radius that
// grows with the angle off-axis and pins at the box edge (0.12.1: edge at 20 degrees, so a modest turn swings
// it far). Looking up moves the wisp down, turning right moves it left, and aiming straight at the target
// puts it in the centre.
//
// Why a screen wisp: the world wisp is a 3D object positioned from Mumble data that only changes on the
// game's ticks, so any residual step shows as jitter in the world. Here the camera input still steps, but the
// wisp is eased toward it with a time-based exponential every frame, so a step is a short glide.
using System;

namespace Wisp.Guide
{
    public readonly struct ScreenWispFrame
    {
        public ScreenWispFrame(float offsetX, float offsetY, float sizePx, float alpha)
        {
            this.OffsetX = offsetX;
            this.OffsetY = offsetY;
            this.SizePx = sizePx;
            this.Alpha = alpha;
        }

        // From the box centre, screen pixels (X right, Y down).
        public float OffsetX { get; }

        public float OffsetY { get; }

        // Side of the (square) wisp sprite, pixels, pulse included.
        public float SizePx { get; }

        public float Alpha { get; }
    }

    public static class ScreenWispMath
    {
        // Sizes are relative to the screen height (a 4K screen and a 1080p one look alike), as percentages.
        public const int MinBoxPct = 10;
        public const int MaxBoxPct = 100;
        public const int DefaultBoxPct = 45;

        // The box sits at the horizontal middle of the screen and this fraction of the way down (a bit above
        // the vertical middle, where the character usually stands), plus the user's X/Y offsets.
        public const int MinSpritePct = 40;
        public const int MaxSpritePct = 300;
        public const int DefaultSpritePct = 100;

        public const float AnchorYFraction = 0.42f;

        // Within this ground distance the target counts as reached: the wisp sits in the centre and pulses.
        public const float SettleGroundMetres = 3f;

        // The wisp sits on a compass dot: its angle round the box centre is the direction of the target in
        // camera space, its radius grows with the angle off-axis and reaches the box edge at this many radians
        // (about 20 degrees); beyond that the wisp
        // pins at the edge and shrinks (PinnedSizeFactor) to say it is off-axis.
        public const float HalfWindowRadians = 0.35f;
        public const float PinnedSizeFactor = 0.75f;

        // Size grows as the target gets nearer, linear in distance between these, as a fraction of the screen height (times the size % setting).
        public const float NearMetres = 5f;
        public const float FarMetres = 100f;
        public const float NearSizeFraction = 0.055f;
        public const float FarSizeFraction = 0.025f;

        public const float BobAmplitudeFraction = 0.01f;
        public const float BobRadiansPerSecond = 2.4f;
        public const float PulseAmplitude = 0.12f;
        public const float PulseRadiansPerSecond = 7f;

        // Smoothing setting (ms): the easing time constant, a step glides in about three times this. 0 = off.
        public const int MinSmoothingMs = 0;
        public const int MaxSmoothingMs = 300;
        public const int DefaultSmoothingMs = 140;
        public const float MaxDtSeconds = 0.1f;

        public static int ClampSmoothing(int ms) => Math.Min(MaxSmoothingMs, Math.Max(MinSmoothingMs, ms));

        public static int ClampBoxPct(int pct) => Math.Min(MaxBoxPct, Math.Max(MinBoxPct, pct));

        public static int ClampSpritePct(int pct) => Math.Min(MaxSpritePct, Math.Max(MinSpritePct, pct));

        // Pixel sizes for the current screen: the box (travel area side) and the sprite basis fed to SizeFor.
        public static float BoxPx(int boxPct, float screenH) => ClampBoxPct(boxPct) / 100f * screenH;

        public static float SpriteBasisPx(int spritePct, float screenH) => ClampSpritePct(spritePct) / 100f * screenH;

        // Fixed anchor: never depends on the camera or the character.
        public static void AnchorCentre(float screenW, float screenH, float offsetX, float offsetY, out float cx, out float cy)
        {
            cx = (screenW * 0.5f) + offsetX;
            cy = (screenH * AnchorYFraction) + offsetY;
        }

        // Wisp sprite size for a distance (3-D when the height is known, else ground), before the pulse.
        public static float SizeFor(float distanceMetres, float spriteBasisPx)
        {
            var t = Clamp01((distanceMetres - NearMetres) / (FarMetres - NearMetres));
            return spriteBasisPx * (NearSizeFraction + ((FarSizeFraction - NearSizeFraction) * t));
        }

        // Camera pitch from its forward vector: radians, positive = looking up.
        public static float CameraPitch(float fx, float fy, float fz)
        {
            var ground = (float)Math.Sqrt((fx * fx) + (fy * fy));
            return (float)Math.Atan2(fz, ground);
        }

        // Elevation of the target seen from the player: positive = the target is above. 0 when the height is
        // not known (a wiki ground coordinate): then only the camera pitch moves the wisp vertically.
        public static float Elevation(float groundMetres, float? heightDelta)
            => heightDelta.HasValue ? (float)Math.Atan2(heightDelta.Value, Math.Max(groundMetres, 0.001f)) : 0f;

        // The unsmoothed offset from the box centre. horizontalRadians: target bearing minus camera yaw,
        // positive = target to the right. verticalRadians: target elevation minus camera pitch, positive =
        // target above where the camera looks. pinned: an axis hit the box edge.
        public static void DesiredOffset(float horizontalRadians, float verticalRadians, float boxPx, out float x, out float y, out bool pinned)
        {
            var half = boxPx * 0.5f;
            var off = (float)Math.Sqrt((horizontalRadians * horizontalRadians) + (verticalRadians * verticalRadians));
            pinned = off > HalfWindowRadians;
            if (off < 1e-6f)
            {
                x = 0f;
                y = 0f;
                return;
            }

            // Direction round the centre (0 = up, clockwise) at a radius that grows with the angle off-axis.
            var radius = Math.Min(1f, off / HalfWindowRadians) * half;
            x = (horizontalRadians / off) * radius;
            y = -(verticalRadians / off) * radius;
        }

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }

    // The easing and animation state for one on-screen wisp. Call Update once per rendered frame.
    public sealed class ScreenWispMotion
    {
        private float x;
        private float y;
        private float size;
        private float clock;
        private bool primed;

        public void Reset() => this.primed = false;

        public ScreenWispFrame Update(float dt, float smoothingMs, float horizontalRadians, float verticalRadians, float groundMetres, float distanceMetres, bool arrived, float boxPx, float spriteBasisPx)
        {
            dt = Math.Min(ScreenWispMath.MaxDtSeconds, Math.Max(0f, dt));
            this.clock += dt;

            float tx = 0f;
            float ty = 0f;
            var pinned = false;
            if (!arrived)
            {
                ScreenWispMath.DesiredOffset(horizontalRadians, verticalRadians, boxPx, out tx, out ty, out pinned);
            }

            var tSize = ScreenWispMath.SizeFor(distanceMetres, spriteBasisPx) * (pinned ? ScreenWispMath.PinnedSizeFactor : 1f);

            if (!this.primed || smoothingMs <= 0f)
            {
                this.x = tx;
                this.y = ty;
                this.size = tSize;
                this.primed = true;
            }
            else
            {
                var a = 1f - (float)Math.Exp(-dt / (smoothingMs / 1000f));
                this.x += (tx - this.x) * a;
                this.y += (ty - this.y) * a;
                this.size += (tSize - this.size) * a;
            }

            var bob = (float)Math.Sin(this.clock * ScreenWispMath.BobRadiansPerSecond) * ScreenWispMath.BobAmplitudeFraction * boxPx;
            var settled = arrived || groundMetres < ScreenWispMath.SettleGroundMetres;
            var pulse = settled ? 1f + (ScreenWispMath.PulseAmplitude * (float)Math.Sin(this.clock * ScreenWispMath.PulseRadiansPerSecond)) : 1f;
            var alpha = settled ? 0.85f + (0.15f * (float)Math.Sin(this.clock * ScreenWispMath.PulseRadiansPerSecond)) : 0.9f;

            return new ScreenWispFrame(this.x, this.y + bob, this.size * pulse, alpha);
        }
    }
}
