using Blish_HUD.Controls;
using Wisp.Interfaces;

namespace Wisp.UserInterface
{
    // The one "open the Inspector" action behind the Wisp title-bar button and the corner-icon menu. 0.12.10: it always
    // opens; with nothing selected the Inspector shows a short placeholder saying what to select.
    public static class InspectorOpener
    {
        public static void Open(IInspectorWindowManager manager) => manager?.ToggleDefault();
    }
}
