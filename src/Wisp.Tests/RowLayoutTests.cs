using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class RowLayoutTests
    {
        [Fact]
        public void ProgressColumn_FollowsTheText_WithinBounds()
        {
            Assert.Equal(46, RowLayout.ProgressColumnWidth(40, 24, 76));
            Assert.Equal(24, RowLayout.ProgressColumnWidth(0, 24, 76));
            Assert.Equal(76, RowLayout.ProgressColumnWidth(200, 24, 76));
        }

        [Fact]
        public void NameWidth_GetsEverythingLeftOfTheRightColumns()
        {
            // 400 wide row, progress 46 + eye 14 on the right, 8 gap.
            Assert.Equal(400 - 60 - 8, RowLayout.NameWidth(400, 60));
        }

        [Fact]
        public void NameWidth_GrowsWithTheRow_SoAWiderWindowTrimsLess()
        {
            Assert.True(RowLayout.NameWidth(600, 60) > RowLayout.NameWidth(300, 60));
        }

        [Fact]
        public void NameWidth_NeverBelowTheMinimum()
        {
            Assert.Equal(RowLayout.MinNameWidth, RowLayout.NameWidth(30, 100));
            Assert.Equal(RowLayout.MinNameWidth, RowLayout.NameWidth(-5, 0));
        }

        [Fact]
        public void LineWidth_ReservesIndentAndRightSide()
        {
            Assert.Equal(300 - 22 - 20, RowLayout.LineWidth(300, 22, 20));
            Assert.Equal(RowLayout.MinNameWidth, RowLayout.LineWidth(30, 22, 20));
        }

        [Fact]
        public void TrimWidth_IsTheLabelLessAnInset()
        {
            Assert.Equal(196, RowLayout.TrimWidth(200));
            Assert.Equal(RowLayout.MinNameWidth, RowLayout.TrimWidth(10));
        }

        [Fact]
        public void LargerTextStillFitsAWideRow()
        {
            // A wide window with a short progress text leaves the name nearly the whole row, not a fixed 76 px column off.
            var progress = RowLayout.ProgressColumnWidth(36, 24, 76);
            var name = RowLayout.NameWidth(500 - 0, progress + 14 + 4, 4);
            Assert.True(name > 400);
        }
    }

    public class InspectorSelectionTests
    {
        [Fact]
        public void StartsEmpty()
        {
            var selection = new InspectorSelection();
            Assert.False(selection.HasShown);
        }

        [Fact]
        public void UntrackingTheShownOne_ClearsIt()
        {
            var selection = new InspectorSelection();
            selection.Show(42);
            Assert.True(selection.OnUntracked(42));
            Assert.False(selection.HasShown);
        }

        [Fact]
        public void UntrackingAnotherOne_KeepsIt()
        {
            var selection = new InspectorSelection();
            selection.Show(42);
            Assert.False(selection.OnUntracked(7));
            Assert.Equal(42, selection.ShownId);
        }

        [Fact]
        public void Clear_ForgetsIt_AndALaterUntrackIsANoOp()
        {
            var selection = new InspectorSelection();
            selection.Show(42);
            selection.Clear();
            Assert.False(selection.HasShown);
            Assert.False(selection.OnUntracked(42));
        }

        [Fact]
        public void ShouldClear_OnlyForTheUnpinnedDefaultWindow()
        {
            Assert.True(InspectorSelection.ShouldClear(true, false));
            Assert.False(InspectorSelection.ShouldClear(true, true));
            Assert.False(InspectorSelection.ShouldClear(false, false));
        }

        [Fact]
        public void ClearVisible_StaysHiddenAfterPinThenUnpin()
        {
            Assert.True(InspectorSelection.ClearVisible(true, true, false));
            Assert.False(InspectorSelection.ClearVisible(true, true, true)); // pinned, or unpinned again
            Assert.False(InspectorSelection.ClearVisible(false, true, false)); // nothing shown
            Assert.False(InspectorSelection.ClearVisible(true, false, false)); // not a default window
        }

        [Fact]
        public void ShowingAnother_ReplacesIt()
        {
            var selection = new InspectorSelection();
            selection.Show(1);
            selection.Show(2);
            Assert.False(selection.OnUntracked(1));
            Assert.True(selection.OnUntracked(2));
        }
    }

    public class WindowFitMarginTests
    {
        [Fact]
        public void SafetyMargin_HasAFloor_AndScalesWithTheLine()
        {
            Assert.Equal(WindowFit.SafetyMarginPx, WindowFit.SafetyMargin(10));
            Assert.Equal(12, WindowFit.SafetyMargin(24));
        }

        [Fact]
        public void NeedsScroll_OnlyWhenContentIsTaller()
        {
            Assert.False(WindowFit.NeedsScroll(300, 300));
            Assert.False(WindowFit.NeedsScroll(290, 300));
            Assert.True(WindowFit.NeedsScroll(301, 300));
        }

        [Fact]
        public void FitWithMargin_LeavesRoomSoNoBarIsNeeded()
        {
            var rows = 400;
            var content = rows + WindowFit.SafetyMargin(16);
            var height = WindowFit.FitHeight(content, 60, 150, 2160);
            Assert.False(WindowFit.NeedsScroll(rows, height - 60));
        }
    }
}
