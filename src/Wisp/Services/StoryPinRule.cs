// 0.12.23: when a refresh clears the Story tab's "I'm here" pin. A new quest means the character moved on, so the pin
// gives way to the detected move. Plain types only, so the test project can check it without Blish or Gw2Sharp.
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    public static class StoryPinRule
    {
        // True when there is a pin and this refresh found quest ids that weren't on the last one and that move the
        // auto guess to a story the tab shows (newQuestMovesStory: StoryProgressCalculator.DetectMove found a move).
        // The first refresh for a character (no previous ids) finds nothing new, so the pin stays. Which story the
        // move points at doesn't matter, the pinned one included: the pin just goes.
        public static bool NewQuestClearsPin(int? pinnedStoryId, IReadOnlyCollection<int> previousIds, IEnumerable<int> currentIds, bool newQuestMovesStory)
        {
            if (!pinnedStoryId.HasValue || previousIds is null || previousIds.Count == 0 || currentIds is null || !newQuestMovesStory)
            {
                return false;
            }

            var previous = new HashSet<int>(previousIds);
            return currentIds.Any(id => !previous.Contains(id));
        }

        // The detected move's reason with a note that it cleared the pin; shown on the Story tab's status line.
        public static string ClearedReason(string moveReason)
        {
            return string.IsNullOrEmpty(moveReason)
                ? "Pin cleared by a new quest."
                : moveReason + " Pin cleared by this new quest.";
        }
    }
}
