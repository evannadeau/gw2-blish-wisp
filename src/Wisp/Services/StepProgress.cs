using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // Which of an achievement's steps the game confirms, and which the player can tick. A bit of -1: the wiki's step has no match
    // among the API's.
    public static class StepProgress
    {
        public static string GrayTooltip(bool achievementDone, int bit)
            => achievementDone ? "The achievement is done. The game doesn't say if this step was."
                : bit < 0 ? "Not done. Can't be ticked: no match in the game's list."
                : "Not done. Right-click to tick it, and Wisp skips it.";

        public static bool CanTick(bool achievementDone, int bit) => !achievementDone && bit >= 0;

        // The API lists the finished steps only while the achievement is open: of 215 finished ones in a real account, none had any.
        // Then every step is done if the achievement needs them all. Some need fewer, such as 4 of 5, and nothing says which.
        public static bool IsConfirmed(bool achievementDone, IReadOnlyCollection<int> finishedBits, int bit, int needed, int listed)
            => finishedBits?.Count > 0
                ? bit >= 0 && finishedBits.Contains(bit)
                : achievementDone && listed > 0 && needed >= listed;
    }
}
