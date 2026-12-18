// The pure part of the screen-space wisp (0.12.0, radar since 0.12.2): where it sits inside its box, how big it is, and how it
// is eased toward that every render frame. No Blish or MonoGame types (plain floats), so the test project
// compiles this file directly.
//
// The wisp is a radar of the ground bearing relative to the camera (0.12.2). rel = ground bearing to the
// target minus camera yaw (DirectionMath.RelativeRadians, the arrows' angle), in (-pi, pi]: dead ahead sits in
// the centre, 90 degrees right/left on the right/left edge, directly behind at the bottom edge. Elevation and
// camera pitch only add a small secondary nudge, and only for a target whose height is known, so a camera that
// is normally pitched down cannot bias the dot upward.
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

        // The vertical nudge (elevation minus camera pitch, known heights only) is at most this fraction of
        // the box half-size, reached at VerticalFullRadians; the wisp shrinks by BehindSizeFactor when the
        // target is behind (more than 90 degrees off).
        public const float VerticalNudgeFraction = 0.25f;
        public const float VerticalFullRadians = 0.7f;
        public const float BehindSizeFactor = 0.75f;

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
        // not known (a wiki ground coordinate); callers pass no vertical term then.
        public static float Elevation(float groundMetres, float? heightDelta)
            => heightDelta.HasValue ? (float)Math.Atan2(heightDelta.Value, Math.Max(groundMetres, 0.001f)) : 0f;

        // The unsmoothed offset from the box centre. relativeRadians: ground bearing minus camera yaw,
        // positive = target to the right. x = sin(rel) (0 ahead, the side edge at 90, back to 0 behind) and
        // y = max(0, -cos(rel)) down (0 up to 90 degrees, the bottom edge directly behind), so the distance
        // from the centre only grows with |rel| and reaches the edge at 90 degrees, sweeping round the bottom
        // to 180. verticalRadians: elevation minus camera pitch, or null when the target's height is unknown
        // (then no vertical term at all); positive = target above where the camera looks, nudging the dot up.
        // behind: more than 90 degrees off.
        public static void DesiredOffset(float relativeRadians, float? verticalRadians, float boxPx, out float x, out float y, out bool behind)
        {
            var half = boxPx * 0.5f;
            var rel = relativeRadians;
            behind = Math.Abs(rel) > (float)(Math.PI / 2.0);
            var px = (float)Math.Sin(rel);
            var py = Math.Max(0f, -(float)Math.Cos(rel));

            if (verticalRadians.HasValue)
            {
                var v = Math.Max(-1f, Math.Min(1f, verticalRadians.Value / VerticalFullRadians));
                py -= v * VerticalNudgeFraction;
            }

            // Stay inside the circle of the box.
            var len = (float)Math.Sqrt((px * px) + (py * py));
            if (len > 1f)
            {
                px /= len;
                py /= len;
            }

            x = px * half;
            y = py * half;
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

        public ScreenWispFrame Update(float dt, float smoothingMs, float relativeRadians, float? verticalRadians, float groundMetres, float distanceMetres, bool arrived, float boxPx, float spriteBasisPx)
        {
            dt = Math.Min(ScreenWispMath.MaxDtSeconds, Math.Max(0f, dt));
            this.clock += dt;

            float tx = 0f;
            float ty = 0f;
            var pinned = false;
            if (!arrived)
            {
                ScreenWispMath.DesiredOffset(relativeRadians, verticalRadians, boxPx, out tx, out ty, out pinned);
            }

            var tSize = ScreenWispMath.SizeFor(distanceMetres, spriteBasisPx) * (pinned ? ScreenWispMath.BehindSizeFactor : 1f);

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
