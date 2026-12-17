using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // DistanceText.HeightHint takes a RemainingObjective and an XNA Vector3 (Blish side, not linkable), so
    // its rule lives in DirectionMath.HeightHint, which it calls; this tests that rule and its wording.
    public class HeightHintTests
    {
        [Theory]
        [InlineData(10f, 8f, "8 m up")]
        [InlineData(10f, -8f, "8 m down")]
        [InlineData(0f, 5f, "5 m up")]
        [InlineData(30f, -5f, "5 m down")]
        public void CloseAndOnAnotherLevel_SaysUpOrDown(float ground, float delta, string expected)
            => Assert.Equal(expected, DirectionMath.HeightHint(ground, delta));

        [Fact]
        public void CloseButSameLevel_SaysNothing()
            => Assert.Null(DirectionMath.HeightHint(10f, 4.9f));

        [Fact]
        public void FarAway_SaysNothing()
            => Assert.Null(DirectionMath.HeightHint(30.5f, 20f));

        [Fact]
        public void ExactlyAtTheThresholds_IsShown()
        {
            Assert.NotNull(DirectionMath.HeightHint(DirectionMath.HeightShownWithinGroundMetres, DirectionMath.HeightShownMinDeltaMetres));
            Assert.NotNull(DirectionMath.HeightHint(DirectionMath.HeightShownWithinGroundMetres, -DirectionMath.HeightShownMinDeltaMetres));
        }

        [Fact]
        public void ZeroDelta_SaysNothing()
            => Assert.Null(DirectionMath.HeightHint(1f, 0f));
    }
}
