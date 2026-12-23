using System.ComponentModel;

namespace Wisp.Guide
{
    // 0.17.4: where the World wisp is drawn while BhudLens draws Blish's 3D layer inside the game. Without BhudLens's 3D layer
    // everything of Blish's is over the game, so it changes nothing. The names follow BhudLens's own "Draw 3D Elements".
    public enum WispLayer
    {
        // Painted on Blish's flat layer, which BhudLens doesn't shift: the steadiest.
        [Description("Over Game UI (smoothest)")]
        OverGameUi = 0,

        // On BhudLens's 3D layer, behind the game's windows and HUD, drawn to come out right after the shift (ShiftDepth).
        [Description("Behind Game UI (some jitter)")]
        BehindGameUi = 1,
    }
}
