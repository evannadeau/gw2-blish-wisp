// The pure part of the in-world wisp: where it sits relative to the player. No Blish or MonoGame types
// (plain floats), so the test project compiles this file directly. The bearing to the target is plain ground
// geometry (the same bearing DirectionMath gives the Target List arrow).
//
// 0.11.1: the wisp is pinned rigidly to the player, like the world entities of other Blish modules
// (PlayerMarker, DistanceRings): each frame its position is PlayerCharacter.Position plus a fixed offset
// toward the target, with no follower, no prediction and no anchor. Following (0.10.0), extrapolating
// (0.10.1) and a hopping anchor (0.11.0) were all tried and rejected: the player's position only moves with
// the game's ticks, so anything that chases it or ignores it shows that stepping. An offset from the same
// position the camera is paired with (Blish's own smoothing) moves exactly as smoothly as the player does.
using System;

namespace Wisp.Guide
{
    // A point in Blish world space: metres, X east, Y north, Z up (the space of PlayerCharacter.Position).
    public readonly struct GuidePoint
    {
        public GuidePoint(float x, float y, float z)
        {
            this.X = x;
            this.Y = y;
            this.Z = z;
        }

        public float X { get; }

        public float Y { get; }

        public float Z { get; }
    }

    public static class GuideMath
    {
        // On foot: this far ahead of the player (toward the target, along the ground) and this far above
        // their feet (PlayerCharacter.Position is feet-based). 5 m clears the character and keeps the wisp
        // in view; 3 m puts it above a tall character's head without pushing it off the top of the screen.
        public const float AheadMetres = 5f;
        public const float HeightMetres = 3f;

        // Mounted (PlayerCharacter.CurrentMount != MountType.None): the character sits higher and the mount
        // is long, so lead further and higher.
        public const float MountedAheadMetres = 7f;
        public const float MountedHeightMetres = 4f;

        // Within AheadMetres + this much of the target the wisp blends from the lead point into the hover
        // point over the target. The blend is by distance (smoothstep), so there is no switch to pop at.
        public const float HoverBlendMetres = 3f;

        // Closer than this (ground) to the target the bearing is meaningless: hold the last direction.
        public const float DirectionGuardMetres = 0.5f;

        // Above a target of known height while hovering over it. Unchanged since 0.10.0.
        public const float HoverHeightAboveTarget = 1.2f;

        // Above the player's feet while hovering over a target of unknown height.
        public const float HoverHeightUnknownTarget = 4f;

        // The gentle vertical bob: amplitude in metres, speed in radians per second. Unchanged since 0.10.0.
        public const float BobAmplitude = 0.08f;
        public const float BobRadiansPerSecond = 2.4f;

        // The quad's half-width is BaseHalfSize (0.25 m, the 0.10.0 size) up to FullSizeWithinMetres from the
        // camera, then grows with distance so the wisp reads at its 5 m lead: half-size = BaseHalfSize *
        // clamp(distance / FullSizeWithinMetres, 1, MaxQuadScale). At 5 m that is about 0.36 m (a 0.7 m quad,
        // about 8 degrees of view across); the cap keeps it from becoming a beacon when the camera is far off.
        public const float BaseHalfSize = 0.25f;
        public const float FullSizeWithinMetres = 3.5f;
        public const float MaxQuadScale = 3f;

        public static float Bob(float bobPhase) => BobAmplitude * (float)Math.Sin(bobPhase);

        public static float Ahead(bool mounted) => mounted ? MountedAheadMetres : AheadMetres;

        public static float Height(bool mounted) => mounted ? MountedHeightMetres : HeightMetres;

        public static float QuadHalfSize(float distanceToCamera)
        {
            var scale = distanceToCamera / FullSizeWithinMetres;
            if (scale < 1f)
            {
                scale = 1f;
            }
            else if (scale > MaxQuadScale)
            {
                scale = MaxQuadScale;
            }

            return BaseHalfSize * scale;
        }

        public static float GroundDistance(GuidePoint a, GuidePoint b)
        {
            var dx = a.X - b.X;
            var dy = a.Y - b.Y;
            return (float)Math.Sqrt((dx * dx) + (dy * dy));
        }

        // 0 at or beyond ahead + HoverBlendMetres from the target, 1 at or inside ahead, smoothstep between.
        // At ahead the lead point is horizontally over the target, so the blend only has to move it vertically.
        public static float HoverWeight(float groundToTarget, float ahead)
        {
            var t = (ahead + HoverBlendMetres - groundToTarget) / HoverBlendMetres;
            if (t <= 0f)
            {
                return 0f;
            }

            if (t >= 1f)
            {
                return 1f;
            }

            return t * t * (3f - (2f * t));
        }

