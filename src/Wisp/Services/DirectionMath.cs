// Adapted from Quarry PR #8 by Matsadura (MIT), https://github.com/ArranPell/Quarry/pull/8
// The signed-angle bearing formula and the "closer than 3 m is arrived" rule come from that PR's
// ObjectiveGeometry.ScreenBearing and BearingArrow; this is a fresh, allocation-free implementation that
// takes plain floats so a test project can compile this one file with no Blish or MonoGame reference.
using System;

namespace Wisp.Services
{
    // The shared direction code: the Target List arrow calls this, and so will any later in-world guide,
    // so the two can never disagree on convention. World space is Blish's (Mumble transposed): X east,
    // Y north, Z up -- the same space as PlayerCharacter.Position and ObjectiveGeometry.ToWorld.
    public static class DirectionMath
    {
        // Closer than this on the ground and the target counts as reached (an arrow would only spin).
        public const float ArrivedGroundMetres = 3f;

        // A facing vector shorter than this (ground plane) has no usable direction -- looking straight
        // up or down, or a Mumble read that hasn't landed yet.
        private const float MinFacingLength = 1e-3f;

        private const float TwoPi = (float)(Math.PI * 2.0);

        public static Bearing Compute(
            float playerX, float playerY, float playerZ,
            float facingX, float facingY,
            float targetX, float targetY, float targetZ,
            bool heightKnown)
        {
            var dx = targetX - playerX;
            var dy = targetY - playerY;
            var ground = (float)Math.Sqrt((dx * dx) + (dy * dy));

            float? heightDelta = null;
            var distance = ground;

            if (heightKnown)
            {
                var dz = targetZ - playerZ;
                heightDelta = dz;
                distance = (float)Math.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
            }

            var compass = ground > 0f ? NormaliseTwoPi((float)Math.Atan2(dx, dy)) : 0f;

            var facingLength = (float)Math.Sqrt((facingX * facingX) + (facingY * facingY));
            var facingUsable = facingLength >= MinFacingLength;
            var arrived = ground < ArrivedGroundMetres || !facingUsable;

            var relative = 0f;
            if (facingUsable && ground > 0f)
            {
                // Signed angle from facing to target, counter-clockwise positive on a map with north up
                // (cross and dot of the two ground vectors). Negated, because the arrow turns clockwise
                // on screen: target to the right of where you look gives a positive result.
                var cross = (facingX * dy) - (facingY * dx);
                var dot = (facingX * dx) + (facingY * dy);
                relative = -(float)Math.Atan2(cross, dot);
            }

            return new Bearing(relative, compass, ground, distance, heightDelta, arrived);
        }

        // The height ("8 m up") is only worth saying when it helps find the spot: the player is close (ground
        // distance within HeightShownWithinGroundMetres) and not on the same level (a gap of at least
        // HeightShownMinDeltaMetres). Far away, the height says nothing the walk will not reveal.
        public const float HeightShownWithinGroundMetres = 30f;
        public const float HeightShownMinDeltaMetres = 5f;

        public static bool ShowHeight(float groundMetres, float heightDelta)
            => groundMetres <= HeightShownWithinGroundMetres && Math.Abs(heightDelta) >= HeightShownMinDeltaMetres;

        // "8 m up" / "8 m down" when ShowHeight says it helps; null otherwise.
        public static string HeightHint(float groundMetres, float heightDelta)
            => ShowHeight(groundMetres, heightDelta)
                ? Math.Abs(heightDelta).ToString("F0") + " m " + (heightDelta > 0f ? "up" : "down")
                : null;

        private static float NormaliseTwoPi(float radians)
        {
            var r = radians % TwoPi;
            return r < 0f ? r + TwoPi : r;
        }
    }

    public readonly struct Bearing
    {
        public Bearing(float relativeRadians, float compassRadians, float groundMetres, float distanceMetres, float? heightDelta, bool arrived)
        {
            this.RelativeRadians = relativeRadians;
            this.CompassRadians = compassRadians;
            this.GroundMetres = groundMetres;
            this.DistanceMetres = distanceMetres;
            this.HeightDelta = heightDelta;
            this.Arrived = arrived;
        }

        // 0 = straight ahead, positive = turn right (clockwise on screen), in (-pi, pi].
        public float RelativeRadians { get; }

        // 0 = north, clockwise, in [0, 2 pi). For a world-fixed or compass display.
        public float CompassRadians { get; }

        public float GroundMetres { get; }

        // 3-D when the height is known, else the ground distance.
        public float DistanceMetres { get; }

        // Target Z minus player Z; null when the target has no known height.
        public float? HeightDelta { get; }

        // Ground distance under ArrivedGroundMetres, or no usable facing: the arrow has nothing to say.
        public bool Arrived { get; }
    }
}
