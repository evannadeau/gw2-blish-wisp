using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // Which of an achievement's steps the game confirms.
    public static class StepProgress
    {
        // A bit of -1: the wiki's step has no match among the API's, so there's nothing to tick.
        public static string OpenTooltip(int bit)
            => bit < 0 ? "Not done. Can't be ticked: no match in the game's list." : "Not done. Right-click to tick it, and Wisp skips it.";

        // The API lists the finished steps only while the achievement is open. Once all of it is done, every step is.
        public static bool IsConfirmed(bool achievementDone, IEnumerable<int> finishedBits, int bit)
            => achievementDone || (bit >= 0 && finishedBits != null && finishedBits.Contains(bit));
    }
}
