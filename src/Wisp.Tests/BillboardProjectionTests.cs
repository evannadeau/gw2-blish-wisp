using System;
using System.Numerics;
using Wisp.Guide;
using Xunit;

namespace Wisp.Tests
{
    public class BillboardProjectionTests
    {
        private const float W = 2560f, H = 1440f, Fov = 1.2f;

        private static GuidePoint P(float x, float y, float z) => new GuidePoint(x, y, z);

        [Fact]
        public void StraightAhead_IsTheMiddleOfTheScreen()
        {
            Assert.True(BillboardProjection.TryProject(P(0, 10, 0), 0.5f, P(0, 0, 0), P(0, 1, 0), Fov, W, H, out var x, out var y, out _));
            Assert.Equal(W / 2, x, 2);
            Assert.Equal(H / 2, y, 2);
        }

        [Fact]
        public void EastIsRight_AndHigherIsUp_WhenLookingNorth()
        {
            Assert.True(BillboardProjection.TryProject(P(2, 10, 3), 0.5f, P(0, 0, 0), P(0, 1, 0), Fov, W, H, out var x, out var y, out _));
            Assert.True(x > W / 2);
            Assert.True(y < H / 2);
        }

        [Fact]
        public void BehindTheCamera_OrLookingStraightDown_IsNotDrawn()
        {
            Assert.False(BillboardProjection.TryProject(P(0, -5, 0), 0.5f, P(0, 0, 0), P(0, 1, 0), Fov, W, H, out _, out _, out _));
            Assert.False(BillboardProjection.TryProject(P(0, 0, -5), 0.5f, P(0, 0, 0), P(0, 0, -1), Fov, W, H, out _, out _, out _));
        }

        // The 3D path's own maths (look-at view, then perspective), for cameras pointing every which way.
        [Theory]
        [InlineData(0.3f, -0.2f)]
        [InlineData(2.1f, -0.7f)]
        [InlineData(-1.4f, 0.4f)]
        [InlineData(3.0f, -1.2f)]
        public void MatchesTheViewAndProjectionMatrices(float yaw, float pitch)
        {
            var f = new Vector3((float)(Math.Sin(yaw) * Math.Cos(pitch)), (float)(Math.Cos(yaw) * Math.Cos(pitch)), (float)Math.Sin(pitch));
            var cam = new Vector3(120, -40, 35);
            var right = Vector3.Normalize(Vector3.Cross(f, Vector3.UnitZ));
            var up = Vector3.Cross(right, f);
            var pos = cam + (f * 9f) + (right * 1.5f) + (up * -0.8f);
            var m = Matrix4x4.CreateLookAt(cam, cam + f, Vector3.UnitZ) * Matrix4x4.CreatePerspectiveFieldOfView(Fov, W / H, 0.01f, 1000f);

            Vector2 Px(Vector3 p)
            {
                var c = Vector4.Transform(new Vector4(p, 1), m);
                return new Vector2(((c.X / c.W) + 1) * W / 2, (1 - (c.Y / c.W)) * H / 2);
            }

            Assert.True(BillboardProjection.TryProject(P(pos.X, pos.Y, pos.Z), 0.4f, P(cam.X, cam.Y, cam.Z), P(f.X, f.Y, f.Z), Fov, W, H, out var x, out var y, out var size));
            var expected = Px(pos);
            Assert.InRange(x - expected.X, -0.1f, 0.1f);
            Assert.InRange(y - expected.Y, -0.1f, 0.1f);
            Assert.InRange(size - (Px(pos + (right * 0.4f)) - Px(pos - (right * 0.4f))).X, -0.2f, 0.2f);
        }
    }
}
