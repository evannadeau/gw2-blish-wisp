using Blish_HUD.Controls;

namespace Wisp.Interfaces
{
    public interface IFormattedLabelHtmlService
    {
        FormattedLabelBuilder CreateLabel(string textWithHtml, Blish_HUD.ContentService.FontSize? fontSize = null);
    }
}