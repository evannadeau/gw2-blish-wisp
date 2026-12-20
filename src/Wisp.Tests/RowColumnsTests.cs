using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class RowColumnsTests
    {
        [Fact]
        public void SingleLineOrderIsArrowNameDistanceCountEyeIcon()
        {
            var c = RowLayout.SingleLine(300, 18, 50, 40, 14, 16);
            Assert.True(c.ArrowX < c.NameX);
            Assert.True(c.NameX + c.NameWidth < c.DistanceX);
            Assert.True(c.DistanceX + c.DistanceWidth < c.ProgressX);
            Assert.True(c.ProgressX + c.ProgressWidth < c.EyeX);
            Assert.True(c.EyeX + 14 < c.IconX);
            Assert.Equal(300, c.IconX + 16 + 2);
        }

        [Fact]
        public void NameGetsTheLeftoverAndNeverTheOthers()
        {
            var narrow = RowLayout.SingleLine(300, 18, 50, 40, 14, 16);
            var wide = RowLayout.SingleLine(400, 18, 50, 40, 14, 16);
            Assert.Equal(100, wide.NameWidth - narrow.NameWidth);
            // the right-hand columns do not move relative to the right edge
            Assert.Equal(300 - narrow.DistanceX, 400 - wide.DistanceX);
        }

        [Fact]
        public void NoDistanceGivesItsRoomToTheName()
        {
            var with = RowLayout.SingleLine(300, 18, 50, 40, 14, 16);
            var without = RowLayout.SingleLine(300, 18, 0, 40, 14, 16);
            Assert.True(without.NameWidth > with.NameWidth);
        }

        [Fact]
        public void TinyRowKeepsTheMinimumName()
        {
            Assert.Equal(RowLayout.MinNameWidth, RowLayout.SingleLine(80, 18, 50, 40, 14, 16).NameWidth);
        }

        [Fact]
        public void TwoLinesNameTakesFullWidthAndSecondLineFitsLeftOfTheCount()
        {
            var c = RowLayout.TwoLines(300, 18, 40, 14, 16);
            Assert.Equal(300 - 8, c.NameWidth);
            Assert.Equal(4, c.NameX);
            Assert.True(c.DistanceX + c.DistanceWidth <= c.ProgressX);
            Assert.True(c.ProgressX + c.ProgressWidth < c.EyeX);
        }

        // 0.12.16: the arrow slot is reserved whether the arrow shows or not (the operator wants the name at a fixed indent),
        // so the slot width does not depend on any switch: it is the arrow's side plus its gap, never 0.
        [Fact]
        public void ArrowSlotIsAlwaysReserved()
        {
            Assert.Equal(18, RowLayout.ArrowSlot(14));
            var single = RowLayout.SingleLine(300, RowLayout.ArrowSlot(14), 50, 40, 14, 16);
            Assert.Equal(RowLayout.EdgePad + 18, single.NameX);
            var two = RowLayout.TwoLines(300, RowLayout.ArrowSlot(14), 40, 14, 16);
            Assert.Equal(RowLayout.EdgePad, two.NameX);
            Assert.Equal(RowLayout.EdgePad + 18, two.DistanceX);
        }

        [Fact]
        public void HeadingIsTwoPxLargerThanBody()
        {
            foreach (var step in new[] { TextSizeStep.Small, TextSizeStep.Medium, TextSizeStep.Large, TextSizeStep.ExtraLarge })
            {
                Assert.Equal(TextSize.BodyPx(step) + 2, TextSize.HeadingPx(step));
                Assert.True(TextSize.HeadingPx(step) <= 20);
            }
        }
    }
}
