// Turns the player's position, which only changes when a new Mumble tick lands (the game's rate, frozen in
// between), into a position that moves every frame: the last tick's position plus the velocity seen between
// the last two ticks, times the time since the tick. Pure (plain floats, no Blish or MonoGame types) so the
// test project compiles this file directly.
using System;

namespace Wisp.Guide
{
    public sealed class PlayerMotion
    {
        // Extrapolation never runs further than this past a tick, so a stalled tick (loading screen, game
        // paused, Mumble stopped) cannot send the wisp flying off.
        public const float MaxExtrapolationSeconds = 0.25f;

        // A tick-to-tick gap outside this range gives no usable velocity (a hitch, or two reads in the same
        // instant): treat the player as still.
        public const float MinTickIntervalSeconds = 0.002f;
        public const float MaxTickIntervalSeconds = 0.5f;

        // A tick-to-tick move bigger than this on the ground is a teleport, not walking: no velocity.
        public const float TeleportMetres = 15f;

        private int lastTick = int.MinValue;
        private double lastTickTime;
        private GuidePoint lastPosition;
        private float velocityX;
        private float velocityY;
        private float velocityZ;
        private bool have;

        public bool HasVelocity => this.have && (this.velocityX != 0f || this.velocityY != 0f || this.velocityZ != 0f);

        public void Reset()
        {
            this.have = false;
            this.velocityX = 0f;
            this.velocityY = 0f;
            this.velocityZ = 0f;
        }

        // Call once per frame. now is a steady clock in seconds (any origin), tick the Mumble tick number,
        // position the player's position as of that tick, secondsSinceTick how long ago the game wrote it.
        // Returns the estimated position right now.
        public GuidePoint Estimate(double now, int tick, GuidePoint position, float secondsSinceTick)
        {
            if (secondsSinceTick < 0f)
            {
                secondsSinceTick = 0f;
            }

            if (!this.have)
            {
                this.Begin(now, tick, position, secondsSinceTick);
            }
            else if (tick != this.lastTick)
            {
                var tickTime = now - secondsSinceTick;
                var interval = (float)(tickTime - this.lastTickTime);
                var dx = position.X - this.lastPosition.X;
                var dy = position.Y - this.lastPosition.Y;
                var dz = position.Z - this.lastPosition.Z;

                if (interval < MinTickIntervalSeconds
                    || interval > MaxTickIntervalSeconds
                    || ((dx * dx) + (dy * dy)) > TeleportMetres * TeleportMetres)
                {
                    this.velocityX = 0f;
                    this.velocityY = 0f;
                    this.velocityZ = 0f;
                }
                else
                {
                    this.velocityX = dx / interval;
                    this.velocityY = dy / interval;
                    this.velocityZ = dz / interval;
                }

                this.lastTick = tick;
                this.lastTickTime = tickTime;
                this.lastPosition = position;
            }

            var t = Math.Min(secondsSinceTick, MaxExtrapolationSeconds);
            return new GuidePoint(
                this.lastPosition.X + (this.velocityX * t),
                this.lastPosition.Y + (this.velocityY * t),
                this.lastPosition.Z + (this.velocityZ * t));
        }

        private void Begin(double now, int tick, GuidePoint position, float secondsSinceTick)
        {
            this.have = true;
            this.lastTick = tick;
            this.lastTickTime = now - secondsSinceTick;
            this.lastPosition = position;
            this.velocityX = 0f;
            this.velocityY = 0f;
            this.velocityZ = 0f;
        }
    }
}
