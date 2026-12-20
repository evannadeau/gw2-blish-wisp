using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class TitleBarLayoutTests
    {
        [Theory]
        [InlineData(900)]
        [InlineData(1200)]
        public void TheOpenButtonsDoNotOverlapEachOtherOrTheCloseButton(int width)
        {
            var targetRight = TitleBarLayout.TargetListX(width) + TitleBarLayout.ButtonSize;
            var inspectorLeft = TitleBarLayout.InspectorX(width);
            var inspectorRight = inspectorLeft + TitleBarLayout.ButtonSize;

            Assert.True(targetRight < inspectorLeft);

            // WindowBase2's close button starts about 48 px in from the right edge.
            Assert.True(inspectorRight <= width - 44);

            // Inside the 40 px title bar, and clear of the emblem and the title on the left.
            Assert.True(TitleBarLayout.ButtonY + TitleBarLayout.ButtonSize <= 40);
            Assert.True(TitleBarLayout.TargetListX(width) > 300);
        }

        [Theory]
        [InlineData(500)]
        [InlineData(900)]
        public void TheInspectorClearButtonSitsLeftOfTheOverlayGlyphWithoutOverlap(int width)
        {
            var clearLeft = TitleBarLayout.InspectorClearX(width);
            var clearRight = clearLeft + TitleBarLayout.ButtonSize;
            var glyphLeft = width - TitleBarLayout.OverlayGlyphX;

            Assert.True(clearRight < glyphLeft);
            Assert.True(width - clearLeft <= 132); // the title reserve (WindowChrome.InspectorTitleReserve) covers it
            Assert.True(TitleBarLayout.ButtonY + TitleBarLayout.ButtonSize <= 40);
        }
    }
}
