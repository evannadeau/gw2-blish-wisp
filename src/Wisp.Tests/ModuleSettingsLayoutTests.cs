using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // 0.12.28 (#88): the labels under the Module Settings buttons were clipped at the bottom on a 4K display. The label
    // box is now sized from the font's line height, with room for descenders and the shadow, and always fits the cell.
    public class ModuleSettingsLayoutTests
    {
        [Theory]
        [InlineData(0, 18)]
        [InlineData(151, 18)]
        [InlineData(200, 18)]
        [InlineData(260, 18)]
        [InlineData(600, 18)]
        [InlineData(151, 40)]
        [InlineData(260, 64)]
        public void LabelFitsInsideTheCell(int panelHeight, int lineHeight)
        {
            var cell = ModuleSettingsLayout.Cell(panelHeight, lineHeight);
            Assert.True(cell.LabelY + cell.LabelHeight <= cell.Height,
                $"label bottom {cell.LabelY + cell.LabelHeight} > cell {cell.Height}");
        }

        [Theory]
        [InlineData(18)]
        [InlineData(40)]
        public void LabelBoxIsTallerThanTheLine(int lineHeight)
        {
            var cell = ModuleSettingsLayout.Cell(260, lineHeight);
            Assert.True(cell.LabelHeight >= lineHeight + ModuleSettingsLayout.LabelPad);
        }

        [Theory]
        [InlineData(151, 18)]
        [InlineData(260, 18)]
        [InlineData(260, 40)]
        public void LabelSitsBelowTheIcon(int panelHeight, int lineHeight)
        {
            var cell = ModuleSettingsLayout.Cell(panelHeight, lineHeight);
            Assert.True(cell.IconY >= 0);
            Assert.True(cell.LabelY >= cell.IconY + ModuleSettingsLayout.IconSize);
        }

        [Fact]
        public void UsesThePanelHeightWhenItIsTallEnough()
        {
            Assert.Equal(400, ModuleSettingsLayout.Cell(400, 18).Height);
        }

        [Fact]
        public void CellWidthSharesThePanel()
        {
            Assert.Equal(300, ModuleSettingsLayout.CellWidth(900, 3));
            Assert.Equal(ModuleSettingsLayout.MinCellWidth, ModuleSettingsLayout.CellWidth(0, 3));
            Assert.Equal(ModuleSettingsLayout.MinCellWidth, ModuleSettingsLayout.CellWidth(900, 0));
        }
    }
}
