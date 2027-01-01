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

        // 0.33.0: the "?". Each at its window's smallest width.
        [Fact]
        public void TheWispWindowsHelpButtonSitsLeftOfTheOpenButtons()
        {
            Assert.True(TitleBarLayout.WispHelpX(902) + TitleBarLayout.ButtonSize < TitleBarLayout.TargetListX(902));
            Assert.True(TitleBarLayout.WispHelpX(902) > 300);
        }

        [Fact]
        public void TheTargetListsHelpButtonSitsBetweenTheWaypointAndOpenWisp()
        {
            const int width = 280;
            const int openWispX = width - 108;
            const int titleX = 58; // WindowChrome.TitleX

            Assert.True(TitleBarLayout.TargetListHelpX(width) + TitleBarLayout.HelpIconSize <= openWispX);
            Assert.True(TitleBarLayout.TargetListWaypointX(width) + TitleBarLayout.HelpIconSize <= TitleBarLayout.TargetListHelpX(width));
            Assert.True(width - TitleBarLayout.TargetListTitleReserve(true) <= TitleBarLayout.TargetListWaypointX(width));
            Assert.True(width - TitleBarLayout.TargetListTitleReserve(false) <= TitleBarLayout.TargetListHelpX(width));

            // "Targets" is 73 px in the title's font at the standard text size.
            Assert.True(width - TitleBarLayout.TargetListTitleReserve(true) - titleX >= 73);
        }

        [Theory]
        [InlineData(500)]
        [InlineData(900)]
        public void TheInspectorsHelpButtonSitsLeftOfClearInsideTheTitleReserve(int width)
        {
            Assert.True(TitleBarLayout.InspectorHelpX(width) + TitleBarLayout.HelpIconSize <= TitleBarLayout.InspectorClearX(width));
            Assert.True(width - TitleBarLayout.InspectorHelpX(width) <= 132);
            Assert.True(TitleBarLayout.HelpIconY + TitleBarLayout.HelpIconSize <= 40);
        }
    }
}
