using System;

namespace Wisp.Guide
{
    // 0.17.5. BhudLens shifts each thing in Blish's 3D layer from the camera it was drawn with to the camera of the game
    // frame it lands in, as if it stood still in the world, using the depth it was drawn at. That is right for a marker. The
    // wisp moves with the player, so at its true depth it is left behind by a different amount each frame.
    //
    // The shift caused by the camera's own movement shrinks with depth. So the wisp is drawn further along the same line of
    // sight, and bigger to match: on screen it looks the same, and it is shifted less. This works out how much further, from
    // how the camera and the wisp are moving: running straight (both move alike) puts it as far as it goes, so it isn't
    // shifted; turning the camera around a wisp that stays put (hovering over its target) leaves it at its true depth, where
    // the shift is exactly right. Further from the target, turning the camera moves the wisp too (GuideMath.Ahead, 0.26.0), and
    // it goes as much further out as that movement asks for.
    // It needs no guess at how late the frame lands. Pure.
    public sealed class ShiftDepth
    {
        // Blish's far plane is 1000 m; past a few hundred the leftover shift is far below a pixel.
        public const float MaxMetres = 600f;

        private const double SmoothSeconds = 0.08;
        private const double MinCameraSpeed = 0.1;   // metres per second across the line of sight
        private const double TeleportMetres = 15;

        private bool have;
        private GuidePoint lastCamera;
        private GuidePoint lastWisp;
        private double time;
        private double cx, cy, cz;
        private double wx, wy, wz;

        public void Reset()
        {
            this.have = false;
            this.time = this.cx = this.cy = this.cz = this.wx = this.wy = this.wz = 0;
        }

        // Once per frame, with that frame's live camera and wisp. Returns how many times further than the wisp to draw it.
        public float Update(double elapsedSeconds, GuidePoint camera, GuidePoint wisp)
        {
            double rx = wisp.X - camera.X, ry = wisp.Y - camera.Y, rz = wisp.Z - camera.Z;
            var distance = Math.Sqrt((rx * rx) + (ry * ry) + (rz * rz));

            if (this.have)
            {
                double dcx = camera.X - this.lastCamera.X, dcy = camera.Y - this.lastCamera.Y, dcz = camera.Z - this.lastCamera.Z;
                if ((dcx * dcx) + (dcy * dcy) + (dcz * dcz) > TeleportMetres * TeleportMetres)
                {
                    this.Reset();
                }
                else
                {
                    // Decaying sums of movement and of time: their ratio is a smoothed speed, and a frame that repeats the
                    // last sample doesn't upset it.
                    var keep = Math.Exp(-Math.Max(elapsedSeconds, 0) / SmoothSeconds);
                    this.time = (this.time * keep) + elapsedSeconds;
                    this.cx = (this.cx * keep) + dcx;
                    this.cy = (this.cy * keep) + dcy;
                    this.cz = (this.cz * keep) + dcz;
                    this.wx = (this.wx * keep) + (wisp.X - this.lastWisp.X);
                    this.wy = (this.wy * keep) + (wisp.Y - this.lastWisp.Y);
                    this.wz = (this.wz * keep) + (wisp.Z - this.lastWisp.Z);
                }
            }

            this.have = true;
            this.lastCamera = camera;
            this.lastWisp = wisp;

            if (distance < 0.01 || this.time <= 0)
            {
                return 1f;
            }

            // Only movement across the line of sight shows on screen.
            rx /= distance;
            ry /= distance;
            rz /= distance;
            var along = (this.cx * rx) + (this.cy * ry) + (this.cz * rz);
            double ax = this.cx - (along * rx), ay = this.cy - (along * ry), az = this.cz - (along * rz);
            var across = (ax * ax) + (ay * ay) + (az * az);
            var min = MinCameraSpeed * this.time;
            if (across < min * min)
            {
                return 1f;
            }

            // At n times the distance the shift moves the wisp by -camera/n on screen; it should move by wisp - camera.
            // The closest match is 1/n = camera . (camera - wisp) / |camera|^2.
            var inverse = ((ax * (this.cx - this.wx)) + (ay * (this.cy - this.wy)) + (az * (this.cz - this.wz))) / across;
            var smallest = Math.Min(1.0, distance / MaxMetres);
            return (float)(1.0 / Math.Min(1.0, Math.Max(smallest, inverse)));
        }
    }
}
