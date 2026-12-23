using System;

namespace Wisp.Guide
{
    // Where a camera-facing square in the world lands on a screen of width x height. Pure, so it can be tested.
    // Right and up are the axes WispGuideEntity builds its quad with, so both ways of drawing the wisp agree.
    public static class BillboardProjection
    {
        private const double NearMetres = 0.1;

        // forward: unit length. fieldOfView: vertical, radians. False when the point is behind the camera, or when the
        // camera looks straight up or down (no horizontal axis to build on).
        public static bool TryProject(GuidePoint position, float halfSize, GuidePoint camera, GuidePoint forward, float fieldOfView, float width, float height, out float x, out float y, out float sizePx)
        {
            x = y = sizePx = 0f;

            // right = forward x Z, up = right x forward.
            double rx = forward.Y, ry = -forward.X;
            var length = Math.Sqrt((rx * rx) + (ry * ry));
            if (length < 1e-3 || width <= 0f || height <= 0f)
            {
                return false;
            }

            rx /= length;
            ry /= length;
            double ux = ry * forward.Z, uy = -rx * forward.Z, uz = (rx * forward.Y) - (ry * forward.X);

            double dx = position.X - camera.X, dy = position.Y - camera.Y, dz = position.Z - camera.Z;
            var depth = (dx * forward.X) + (dy * forward.Y) + (dz * forward.Z);
            if (depth < NearMetres)
            {
                return false;
            }

            // Pixels per metre at that depth: the same across and up, because pixels are square.
            var scale = height * 0.5 / (depth * Math.Tan(fieldOfView * 0.5));
            x = (float)((width * 0.5) + (((dx * rx) + (dy * ry)) * scale));
            y = (float)((height * 0.5) - (((dx * ux) + (dy * uy) + (dz * uz)) * scale));
            sizePx = (float)(2.0 * halfSize * scale);
            return true;
        }
    }
}
