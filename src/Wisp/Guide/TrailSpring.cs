using System;

namespace Wisp.Guide
{
    // 0.18.0: lets the wisp trail the player on a soft spring. It works on the wisp's offset from its usual spot, and only a
    // change of speed pushes that offset: running steadily leaves it at zero, so the wisp rides exactly as it does without
    // it, while a jump or a dash leaves the wisp behind for a moment and it glides back. The spring is critically damped, so
    // it returns without bouncing.
    //
    // It is deliberately not "chase the player's position": frames sample the game at slightly uneven times, and a wisp with
    // a motion of its own in the world would show that as jitter against the camera, which steps with the player. Pure.
    public sealed class TrailSpring
    {
        // Never further than this from its usual spot, however hard the push.
        public const float MaxMetres = 3f;

        private const double VelocitySeconds = 0.05;
        private const double TeleportMetres = 15;
        private const double MaxStepSeconds = 0.1;

        private bool have;
        private GuidePoint last;
        private double time, mx, my, mz;   // decaying sums of time and movement: their ratio is the smoothed velocity
        private bool haveVelocity;
        private double ux, uy, uz;
        private double ex, ey, ez;         // the offset, and its speed
        private double vx, vy, vz;

        // The spring's rate per second: a sudden change of speed of d m/s trails by about d / (2.7 * rate) metres at most.
        public static float Rate(WispTrailing trailing)
        {
            switch (trailing)
            {
                case WispTrailing.Light: return 10f;
                case WispTrailing.Medium: return 6f;
                case WispTrailing.Strong: return 3.5f;
                default: return 0f;
            }
        }

        public void Reset()
        {
            this.have = this.haveVelocity = false;
            this.time = this.mx = this.my = this.mz = 0;
            this.ex = this.ey = this.ez = this.vx = this.vy = this.vz = 0;
        }

        // Once per frame, with that frame's live player position. Returns the offset to add to the wisp's position.
        public GuidePoint Update(double elapsedSeconds, GuidePoint player, WispTrailing trailing)
        {
            var rate = (double)Rate(trailing);
            double dx = player.X - this.last.X, dy = player.Y - this.last.Y, dz = player.Z - this.last.Z;
            if (rate <= 0 || (this.have && (dx * dx) + (dy * dy) + (dz * dz) > TeleportMetres * TeleportMetres))
            {
                this.Reset();
            }

            var first = !this.have;
            this.have = true;
            this.last = player;
            if (first || rate <= 0 || elapsedSeconds <= 0)
            {
                return new GuidePoint((float)this.ex, (float)this.ey, (float)this.ez);
            }

            var keep = Math.Exp(-elapsedSeconds / VelocitySeconds);
            this.time = (this.time * keep) + elapsedSeconds;
            this.mx = (this.mx * keep) + dx;
            this.my = (this.my * keep) + dy;
            this.mz = (this.mz * keep) + dz;
            double nx = this.mx / this.time, ny = this.my / this.time, nz = this.mz / this.time;

            if (this.haveVelocity)
            {
                // The player sped up by this much, the wisp didn't: relative to its spot it now moves the other way.
                this.vx -= nx - this.ux;
                this.vy -= ny - this.uy;
                this.vz -= nz - this.uz;
            }

            this.haveVelocity = true;
            this.ux = nx;
            this.uy = ny;
            this.uz = nz;

            // Exact critically damped motion over the frame, so any frame rate gives the same path.
            var t = Math.Min(elapsedSeconds, MaxStepSeconds);
            var decay = Math.Exp(-rate * t);
            Step(ref this.ex, ref this.vx, rate, t, decay);
            Step(ref this.ey, ref this.vy, rate, t, decay);
            Step(ref this.ez, ref this.vz, rate, t, decay);

            // The limit is approached smoothly, so reaching it doesn't show as a sudden stop.
            var length = Math.Sqrt((this.ex * this.ex) + (this.ey * this.ey) + (this.ez * this.ez));
            var k = length < 1e-6 ? 1.0 : MaxMetres * Math.Tanh(length / MaxMetres) / length;
            return new GuidePoint((float)(this.ex * k), (float)(this.ey * k), (float)(this.ez * k));
        }

        private static void Step(ref double offset, ref double speed, double rate, double t, double decay)
        {
            var c = speed + (rate * offset);
            offset = (offset + (c * t)) * decay;
            speed = (speed - (rate * c * t)) * decay;
        }
    }
}
