using Wisp.Guide;
using Xunit;

namespace Wisp.Tests
{
    public class LiveFrameTests
    {
        private static readonly GuidePoint Player = new GuidePoint(1, 2, 3);
        private static readonly GuidePoint Camera = new GuidePoint(4, 5, 6);

        [Fact]
        public void MumbleSpace_SwapsYAndZLikeBlishToXnaVector3()
        {
            var p = MumbleSpace.ToWorld(1.0, 2.0, 3.0);
            Assert.Equal(1f, p.X);
            Assert.Equal(3f, p.Y);
            Assert.Equal(2f, p.Z);
        }

        [Fact]
        public void TryBuild_KeepsPositions_AndNormalisesForward()
        {
            Assert.True(LiveFrame.TryBuild(Player, Camera, new GuidePoint(0, 1.2f, 0), 1f, out var f));
            Assert.Equal(2f, f.Player.Y);
            Assert.Equal(6f, f.Camera.Z);
            Assert.Equal(1f, f.Forward.Y, 5);
            Assert.Equal(1f, f.FieldOfView);
        }

        [Theory]
        [InlineData(0f)]
        [InlineData(3.2f)] // more than pi: not radians
        [InlineData(70f)] // degrees
        [InlineData(-1f)]
        [InlineData(float.NaN)]
        public void TryBuild_RejectsAFovThatIsNotRadians(float fov)
            => Assert.False(LiveFrame.TryBuild(Player, Camera, new GuidePoint(0, 1, 0), fov, out _));

        [Theory]
        [InlineData(0f)]
        [InlineData(5f)]
        [InlineData(float.NaN)]
        public void TryBuild_RejectsAZeroOrHugeForward(float length)
            => Assert.False(LiveFrame.TryBuild(Player, Camera, new GuidePoint(0, length, 0), 1f, out _));

        [Fact]
        public void LiveHold_IsOnAtOnce_AndRidesOutAShortGap()
        {
            var hold = new LiveHold();
            Assert.False(hold.Update(false, 0.01)); // never live: the 2D wisp straight away
            Assert.True(hold.Update(true, 0.01));
            Assert.True(hold.Update(false, 1.5));
            Assert.False(hold.Update(false, 0.6));
            Assert.True(hold.Update(true, 0.01));
        }
    }
}
