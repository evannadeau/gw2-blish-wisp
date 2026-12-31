// The pure part of the in-world wisp: where it sits relative to the player. No Blish or MonoGame types
// (plain floats), so the test project compiles this file directly. The bearing to the target is plain ground
// geometry (the same bearing DirectionMath gives the Target List arrow).
//
// 0.11.1: the wisp is pinned rigidly to the player, like the world entities of other Blish modules
// (PlayerMarker, DistanceRings): each frame its position is the player's position plus an offset toward the
// target, with no follower, no prediction and no anchor. How long that offset is goes by where the camera
// looks (Ahead, 0.26.0) and by the mount; close to the target it blends into the hover point. Following (0.10.0), extrapolating
// (0.10.1) and a hopping anchor (0.11.0) were all tried and rejected: the player's position only moves with
// the game's ticks, so anything that chases it or ignores it shows that stepping. An offset from a position
// sampled together with the camera moves exactly as smoothly as the player does. Since 0.17.5 that is the live one
// (LiveCamera), new every frame, not Blish's PlayerCharacter.Position.
using System;

namespace Wisp.Guide
{
    // A point in Blish world space: metres, X east, Y north, Z up.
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
        // How far from the player the wisp floats, toward the target and along the ground (0.26.0; 5 m all round before). Two
        // settings: with the target where the camera looks, and with it right behind, where a wisp that far out leaves the
        // screen. Ahead goes from one to the other. The defaults are the operator's, found on a 15" laptop.
        public const int DefaultFrontMetres = 8;
        public const int MinFrontMetres = 3;
        public const int MaxFrontMetres = 20;
        public const int DefaultBackMetres = 3;
        public const int MinBackMetres = 1;
        public const int MaxBackMetres = 10;

        // This far above their feet (PlayerCharacter.Position is feet-based): over a tall character's head without pushing the
        // wisp off the top of the screen.
        public const float HeightMetres = 3f;

        // Mounted (PlayerCharacter.CurrentMount != MountType.None): the character sits higher and the mount
        // is long, so lead further and higher.
        public const float MountedAheadFactor = 1.4f;
        public const float MountedHeightMetres = 4f;

        // The trailing's limit is made for this distance. Closer in, it is scaled down, or the wisp could fall through the player.
        public const float FullTrailingMetres = TrailSpring.MaxGroundMetres;

        // Looking straight up or down there is no "in front". Below this ground length of the camera's direction the wisp eases
        // to its distance at the sides.
        public const float LevelLook = 0.15f;

        // This close to the target (ground) the wisp hovers over it. On its own, not tied to Ahead: that changes with the camera, and
        // turning around would pull the wisp off the spot it marks.
        public const float HoverWithinMetres = 5f;
        public const float MountedHoverWithinMetres = 7f;

        // Within HoverWithin + this much of the target the wisp blends from the lead point into the hover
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
        // camera, then grows with distance so the wisp reads at its distance: half-size = BaseHalfSize *
        // clamp(distance / FullSizeWithinMetres, 1, MaxQuadScale). At 5 m that is about 0.36 m (a 0.7 m quad,
        // about 8 degrees of view across); the cap keeps it from becoming a beacon when the camera is far off.
        public const float BaseHalfSize = 0.25f;
        public const float FullSizeWithinMetres = 3.5f;
        public const float MaxQuadScale = 3f;

        // The player's own size for the 3D wisp, in percent (0.19.4).
        public const int MinSizePct = 20;
        public const int MaxSizePct = 200;
        public const int DefaultSizePct = 50;

        public static float SizeFactor(int percent) => Math.Max(MinSizePct, Math.Min(MaxSizePct, percent)) / 100f;

        public static float Bob(float bobPhase) => BobAmplitude * (float)Math.Sin(bobPhase);

        // front and back: the settings. dirX / dirY: the unit ground direction to the target. look: where the camera looks. Turning
        // the camera all the way round takes the wisp along an ellipse: front at the far end, back at the near end, and just wide
        // enough that around the near end it bends like a circle around the player. Two other ways were tried in game: all of the
        // change within the first 90 degrees looked like a slide along a straight line (0.26.1), and a wider ellipse, with the
        // player in a focus, went flat across behind them and too far out at the sides (0.26.2).
        public static float Ahead(float front, float back, bool mounted, float dirX, float dirY, GuidePoint look)
        {
            var level = (float)Math.Sqrt((look.X * look.X) + (look.Y * look.Y));
            var cos = level < 1e-4f ? 0f : ((dirX * look.X) + (dirY * look.Y)) / level * Math.Min(1f, level / LevelLook);
            cos = Math.Max(-1f, Math.Min(1f, cos));

            front = Math.Max(MinFrontMetres, Math.Min(MaxFrontMetres, front));
            back = Math.Max(MinBackMetres, Math.Min(MaxBackMetres, back));

            // Half the length, and how far the middle is ahead of the player. Half the width is sqrt(half * back).
            var half = (front + back) / 2f;
            var middle = (front - back) / 2f;
            var k = ((1f - (cos * cos)) * half / back) + (cos * cos);
            var ahead = ((middle * cos) + (float)Math.Sqrt((middle * middle * cos * cos) + (k * front * back))) / k;
            return ahead * (mounted ? MountedAheadFactor : 1f);
        }

        // How much of the trailing the wisp gets this close to the player.
        public static float TrailShare(float ahead) => Math.Max(0f, Math.Min(1f, ahead / FullTrailingMetres));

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

        // 0 at or beyond the hover distance + HoverBlendMetres from the target, 1 at or inside it, smoothstep between.
        public static float HoverWeight(float groundToTarget, bool mounted)
        {
            var within = mounted ? MountedHoverWithinMetres : HoverWithinMetres;
            var t = (within + HoverBlendMetres - groundToTarget) / HoverBlendMetres;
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

        // The wisp's world position this frame, bob included. player is the live character position (feet),
        // dirX / dirY the unit ground direction toward the target (LeadDirection.Update), ahead how far to lead (Ahead):
        // never past the target.
        public static GuidePoint Position(GuidePoint player, GuidePoint target, bool heightKnown, bool mounted, float dirX, float dirY, float bobPhase, float ahead)
        {
            var height = Height(mounted);
            var bob = Bob(bobPhase);
            var ground = GroundDistance(player, target);
            ahead = Math.Min(ahead, ground);

            var leadX = player.X + (dirX * ahead);
            var leadY = player.Y + (dirY * ahead);
            var leadZ = player.Z + height;

            var w = HoverWeight(ground, mounted);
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
}
