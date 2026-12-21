using Wisp.Guide;
using Xunit;
using static Wisp.Tests.NexusFeedTests;

namespace Wisp.Tests
{
    public class NexusFeedFrameTests
    {
        private static NexusFeedSnapshot Snap(byte[] b)
        {
            Assert.Equal(NexusFeedParse.Ok, NexusFeedParser.TryParse(b, out var s));
            return s;
        }

        // Mumble's raw avatar position for the default buffer's character (10, 20, 30), in Blish's world space.
        private static readonly GuidePoint MumbleRaw = MumbleSpace.ToWorld(10, 20, 30);

        [Fact]
        public void TryUse_SwapsAxesLikeMumble_AndNormalisesForward()
        {
            var s = Snap(Buffer(fwdX: 0f, fwdY: 0f, fwdZ: 1.2f));
            Assert.True(NexusFeedFrame.TryUse(s, MumbleRaw, 15, out var f));
            Assert.Equal(10f, f.Player.X);
            Assert.Equal(30f, f.Player.Y); // game Z lands in world Y
            Assert.Equal(20f, f.Player.Z); // game Y (up) lands in world Z
            Assert.Equal(11f, f.Camera.X);
            Assert.Equal(25f, f.Camera.Y);
            Assert.Equal(22f, f.Camera.Z);
            Assert.Equal(0f, f.Forward.X, 5);
            Assert.Equal(1f, f.Forward.Y, 5);
            Assert.Equal(0f, f.Forward.Z, 5);
            Assert.Equal(1f, f.FieldOfView);
        }

        [Fact]
        public void TryUse_RejectsAFarAwayCharacter_SoWrongUnitsFallBack()
        {
            // Off by 26 m from Mumble (more than a tick of the fastest mount): units or axes don't match.
            Assert.False(NexusFeedFrame.TryUse(Snap(Buffer(charX: 36f)), MumbleRaw, 15, out _));
            Assert.True(NexusFeedFrame.TryUse(Snap(Buffer(charX: 30f)), MumbleRaw, 15, out _));
            // Centimetres or inches would be wildly off.
            Assert.False(NexusFeedFrame.TryUse(Snap(Buffer(charX: 1000f, charY: 2000f, charZ: 3000f)), MumbleRaw, 15, out _));
        }

        [Fact]
        public void TryUse_RejectsAnotherMap_ButNotAnUnknownOne()
        {
            Assert.False(NexusFeedFrame.TryUse(Snap(Buffer(mapId: 16)), MumbleRaw, 15, out _));
            Assert.True(NexusFeedFrame.TryUse(Snap(Buffer(mapId: 16)), MumbleRaw, 0, out _));
        }

        [Theory]
        [InlineData(0f)]
        [InlineData(3.2f)] // more than pi: not radians
        [InlineData(70f)] // degrees
        [InlineData(-1f)]
        public void TryUse_RejectsAFovThatIsNotRadians(float fov)
        {
            Assert.False(NexusFeedFrame.TryUse(Snap(Buffer(fov: fov)), MumbleRaw, 15, out _));
        }

        [Fact]
        public void TryUse_RejectsAZeroOrHugeForward()
        {
            Assert.False(NexusFeedFrame.TryUse(Snap(Buffer(fwdX: 0f, fwdY: 0f, fwdZ: 0f)), MumbleRaw, 15, out _));
            Assert.False(NexusFeedFrame.TryUse(Snap(Buffer(fwdX: 0f, fwdY: 0f, fwdZ: 5f)), MumbleRaw, 15, out _));
        }
    }
}
