using System;

namespace Wisp.Guide
{
    // Mumble (Gw2Sharp) is left-handed with Y up; Blish's world is Z up. Blish's own Vector3Extensions.ToXnaVector3
    // maps (X, Y, Z) to (X, Z, Y); this is the same conversion.
    public static class MumbleSpace
    {
        public static GuidePoint ToWorld(double mumbleX, double mumbleY, double mumbleZ)
        {
            return new GuidePoint((float)mumbleX, (float)mumbleZ, (float)mumbleY);
        }
    }

    // One frame's live character and camera, in Blish's world space: what the World wisp is placed with. Pure.
    public struct LiveFrame
    {
        // Blish clamps Mumble's FOV to (0.01, pi - 0.01) radians; outside that it isn't radians.
        public const float MinFov = 0.01f;
        public const float MaxFov = (float)Math.PI - 0.01f;

        public GuidePoint Player;
        public GuidePoint Camera;
        public GuidePoint Forward;   // unit length
        public float FieldOfView;

        // False when the camera makes no sense; the forward it is given needn't be exactly unit length.
        public static bool TryBuild(GuidePoint player, GuidePoint camera, GuidePoint forward, float fieldOfView, out LiveFrame frame)
        {
            frame = default;

            if (!(fieldOfView > MinFov && fieldOfView < MaxFov))
            {
                return false;
            }

            var length = Math.Sqrt((forward.X * forward.X) + (forward.Y * forward.Y) + (forward.Z * forward.Z));
            if (!(length > 0.5 && length < 1.5))
            {
                return false;
            }

            var k = (float)(1.0 / length);
            frame.Player = player;
            frame.Camera = camera;
            frame.Forward = new GuidePoint(forward.X * k, forward.Y * k, forward.Z * k);
            frame.FieldOfView = fieldOfView;
            return true;
        }
    }

    // Whether the World wisp can show. Live positions switch it on at once; losing them switches it off only after
    // HoldSeconds, so a hitch or a loading screen doesn't flash the 2D wisp; until then
    // no wisp is drawn. Pure.
    public sealed class LiveHold
    {
        public const double HoldSeconds = 2.0;

        private double sinceLive = double.PositiveInfinity;

        public bool Update(bool live, double elapsedSeconds)
        {
            this.sinceLive = live ? 0 : this.sinceLive + elapsedSeconds;
            return this.sinceLive < HoldSeconds;
        }
    }
}
