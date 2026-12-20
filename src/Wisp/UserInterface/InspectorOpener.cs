using Blish_HUD.Controls;
using Wisp.Interfaces;

namespace Wisp.UserInterface
{
    // 0.12.9: the one "open the Inspector" action behind the Wisp title-bar button and the corner-icon menu. The
    // Inspector shows one achievement, so with nothing shown yet there is nothing to open: say so.
    public static class InspectorOpener
    {
        public const string NothingYetMessage = "The Inspector shows an achievement: click a row in the Target List first.";

        public static void Open(IInspectorWindowManager manager)
        {
            if (manager != null && !manager.ToggleDefault())
            {
                ScreenNotification.ShowNotification(NothingYetMessage);
            }
        }
    }
}
