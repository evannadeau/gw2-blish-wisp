using System;

namespace Wisp.Guide
{
    // 0.19.0: what the animated wisp looks like at a moment: two neighbouring frames of the flame, how far it is from the one
    // to the next, and how bright the light inside is (0 to 1).
    public readonly struct WispPose
    {
        public WispPose(int frame, int nextFrame, float mix, float light)
        {
            this.Frame = frame;
            this.NextFrame = nextFrame;
            this.Mix = mix;
            this.Light = light;
        }

        public int Frame { get; }

        public int NextFrame { get; }

        public float Mix { get; }

        public float Light { get; }
    }

    // The flame is a loop without a seam (tools/wisp-art/make_wisp.py draws it). The light isn't part of it: it swells and fades
    // to a random strength over a random time, so the whole never looks like a loop. Pure.
    public sealed class WispAnimation
    {
        public const int Frames = 64;
        public const int Columns = 8;
        public const double FramesPerSecond = 22;

        private const double ShortestSwell = 0.5;
        private const double LongestSwell = 2.2;

        private readonly Random random;
        private double start;
        private double length = 1;
        private float from = 0.4f;
        private float to = 0.8f;

        public WispAnimation(int seed) => this.random = new Random(seed);

        // seconds never goes back.
        public WispPose At(double seconds)
        {
            if (seconds - this.start > 10 * LongestSwell)
            {
                this.start = seconds; // not looked at for a while: carry on from here
            }

            while (seconds >= this.start + this.length)
            {
                this.start += this.length;
                this.length = ShortestSwell + (this.random.NextDouble() * (LongestSwell - ShortestSwell));
                this.from = this.to;
                this.to = (float)this.random.NextDouble();
            }

            var u = (float)Math.Max(0, (seconds - this.start) / this.length);
            var light = this.from + ((this.to - this.from) * u * u * (3f - (2f * u)));
            var at = (seconds * FramesPerSecond) % Frames;
            var frame = Math.Min((int)at, Frames - 1);
            return new WispPose(frame, (frame + 1) % Frames, (float)(at - frame), light);
        }
    }
}
