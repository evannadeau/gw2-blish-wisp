// The pure part of the in-world wisp: where it sits and when it hops. No Blish or MonoGame types (plain
// floats), so the test project compiles this file directly. The bearing to the target comes from
// DirectionMath, the same code the Target List arrow uses, so the wisp and the arrow cannot disagree.
//
// 0.11.0: the wisp no longer follows the player. Per-frame following was jittery because Mumble delivers the
// player's position in steps, and no amount of smoothing hid it. Instead the wisp sits still at a fixed
// world point (an anchor) toward the target, like a pathing marker, and only bobs. When the player nears the
// anchor, or the direction to the target changes, it hops to a new anchor.
using System;
using Wisp.Services;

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

    // Why the wisp hopped (None: it did not).
    public enum HopReason
    {
        None,
        First,
        TargetChanged,
        Proximity,
        Bearing,
        TooFar,
        Vertical,
        Teleport,
    }

    public static class GuideMath
    {
        // How far from the player, toward the target, an anchor sits. Clamped to the target's distance, so an
        // anchor never overshoots; a target within this distance gets the hover point over it instead.
        public const float HopMetres = 40f;

        // The player getting this close (ground) to a non-final anchor makes the wisp hop on.
        public const float HopTriggerMetres = 10f;

        // An anchor further than this from the player (ground) is replaced: the player walked away from it.
        public const float MaxAnchorMetres = 60f;

        // An anchor more than this many radians off the bearing to the target (seen from the player) is
        // replaced: the player has circled round, or the route turned.
        public const float MaxBearingDriftRadians = 60f * (float)Math.PI / 180f;

        // A non-final anchor more than this above or below the player is replaced (climbing, flying mounts).
        // Measured from where ChooseAnchor puts an anchor at the extremes (AnchorHeight plus or minus
        // MaxHeightBias), so a freshly chosen anchor never trips it; the player then has to move 12 m
        // vertically beyond that.
        public const float MaxVerticalGapMetres = AnchorHeight + MaxHeightBias + 12f;

        // A target that moved more than this since the anchor was chosen is a new target.
        public const float TargetMovedMetres = 1f;

        // An anchor floats this far above the player's feet: clear of tall characters and of mounts (a raptor
        // or a griffon rider's head is 3 m or more up), and in the line of sight rather than at the horizon.
        public const float AnchorHeight = 4f;

        // Where the target's own height tilts the anchor: a share of the height difference equal to the share
        // of the way to the target the anchor sits (a straight line to it), limited to this many metres each way.
        public const float MaxHeightBias = 15f;

        // Above a target of known height while hovering over it (the final anchor).
        public const float HoverHeightAboveTarget = 1.2f;

        // The gentle vertical bob: amplitude in metres, speed in radians per second. Unchanged since 0.10.0.
        public const float BobAmplitude = 0.08f;
        public const float BobRadiansPerSecond = 2.4f;

        // The quad's half-width is BaseHalfSize at close range, and grows with distance so the wisp stays
        // readable at 40 m: half-size = BaseHalfSize * clamp(distance / FullSizeWithinMetres, 1, MaxQuadScale).
        // At 40 m that is 1.25 m (about 3.5 degrees of view across), so it reads as a small light, not a beacon.
        public const float BaseHalfSize = 0.25f;
        public const float FullSizeWithinMetres = 8f;
        public const float MaxQuadScale = 5f;

        public static float Bob(float bobPhase) => BobAmplitude * (float)Math.Sin(bobPhase);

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

        // The anchor for this player and target, without the bob. final is true when it is the hover point over
        // the target itself (the target is within HopMetres), false for a point HopMetres along the bearing.
        public static GuidePoint ChooseAnchor(GuidePoint player, GuidePoint target, bool heightKnown, out bool final)
        {
            var dx = target.X - player.X;
            var dy = target.Y - player.Y;
            var ground = (float)Math.Sqrt((dx * dx) + (dy * dy));

            if (ground <= HopMetres)
            {
                final = true;
                var z = heightKnown ? target.Z + HoverHeightAboveTarget : player.Z + AnchorHeight;
                return new GuidePoint(target.X, target.Y, z);
            }

            final = false;
            var share = HopMetres / ground;
            var bias = 0f;
            if (heightKnown)
            {
                bias = (target.Z - player.Z) * share;
                if (bias > MaxHeightBias)
                {
                    bias = MaxHeightBias;
                }
                else if (bias < -MaxHeightBias)
                {
                    bias = -MaxHeightBias;
                }
            }

            return new GuidePoint(player.X + (dx * share), player.Y + (dy * share), player.Z + AnchorHeight + bias);
        }

        // Whether the current anchor still serves. anchoredTarget is the target it was chosen for.
        public static HopReason DecideHop(GuidePoint player, GuidePoint anchor, bool anchorFinal, GuidePoint anchoredTarget, bool anchoredHeightKnown, GuidePoint target, bool heightKnown)
        {
            if (heightKnown != anchoredHeightKnown
                || GroundDistance(target, anchoredTarget) > TargetMovedMetres
                || (heightKnown && Math.Abs(target.Z - anchoredTarget.Z) > TargetMovedMetres))
            {
                return HopReason.TargetChanged;
            }

            var anchorGround = GroundDistance(player, anchor);

            if (!anchorFinal && anchorGround <= HopTriggerMetres)
            {
                return HopReason.Proximity;
            }

            if (anchorGround > MaxAnchorMetres)
            {
                return HopReason.TooFar;
            }

            if (!anchorFinal && Math.Abs(anchor.Z - player.Z) > MaxVerticalGapMetres)
            {
                return HopReason.Vertical;
            }

            // Angle between the ground directions to the anchor and to the target. Undefined when either is
            // (nearly) the player's own spot; then there is no direction to disagree about.
            var ax = anchor.X - player.X;
            var ay = anchor.Y - player.Y;
            var tx = target.X - player.X;
            var ty = target.Y - player.Y;
            var al = (float)Math.Sqrt((ax * ax) + (ay * ay));
            var tl = (float)Math.Sqrt((tx * tx) + (ty * ty));
            if (al > 1f && tl > 1f)
            {
                var cos = ((ax * tx) + (ay * ty)) / (al * tl);
                if (cos < (float)Math.Cos(MaxBearingDriftRadians))
                {
                    return HopReason.Bearing;
                }
            }

            return HopReason.None;
        }

        // Smoothstep: 0 to 1 with zero slope at both ends, so a hop starts and lands softly.
        public static float Ease(float t)
        {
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
    }

    // Holds the wisp's anchor and the hop between anchors. Step it once per frame; it returns where the wisp
    // is (without the bob), which is the anchor, identical frame to frame, except during a hop.
    public sealed class WispAnchor
    {
        // A hop is a short eased flight to the new anchor, not an instant pop.
        public const float HopSeconds = 0.4f;

        // One frame is never treated as longer than this.
        public const float MaxStepSeconds = 0.25f;

        // Hysteresis: after a hop, no proximity / bearing / distance / vertical trigger fires for this long, so
        // no combination of triggers can hop on consecutive frames. A changed target, a teleport and the first
        // placement are exempt (they are real changes).
        public const float MinHopIntervalSeconds = 1f;

        // A player move bigger than this between two frames is a teleport (waypoint, map change): snap.
        public const float TeleportMetres = 15f;

        private GuidePoint anchor;
        private GuidePoint anchoredTarget;
        private bool anchoredHeightKnown;
        private bool anchorFinal;
        private bool have;
        private GuidePoint lastPlayer;
        private bool havePlayer;
        private GuidePoint from;
        private float progress = 1f;
        private float sinceHop = float.MaxValue;
        private GuidePoint position;

        public int HopCount { get; private set; }

        public HopReason LastReason { get; private set; }

        public GuidePoint Anchor => this.anchor;

        public bool IsHopping => this.progress < 1f;

        public GuidePoint Position => this.position;

        // Forget everything: the next Step places the wisp at its anchor at once (map change, wisp out of sight).
        public void Reset()
        {
            this.have = false;
            this.havePlayer = false;
            this.progress = 1f;
            this.sinceHop = float.MaxValue;
        }

        // How far (ground) the wisp's anchor is from the player, for the log.
        public float AnchorDistance(GuidePoint player) => GuideMath.GroundDistance(player, this.anchor);

        public GuidePoint Step(float dt, GuidePoint player, GuidePoint target, bool heightKnown)
        {
            if (dt > MaxStepSeconds)
            {
                dt = MaxStepSeconds;
            }

            var reason = HopReason.None;
            var snap = false;

            if (this.havePlayer && GuideMath.GroundDistance(player, this.lastPlayer) > TeleportMetres)
            {
                reason = HopReason.Teleport;
                snap = true;
            }
            else if (!this.have)
            {
                reason = HopReason.First;
                snap = true;
            }
            else
            {
                reason = GuideMath.DecideHop(player, this.anchor, this.anchorFinal, this.anchoredTarget, this.anchoredHeightKnown, target, heightKnown);
                if (reason != HopReason.None && reason != HopReason.TargetChanged && this.sinceHop < MinHopIntervalSeconds)
                {
                    reason = HopReason.None;
                }
            }

            if (this.sinceHop < float.MaxValue)
            {
                this.sinceHop += dt;
            }

            this.lastPlayer = player;
            this.havePlayer = true;

            if (reason != HopReason.None)
            {
                this.anchor = GuideMath.ChooseAnchor(player, target, heightKnown, out this.anchorFinal);
                this.anchoredTarget = target;
                this.anchoredHeightKnown = heightKnown;
                this.LastReason = reason;
                this.HopCount++;
                this.have = true;
                this.sinceHop = 0f;

                if (snap)
                {
                    this.position = this.anchor;
                    this.progress = 1f;
                    return this.position;
                }

                this.from = this.position; // a hop interrupted mid-flight continues from where the wisp is
                this.progress = 0f;
            }

            if (this.progress < 1f)
            {
                this.progress += dt / HopSeconds;
                if (this.progress >= 1f)
                {
                    this.progress = 1f;
                    this.position = this.anchor;
                }
                else
                {
                    var e = GuideMath.Ease(this.progress);
                    this.position = new GuidePoint(
                        this.from.X + ((this.anchor.X - this.from.X) * e),
                        this.from.Y + ((this.anchor.Y - this.from.Y) * e),
                        this.from.Z + ((this.anchor.Z - this.from.Z) * e));
                }
            }

            return this.position;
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