        // The wisp's world position this frame, bob included. player is PlayerCharacter.Position (feet),
        // dirX / dirY the unit ground direction toward the target (LeadDirection.Update).
        public static GuidePoint Position(GuidePoint player, GuidePoint target, bool heightKnown, bool mounted, float dirX, float dirY, float bobPhase)
        {
            var ahead = Ahead(mounted);
            var height = Height(mounted);
            var bob = Bob(bobPhase);

            var leadX = player.X + (dirX * ahead);
            var leadY = player.Y + (dirY * ahead);
            var leadZ = player.Z + height;

            var w = HoverWeight(GroundDistance(player, target), ahead);
            if (w <= 0f)
            {
                return new GuidePoint(leadX, leadY, leadZ + bob);
            }

            var hoverZ = heightKnown ? target.Z + HoverHeightAboveTarget : player.Z + HoverHeightUnknownTarget;
            return new GuidePoint(
                leadX + ((target.X - leadX) * w),
                leadY + ((target.Y - leadY) * w),
                leadZ + ((hoverZ - leadZ) * w) + bob);
        }
    }

    // The unit ground direction from the player toward the target. Within DirectionGuardMetres of the target
    // the bearing is not defined (and flips wildly with tiny moves), so the last good direction is held.
    public sealed class LeadDirection
    {
        private float x;
        private float y = 1f; // north until a real bearing is seen
        private bool have;

        public float X => this.x;

        public float Y => this.y;

        public void Reset() => this.have = false;

        public void Update(GuidePoint player, GuidePoint target, out float dirX, out float dirY)
        {
            var dx = target.X - player.X;
            var dy = target.Y - player.Y;
            var len = (float)Math.Sqrt((dx * dx) + (dy * dy));
            if (len >= GuideMath.DirectionGuardMetres)
            {
                this.x = dx / len;
                this.y = dy / len;
                this.have = true;
            }
            else if (!this.have)
            {
                this.x = 0f;
                this.y = 1f;
            }

            dirX = this.x;
            dirY = this.y;
        }
    }

    // Lets a log line through at most once per interval (the first call passes).
    public sealed class LogGate
    {
        private readonly double intervalSeconds;
        private double last = double.NegativeInfinity;

        public LogGate(double intervalSeconds)
        {
            this.intervalSeconds = intervalSeconds;
        }

        public void Reset() => this.last = double.NegativeInfinity;

        public bool TryPass(double now)
        {
            if (now - this.last < this.intervalSeconds)
            {
                return false;
            }

            this.last = now;
            return true;
        }
    }

    // Min / mean / max gap between Mumble ticks over a sliding window, for the log: it shows whether jitter
    // is bound by the game's tick rate. Call Observe every frame with the tick number.
    public sealed class TickIntervalStats
    {
        public const double WindowSeconds = 5.0;
        private const int Capacity = 512;

        private readonly double[] times = new double[Capacity];
        private readonly float[] intervals = new float[Capacity];
        private int head;
        private int count;
        private int lastTick = int.MinValue;
        private double lastTickTime;

        public int Samples => this.count;

        public void Reset()
        {
            this.count = 0;
            this.head = 0;
            this.lastTick = int.MinValue;
        }

        public void Observe(double now, int tick)
        {
            if (this.lastTick == int.MinValue)
            {
                this.lastTick = tick;
                this.lastTickTime = now;
                return;
            }

            if (tick == this.lastTick)
            {
                return;
            }

            var gap = (float)((now - this.lastTickTime) * 1000.0);
            this.lastTick = tick;
            this.lastTickTime = now;

            this.times[this.head] = now;
            this.intervals[this.head] = gap;
            this.head = (this.head + 1) % Capacity;
            if (this.count < Capacity)
            {
                this.count++;
            }
        }

        // False when the window holds no interval yet.
        public bool TryGet(double now, out float minMs, out float meanMs, out float maxMs)
        {
            minMs = float.MaxValue;
            maxMs = 0f;
            var sum = 0f;
            var n = 0;
            for (var i = 0; i < this.count; i++)
            {
                var idx = (this.head - 1 - i + Capacity) % Capacity;
                if (now - this.times[idx] > WindowSeconds)
                {
                    break;
                }

                var v = this.intervals[idx];
                sum += v;
                n++;
                if (v < minMs)
                {
                    minMs = v;
                }

                if (v > maxMs)
                {
                    maxMs = v;
                }
            }

            if (n == 0)
            {
                minMs = 0f;
                meanMs = 0f;
                return false;
            }

            meanMs = sum / n;
            return true;
        }
    }
}
