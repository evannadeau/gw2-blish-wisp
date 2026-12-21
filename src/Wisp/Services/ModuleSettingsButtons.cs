// 0.12.22: the buttons on Blish's Manage Modules > Wisp > Module Settings panel, in order, and the Wisp window tab
// each one opens (a MainWindowTabs name). Module.GetSettingsView turns each into an icon button.
using System.Collections.Generic;

namespace Wisp.Services
{
    public static class ModuleSettingsButtons
    {
        public static readonly IReadOnlyList<(string Label, string Tab)> All = new[]
        {
            ("Open Settings", MainWindowTabs.Settings),
            ("Open Story", MainWindowTabs.Story),
            ("Open Here", MainWindowTabs.Here),
        };
    }
}
