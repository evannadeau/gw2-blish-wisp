using System;
using System.Threading.Tasks;
using Wisp.Models;

namespace Wisp.Interfaces
{
    /// <summary>
    /// 0.13.0 (docs/NO-SPOILERS-DESIGN.md): the No Spoilers buttons. Hide all and Hide story items turn Pathing
    /// categories off after recording what was on; Restore turns those back on. Nothing happens until a button is
    /// pressed.
    /// </summary>
    public interface IPathingHideService
    {
        // True while a button's pass is running.
        bool Busy { get; }

        // True when there is something for Restore to turn back on.
        bool HasSnapshot { get; }

        // Null when the buttons can run; otherwise a short reason, for a tooltip.
        string Unavailable { get; }

        // The last button's result line ("Hid 2,638 items"), or null.
        string LastResult { get; }

        // Raised (on the main thread) when Busy, HasSnapshot or LastResult changes.
        event Action StateChanged;

        // Each returns the result line.
        Task<string> HideAllAsync();

        Task<string> HideStoryAsync();

        Task<string> RestoreAsync();

        // Called by the Pack items setting's owner. Switching to Leave alone restores the snapshot.
        void ModeChanged(PackItemsMode oldMode, PackItemsMode newMode);

        // Once per frame: runs a restore that's owed once Pathing is ready.
        void Update();
    }
}
