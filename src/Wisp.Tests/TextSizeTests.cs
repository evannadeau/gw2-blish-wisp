using System;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class TextSizeTests
    {
        [Fact]
        public void Ladder_IsIncreasingAndMediumIsTheOldSize()
        {
            Assert.Equal(TextSize.BasePx, TextSize.BodyPx(TextSizeStep.Medium));
            Assert.True(TextSize.BodyPx(TextSizeStep.Small) < TextSize.BodyPx(TextSizeStep.Medium));
            Assert.True(TextSize.BodyPx(TextSizeStep.Medium) < TextSize.BodyPx(TextSizeStep.Large));
            Assert.True(TextSize.BodyPx(TextSizeStep.Large) < TextSize.BodyPx(TextSizeStep.ExtraLarge));
        }

        [Fact]
        public void Defaults_AreOneStepFromMedium()
        {
            Assert.Equal(TextSizeStep.Large, TextSize.TargetListDefault);
            Assert.Equal(TextSizeStep.Small, TextSize.InspectorDefault);
        }

        [Fact]
        public void NumeralPx_IsBodyPlusFour()
        {
            Assert.Equal(18, TextSize.NumeralPx(TextSizeStep.Medium));
            Assert.Equal(16, TextSize.NumeralPx(TextSizeStep.Small));
        }

        [Fact]
        public void Scale_IsIdentityAtMediumAndRoundsUp()
        {
            Assert.Equal(40, TextSize.Scale(40, TextSizeStep.Medium));
            Assert.Equal(46, TextSize.Scale(40, TextSizeStep.Large));   // 45.7
            Assert.Equal(35, TextSize.Scale(40, TextSizeStep.Small));   // 34.3
            Assert.Equal(21, TextSize.Scale(16, TextSizeStep.ExtraLarge)); // 20.57
        }

        [Fact]
        public void Normalize_BadValueFallsBackToMedium()
        {
            Assert.Equal(TextSizeStep.Medium, TextSize.Normalize((TextSizeStep)99));
            Assert.Equal(TextSizeStep.Large, TextSize.Normalize(TextSizeStep.Large));
        }

        [Theory]
        [InlineData(TextSizeStep.Small, 16)]
        [InlineData(TextSizeStep.Medium, 18)]
        [InlineData(TextSizeStep.Large, 20)]
        [InlineData(TextSizeStep.ExtraLarge, 22)]
        public void TitlePx_IsBodyPlusFour(TextSizeStep step, int expected)
        {
            Assert.Equal(expected, TextSize.TitlePx(step));
        }

        [Fact]
        public void Titles_AreLargerThanBodyAndTargetListTitleIsLargerThanInspectorTitle()
        {
            foreach (TextSizeStep step in Enum.GetValues(typeof(TextSizeStep)))
            {
                Assert.True(TextSize.TitlePx(step) > TextSize.BodyPx(step));
            }

            Assert.True(TextSize.TitlePx(TextSize.TargetListDefault) > TextSize.TitlePx(TextSize.InspectorDefault));
            // Both are well under Blish's native 32 px title the Inspector used before 0.12.6.
            Assert.True(TextSize.TitlePx(TextSize.InspectorDefault) < 32);
        }

        [Theory]
        [InlineData(-5, 0)]
        [InlineData(0, 0)]
        [InlineData(40, 40)]
        [InlineData(100, 100)]
        [InlineData(250, 100)]
        public void ClampOpacityPercent_StaysInZeroToHundred(int input, int expected)
        {
            Assert.Equal(expected, TextSize.ClampOpacityPercent(input));
        }

        [Fact]
        public void OverlayAlpha_IsAFractionAndClamped()
        {
            Assert.Equal(0f, TextSize.OverlayAlpha(0));
            Assert.Equal(0.5f, TextSize.OverlayAlpha(50));
            Assert.Equal(1f, TextSize.OverlayAlpha(400));
            Assert.Equal(0f, TextSize.OverlayAlpha(-10));
        }
    }
}
