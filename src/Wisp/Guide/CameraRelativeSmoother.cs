// 0.11.3: smooths the guide wisp in CAMERA-RELATIVE space. The player position and the camera both step on
// the same Mumble ticks while the wisp is drawn every frame, so smoothing the wisp's world position would put
// it out of phase with the camera. Instead each frame we take v = wispWorld - cameraPosition, low-pass filter
// v (time-based exponential, so the response does not depend on frame rate) and draw at cameraPosition +
// vSmoothed. When the camera steps, the wisp steps with it exactly; only relative motion is smoothed.
// Pure (no Blish or MonoGame types) so the test project compiles it directly.
using System;

namespace Wisp.Guide
{
    public sealed class CameraRelativeSmoother
    {
        // A frame longer than this (a hitch, alt-tab) counts as this long, so the filter never jumps.
        public const float MaxDeltaSeconds = 0.1f;

        // A raw-player move between two frames bigger than this is a teleport: snap, do not glide.
        public const float TeleportMetres = 15f;

        // The smoothed offset never trails the true offset by more than this.
        public const float MaxLagMetres = 3f;

        private bool have;
        private float vx;
        private float vy;
        private float vz;
        private bool havePlayer;
        private GuidePoint lastPlayer;

        // Forget the held offset: the next frame snaps to the true position (source change, map change).
        public void Reset()
        {
            this.have = false;
            this.havePlayer = false;
        }

        // alpha = 1 - exp(-dt / tau). tau 0 (or less) is a passthrough (alpha 1).
        public static float Alpha(float dtSeconds, float tauSeconds)
        {
            if (tauSeconds <= 0f)
            {
                return 1f;
            }

            if (dtSeconds <= 0f)
            {
                return 0f;
            }

            return 1f - (float)Math.Exp(-dtSeconds / tauSeconds);
        }

        // Call once per frame. wispWorld: where the wisp would be drawn unsmoothed. camera: the position of the
        // same camera sample used for the view matrix. rawPlayer: the game's player position (teleport
        // detection only). Returns where to draw the wisp.
        public GuidePoint Apply(float dtSeconds, float tauSeconds, GuidePoint wispWorld, GuidePoint camera, GuidePoint rawPlayer)
        {
            var teleported = false;
            if (this.havePlayer)
            {
                var px = rawPlayer.X - this.lastPlayer.X;
                var py = rawPlayer.Y - this.lastPlayer.Y;
                var pz = rawPlayer.Z - this.lastPlayer.Z;
                teleported = ((px * px) + (py * py) + (pz * pz)) > TeleportMetres * TeleportMetres;
            }

            this.lastPlayer = rawPlayer;
            this.havePlayer = true;

            if (tauSeconds <= 0f)
            {
                this.have = false; // bypassed: re-snap when smoothing comes back on
                return wispWorld;
            }

            var tx = wispWorld.X - camera.X;
            var ty = wispWorld.Y - camera.Y;
            var tz = wispWorld.Z - camera.Z;

            if (!this.have || teleported)
            {
                this.vx = tx;
                this.vy = ty;
                this.vz = tz;
                this.have = true;
                return wispWorld;
            }

            var dt = Math.Min(Math.Max(dtSeconds, 0f), MaxDeltaSeconds);
            var a = Alpha(dt, tauSeconds);
            this.vx += (tx - this.vx) * a;
            this.vy += (ty - this.vy) * a;
            this.vz += (tz - this.vz) * a;

            var lx = this.vx - tx;
            var ly = this.vy - ty;
            var lz = this.vz - tz;
            var lag = (float)Math.Sqrt((lx * lx) + (ly * ly) + (lz * lz));
            if (lag > MaxLagMetres)
            {
                var k = MaxLagMetres / lag;
                this.vx = tx + (lx * k);
                this.vy = ty + (ly * k);
                this.vz = tz + (lz * k);
            }

            return new GuidePoint(camera.X + this.vx, camera.Y + this.vy, camera.Z + this.vz);
        }
    }
}
