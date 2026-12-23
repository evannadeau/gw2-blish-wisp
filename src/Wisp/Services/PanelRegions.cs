// The textured panel's regions as plain numbers, so they can be tested without Blish or MonoGame types. WindowChrome
// turns these into Rectangles.
using System;

namespace Wisp.Services
{
    public static class PanelRegions
    {
        // Asset 155985 is a 1024 x 1024 texture. Its panel has rough, half-transparent edges, outside Background.
        public const int TextureWidth = 1024;
        public const int TextureHeight = 1024;

        // x, y, width, height. Blish draws the texture so that Background's top left lands on the window's left edge, at
        // the title bar's bottom, and doesn't clip what falls outside the window. So a region that starts lower in the
        // art pushes the art up: 0.12.14 to 0.15.3 cropped 45 px off the top here, and the art stuck out above the title
        // bar. WindowTopLayout moves the content up instead; leave this region alone.
        public static readonly int[] Background = { 40, 26, 913, 691 };
        public static readonly int[] Content = { 70, 71, 839, 605 };

        // The part of a stretched texture that is right of the window's left edge: where to draw it (x, width) and which
        // texture columns to use (sourceX, sourceWidth).
        public static (int X, int Width, int SourceX, int SourceWidth) ClipLeft(int x, int width, int textureWidth)
        {
            if (x >= 0 || width <= 0)
            {
                return (x, width, 0, textureWidth);
            }

            var cut = Math.Min(-x, width);
            var sourceX = (int)Math.Round((double)cut * textureWidth / width);
            return (0, width - cut, sourceX, textureWidth - sourceX);
        }
    }
}
