// 0.11.2 diagnostic experiment (0.11.3: default is now GameRaw; smoothing is a separate camera-relative filter): which player position the guide wisp is pinned to, switchable live in the
// settings so the steadiest one can be picked in game. Once one is chosen the others (and this file's
// selector) are removed. Pure (no Blish or MonoGame types) so the test project compiles it directly.
using System;

namespace Wisp.Guide
{
    public enum PositionSource
    {
        // Blish's own PlayerCharacter.Position (the 0.11.1 behaviour). Blish averages about 8 FRAMES (one sample per
        // Update frame, 8 of a 12-sample ring buffer), not 8 Mumble ticks, and only when its own "smooth character
        // position" setting is on; with that off this equals GameRaw.
        BlishSmoothed = 0,

        // The game's position exactly as the last Mumble tick wrote it, no averaging.
        GameRaw = 1,

        // The game's raw position, moved forward each frame by the speed seen between the last two ticks.
        RawPlusPrediction = 2,
    }

    // Mumble (Gw2Sharp) is left-handed with Y up; Blish's world is Z up. Blish's own Vector3Extensions.ToXnaVector3
    // maps (X, Y, Z) to (X, Z, Y) and PlayerCharacter.Position is that applied to RawClient.AvatarPosition, so this
    // is the same conversion: the raw game position lands in the same space as PlayerCharacter.Position.
    public static class MumbleSpace
    {
        public static GuidePoint ToWorld(double mumbleX, double mumbleY, double mumbleZ)
        {
            return new GuidePoint((float)mumbleX, (float)mumbleZ, (float)mumbleY);
        }
    }

    // Picks the player position for one frame according to the active source. Owns the motion estimator and
    // resets it when the source changes, so a live switch never starts from stale velocity.
    public sealed class PositionSourceResolver
    {
        private readonly PlayerMotion motion = new PlayerMotion();
        private PositionSource? last;

        public void Reset()
        {
            this.motion.Reset();
            this.last = null;
        }

        // smoothed: Blish's PlayerCharacter.Position. raw: the game's position already converted with
        // MumbleSpace.ToWorld. now: a steady clock in seconds. tick: the Mumble tick number.
        // secondsSinceTick: GameService.Gw2Mumble.TimeSinceTick.
        public GuidePoint Resolve(PositionSource source, GuidePoint smoothed, GuidePoint raw, double now, int tick, float secondsSinceTick)
        {
            if (this.last != source)
            {
                this.motion.Reset();
                this.last = source;
            }

            switch (source)
            {
                case PositionSource.GameRaw:
                    return raw;
                case PositionSource.RawPlusPrediction:
                    return this.motion.Estimate(now, tick, raw, secondsSinceTick);
                default:
                    return smoothed;
            }
        }
    }

    // Sliding-window mean and max of how much a 3-component offset changes from one frame to the next. The
    // caller feeds (wisp - reference) each frame; a wisp that sits perfectly rigid against the reference
    // reads 0, and any wobble (a source out of phase with the character) shows up as a step. Used twice: in
    // world metres and in screen pixels (z = 0).
    public sealed class RelativeStepStats
    {
        public const double WindowSeconds = 5.0;
        private const int Capacity = 1024;

        private readonly double[] times = new double[Capacity];
        private readonly float[] steps = new float[Capacity];
        private int head;
        private int count;
        private bool havePrev;
        private float px;
        private float py;
        private float pz;

        public void Reset()
        {
            this.head = 0;
            this.count = 0;
            this.havePrev = false;
        }

        // Breaks the chain (the wisp was not drawable this frame) without dropping the window.
        public void Break() => this.havePrev = false;

        public void Observe(double now, float x, float y, float z)
        {
            if (this.havePrev)
            {
                var dx = x - this.px;
                var dy = y - this.py;
                var dz = z - this.pz;
                this.times[this.head] = now;
                this.steps[this.head] = (float)Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
                this.head = (this.head + 1) % Capacity;
                if (this.count < Capacity)
                {
                    this.count++;
                }
            }

            this.px = x;
            this.py = y;
            this.pz = z;
            this.havePrev = true;
        }

        public bool TryGet(double now, out float mean, out float max)
        {
            max = 0f;
            var sum = 0f;
            var n = 0;
            for (var i = 0; i < this.count; i++)
            {
                var idx = (this.head - 1 - i + Capacity) % Capacity;
                if (now - this.times[idx] > WindowSeconds)
                {
                    break;
                }

                var v = this.steps[idx];
                sum += v;
                n++;
                if (v > max)
                {
                    max = v;
                }
            }

            mean = n == 0 ? 0f : sum / n;
            return n > 0;
        }
    }
}
