using System.Collections.Generic;

namespace Wisp.Guide
{
    // The dots on the Settings tab's Guide page that say what the World wisp has to work with. Pure.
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

        public const string NoLivePositions = "No live positions, so you're seeing the 2D wisp and its options. For the 3D wisp, turn on BhudLens and add RTAPI in Nexus.";

        // 0.32.1: the page was opened without them, so it still has the 2D options (GuideOptions).
        public const string LiveNow = "Live positions are on now. Open this page again for the 3D wisp's options.";

        // Blish's own Mumble client lives in Gw2Sharp, next to its interface. A module that hands Blish the game's live
        // camera (BhudLens, from RTAPI) does it by putting its own client in that one's place, and takes it out again when
        // RTAPI stops sending. So a client from anywhere else is taken to be live. One gap, accepted: outside gameplay (a
        // cinematic) or while the map changes, BhudLens keeps its client in place but passes Mumble's own positions through, so
        // for that moment the wisp follows Mumble. No module is named here.
        public static bool IsLiveClient(string clientAssembly, string gw2SharpAssembly)
            => clientAssembly != null && gw2SharpAssembly != null && clientAssembly != gw2SharpAssembly;

        public static IReadOnlyList<StatusItem> Items(bool bhudLensInstalled, bool bhudLensEnabled, bool live)
        {
            return new[]
            {
                new StatusItem("BhudLens", bhudLensEnabled,
                    bhudLensEnabled ? "The BhudLens module is on."
                    : bhudLensInstalled ? "BhudLens is installed but turned off. Turn it on under Manage Modules."
                    : "Not installed. BhudLens is a Blish HUD module; it also needs its addon in Nexus."),
                new StatusItem("RTAPI", live,
                    live ? "Wisp is getting the game's live positions, so the World wisp can show."
                    : "No live positions. They need the RTAPI addon in Nexus, and BhudLens on with Use RTAPI Positions ticked."),
            };
        }

        // The line under the dots. It only has room on a page that was opened (or the style changed) with World picked and no
        // live positions (GuideOptions.HasNoteRoom).
        public static string Note(GuideStyle style, bool live) => style != GuideStyle.World ? null : live ? LiveNow : NoLivePositions;
    }
}
