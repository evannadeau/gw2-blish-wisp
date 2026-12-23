using System;

namespace Wisp.Guide
{
    // 0.19.4: when the wisp gets another target it swings around the player to its new spot instead of jumping there. It works on
    // the wisp's spot relative to the player, by angle, distance and height, so the wisp goes around the player and not through
    // them, and keeps up while they run. Pure.
    public sealed class TargetGlide
    {
        // How long it takes: longer the further it has to swing.
        public const double ShortestSeconds = 0.9;
        public const double HalfTurnSeconds = 1.9;

        // This close to the player's own spot there is no angle to speak of.
        private const double NoAngleMetres = 0.05;

        private bool have;
        private bool starting;
        private bool gliding;
        private double seconds;
        private double length;
        private double turn;
        private GuidePoint last;
        private GuidePoint from;

        // The target changed. The wisp glides from where it was last seen, if it was.
        public void Start() => this.starting = this.have;

        // Out of sight: the next spot is taken as it is.
        public void Reset() => this.have = this.starting = this.gliding = false;

        // Once per frame, with the wisp's spot relative to the player. Returns where to show it, also relative to the player.
        public GuidePoint Update(double elapsedSeconds, GuidePoint spot)
        {
            if (this.starting)
            {
                this.starting = false;
                this.gliding = true;
                this.from = this.last;
                this.seconds = 0;
                this.turn = Turn(this.from, spot);
                this.length = ShortestSeconds + ((HalfTurnSeconds - ShortestSeconds) * Math.Abs(this.turn) / Math.PI);
            }

            if (this.gliding)
            {
                this.seconds += elapsedSeconds;
                if (this.seconds >= this.length)
                {
                    this.gliding = false;
                }
                else
                {
                    // The spot moves while the player does. Keep turning the way it started, even when the other way has become the
                    // shorter one: changing over halfway would throw the wisp across.
                    var now = Turn(this.from, spot);
                    this.turn = now + (2 * Math.PI * Math.Round((this.turn - now) / (2 * Math.PI)));
                    spot = Between(this.from, spot, this.turn, this.seconds / this.length);
                }
            }

            this.have = true;
            this.last = spot;
            return spot;
        }

        private static GuidePoint Between(GuidePoint a, GuidePoint b, double turn, double share)
        {
            // Gathers speed, then takes longer to settle: a smooth curve whose middle comes early.
            var x = Math.Pow(share, 0.8);
            var u = x * x * x * (10 + (x * ((6 * x) - 15)));
            double ra = Ground(a), rb = Ground(b);
            var angle = ra < NoAngleMetres ? Math.Atan2(b.Y, b.X) : Math.Atan2(a.Y, a.X) + (turn * u);
            var r = ra + ((rb - ra) * u);
            return new GuidePoint((float)(r * Math.Cos(angle)), (float)(r * Math.Sin(angle)), (float)(a.Z + ((b.Z - a.Z) * u)));
        }

        // The turn from a to b around the player, the short way, in radians.
        private static double Turn(GuidePoint a, GuidePoint b)
        {
            if (Ground(a) < NoAngleMetres || Ground(b) < NoAngleMetres)
            {
                return 0;
            }

            return Math.Atan2(((double)a.X * b.Y) - ((double)a.Y * b.X), ((double)a.X * b.X) + ((double)a.Y * b.Y));
        }

        private static double Ground(GuidePoint p) => Math.Sqrt(((double)p.X * p.X) + ((double)p.Y * p.Y));
    }
}
