using System;
using System.IO;
using Wisp.Guide;
using Xunit;

namespace Wisp.Tests
{
    public class WispAnimationTests
    {
        [Fact]
        public void TheFlame_RunsThroughEveryFrame_AndWrapsAround()
        {
            var animation = new WispAnimation(1);
            for (var i = 0; i < WispAnimation.Frames * 2; i++)
            {
                var pose = animation.At((i + 0.25) / WispAnimation.FramesPerSecond);
                Assert.Equal(i % WispAnimation.Frames, pose.Frame);
                Assert.Equal((i + 1) % WispAnimation.Frames, pose.NextFrame);
                Assert.InRange(pose.Mix, 0.2f, 0.3f);
            }
        }

        [Fact]
        public void TheLight_StaysInRange_MovesSmoothly_AndVaries()
        {
            var animation = new WispAnimation(5);
            float last = animation.At(0).Light, least = 1, most = 0;
            for (var t = 0.0; t < 120; t += 1 / 60.0)
            {
                var light = animation.At(t).Light;
                Assert.InRange(light, 0f, 1f);
                Assert.InRange(Math.Abs(light - last), 0f, 0.06f);
                least = Math.Min(least, light);
                most = Math.Max(most, light);
                last = light;
            }

            Assert.True(least < 0.2f && most > 0.8f);
        }

        [Fact]
        public void ALongPause_IsSkipped()
        {
            var animation = new WispAnimation(1);
            animation.At(1);
            var pose = animation.At(1e7);
            Assert.InRange(pose.Light, 0f, 1f);
            Assert.InRange(pose.Frame, 0, WispAnimation.Frames - 1);
        }

        // The flame's picture is a square grid of whole frames.
        [Fact]
        public void TheFlamePicture_FitsTheGrid()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Wisp", "ref", "wisp_flame.png")))
            {
                dir = dir.Parent;
            }

            if (dir == null)
            {
                return;
            }

            var header = new byte[24];
            using (var file = File.OpenRead(Path.Combine(dir.FullName, "Wisp", "ref", "wisp_flame.png")))
            {
                Assert.Equal(24, file.Read(header, 0, 24));
            }

            int Size(int at) => (header[at] << 24) | (header[at + 1] << 16) | (header[at + 2] << 8) | header[at + 3];
            Assert.Equal(Size(16), Size(20));
            Assert.Equal(0, Size(16) % WispAnimation.Columns);
            Assert.Equal(WispAnimation.Frames, WispAnimation.Columns * WispAnimation.Columns);
        }
    }
}
