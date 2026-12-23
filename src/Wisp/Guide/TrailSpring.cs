using System;

namespace Wisp.Guide
{
    // 0.18.0: the wisp gets left behind when the player moves off quickly (a jump, a dash, a sprint) and takes a moment to
    // catch up. It works on the wisp's offset from its usual spot, and only getting faster pushes that offset: running
    // steadily leaves it at zero, so the wisp rides exactly as it does without it. Slowing down pushes nothing (0.18.2): it
    // used to throw the wisp past its spot and back, which looked like a spring. The way back is critically damped, so it
    // doesn't bounce either.
    //
    // It is deliberately not "chase the player's position": frames sample the game at slightly uneven times, and a wisp with
    // a motion of its own in the world would show that as jitter against the camera, which steps with the player. Pure.
    public sealed class TrailSpring
    {
        // Never further than this from its usual spot, however hard the push. Along the ground that keeps the wisp from falling
        // behind the player (it leads by GuideMath.AheadMetres), up and down from sinking into the ground they stand on.
        public const float MaxGroundMetres = 5f;
        public const float MaxHeightMetres = 2.5f;

        private const double VelocitySeconds = 0.08;
        private const double TeleportMetres = 15;
        private const double MaxStepSeconds = 0.1;

        // After slowing down, how fast (per second) the old speed is forgotten: until then, getting back up to it doesn't
        // count as moving off again. The margin keeps uneven frames in a steady run from counting either.
        private const double ForgetRate = 2;
        private const double SteadyMargin = 0.1;

        private bool have;
        private GuidePoint last;
        private double time, mx, my, mz;   // decaying sums of time and movement: their ratio is the smoothed velocity
        private bool haveVelocity;
        private double rx, ry, rz;         // the speed the wisp is used to: only what goes beyond it pushes
        private double ex, ey, ez;         // the offset, and its speed
        private double vx, vy, vz;

        // How slowly it comes back: the spring's rate per second. Tune here, together with Gain.
        public static float Rate(WispTrailing trailing)
        {
            switch (trailing)
            {
                case WispTrailing.Light: return 2f;
                case WispTrailing.Medium: return 1.5f;
                case WispTrailing.Strong: return 1.2f;
                default: return 0f;
            }
        }

        // How far it trails: moving off by d m/s leaves it about gain * d / (2.7 * rate) metres behind at most. 1 is a wisp that
        // really stays where it was; more exaggerates it, for the stronger settings.
        public static float Gain(WispTrailing trailing)
        {
            switch (trailing)
            {
                case WispTrailing.Light: return 1f;
                case WispTrailing.Medium: return 1.5f;
                case WispTrailing.Strong: return 2.35f;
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
                return this.Limited();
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
                var gain = Gain(trailing);
                SpeedUp(nx, ny, ref this.rx, ref this.ry, elapsedSeconds, out var px, out var py);
                double none = 0;
                SpeedUp(nz, 0, ref this.rz, ref none, elapsedSeconds, out var pz, out _);
                this.vx -= gain * px;
                this.vy -= gain * py;
                this.vz -= gain * pz;
            }
            else
            {
                this.haveVelocity = true;
                this.rx = nx;
                this.ry = ny;
                this.rz = nz;
            }

            // Exact critically damped motion over the frame, so any frame rate gives the same path.
            var t = Math.Min(elapsedSeconds, MaxStepSeconds);
            var decay = Math.Exp(-rate * t);
            Step(ref this.ex, ref this.vx, rate, t, decay);
            Step(ref this.ey, ref this.vy, rate, t, decay);
            Step(ref this.ez, ref this.vz, rate, t, decay);

            return this.Limited();
        }

        // How much of velocity (nx, ny) is new next to the one the wisp is used to (rx, ry): faster the same way, sideways, or
        // the other way. Merely slower is nothing new, and the old speed is forgotten bit by bit.
        private static void SpeedUp(double nx, double ny, ref double rx, ref double ry, double seconds, out double px, out double py)
        {
            var used = Math.Sqrt((rx * rx) + (ry * ry));
            var along = used < 1e-6 ? 0 : ((nx * rx) + (ny * ry)) / used;
            if (along <= 0)
            {
                // From a standstill, or turned around.
                px = nx;
                py = ny;
                rx = nx;
                ry = ny;
                return;
            }

            double hx = rx / used, hy = ry / used;
            if (along >= used)
            {
                px = nx - rx;
                py = ny - ry;
                rx = nx;
                ry = ny;
                return;
            }

            px = nx - (along * hx);
            py = ny - (along * hy);
            var floor = Math.Min(along * (1 + SteadyMargin), used);
            var kept = floor + ((used - floor) * Math.Exp(-ForgetRate * seconds));
            rx = px + (kept * hx);
            ry = py + (kept * hy);
        }

        // The limits are approached smoothly, so reaching one doesn't show as a sudden stop.
        private GuidePoint Limited()
        {
            var ground = Math.Sqrt((this.ex * this.ex) + (this.ey * this.ey));
            var k = ground < 1e-6 ? 1.0 : MaxGroundMetres * Math.Tanh(ground / MaxGroundMetres) / ground;
            return new GuidePoint((float)(this.ex * k), (float)(this.ey * k), (float)(MaxHeightMetres * Math.Tanh(this.ez / MaxHeightMetres)));
        }

        private static void Step(ref double offset, ref double speed, double rate, double t, double decay)
        {
            var c = speed + (rate * offset);
            offset = (offset + (c * t)) * decay;
            speed = (speed - (rate * c * t)) * decay;
        }
    }
}
