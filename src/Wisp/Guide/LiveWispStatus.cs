using System.Collections.Generic;

namespace Wisp.Guide
{
    // 0.17.0: the dots on the Settings tab that say what the smooth World wisp has to work with. Pure.
    public readonly struct StatusItem
    {
        public StatusItem(string label, bool on, string tooltip)
        {
            this.Label = label;
            this.On = on;
            this.Tooltip = tooltip;
        }

        public string Label { get; }

        public bool On { get; }

        public string Tooltip { get; }
    }

    public static class LiveWispStatus
    {
        public const string BhudLensNamespace = "obiwancantobi.bhudlens";

        // Blish's own Mumble client lives in Gw2Sharp, next to its interface. A module that hands Blish the game's live
        // camera (BhudLens, from RTAPI) does it by putting its own client in that one's place, and takes it out again when
        // it has nothing live to give. So a client from anywhere else means live positions. No module is named here.
        public static bool IsLiveClient(string clientAssembly, string gw2SharpAssembly)
            => clientAssembly != null && gw2SharpAssembly != null && clientAssembly != gw2SharpAssembly;

        // liveFromBlish: IsLiveClient for Blish's current client. addon: Wisp's own Nexus addon.
        public static IReadOnlyList<StatusItem> Items(bool bhudLensInstalled, bool bhudLensEnabled, bool liveFromBlish, NexusFeedStatus addon)
        {
            var rtapi = liveFromBlish || addon == NexusFeedStatus.Fresh;
            return new[]
            {
                new StatusItem("BhudLens", bhudLensEnabled,
                    bhudLensEnabled ? "The BhudLens module is on."
                    : bhudLensInstalled ? "BhudLens is installed but turned off. Turn it on under Manage Modules."
                    : "Not installed. BhudLens is a Blish HUD module; it also needs its addon in Nexus."),
                new StatusItem("RTAPI", rtapi,
                    rtapi ? "Wisp is getting the game's live positions, so the World wisp moves smoothly."
                    : "No live positions. They need the RTAPI addon in Nexus, and BhudLens on with Use RTAPI Positions ticked."),
                new StatusItem("Wisp's Nexus addon", addon == NexusFeedStatus.Fresh, "Optional: " + NexusFeedStatusText.For(addon) + "."),
            };
        }
    }
}
