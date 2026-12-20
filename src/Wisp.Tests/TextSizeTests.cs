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
    }
}
