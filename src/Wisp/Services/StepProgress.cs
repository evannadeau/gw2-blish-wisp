using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // Which of an achievement's steps the game confirms, and what the player can do with one. A bit of -1: the wiki's step has no match
    // among the API's.
    public static class StepProgress
    {
        // What a right-click on a step does. 0.33.2: also on a finished one, to stop the guiding to its trail.
        public enum Click
        {
            Nothing,
            Tick,
            TickAndDrop,

            // Brings back what was dropped for the step too.
            Untick,
            Drop,
        }

        public static string GrayTooltip(bool achievementDone, int bit)
            => achievementDone ? "The achievement is done. The game doesn't say if this step was."
                : bit < 0 ? "Not done. Can't be ticked: no match in the game's list."
                : "Not done. Right-click to tick it, and Wisp skips it.";

        // here: what the player is at, and a right-click would drop. dropped: something was dropped for this step before.
        public static string Tooltip(bool achievementDone, int bit, bool confirmed, bool ticked, RouteKind here, bool dropped)
        {
            var click = RightClick(achievementDone, bit, confirmed, ticked, here);

            return confirmed
                ? "Confirmed by the API" + (click == Click.Drop ? $". Right-click to stop guiding to {Thing(here)}."
                    : dropped ? ". Wisp no longer guides you to it."
                    : string.Empty)
                : ticked ? (dropped ? "Ticked by you, and Wisp no longer guides you to it. Right-click to undo both." : "Ticked by you. Wisp skips it. Right-click to undo.")
                : click == Click.TickAndDrop ? $"Not done. Right-click to tick it. Wisp then skips it and {Thing(here)}."
                : GrayTooltip(achievementDone, bit);
        }

        // What a right-click reaches. On a finished step nothing more where something was dropped for it already: what else is there can be
        // the way to an open step.
        public static RouteKind Reach(bool confirmed, RouteKind here, bool atDropped) => confirmed && atDropped ? RouteKind.None : here;

        // The same click in a selected step's tick box.
        public static string TickBoxTooltip(bool ticked, RouteKind here)
            => "Wisp skips ticked steps and leads to the next closest one."
                + (ticked || here == RouteKind.None ? string.Empty : $"\nTicking also stops the guiding to {Thing(here)}.");

        private static string Thing(RouteKind here) => here == RouteKind.Trail ? "the trail you're at" : "the pin you're at";

        public static Click RightClick(bool achievementDone, int bit, bool confirmed, bool ticked, RouteKind here)
            => !CanTick(achievementDone, bit) ? Click.Nothing
                : confirmed ? (here == RouteKind.None ? Click.Nothing : Click.Drop)
                : ticked ? Click.Untick
                : here == RouteKind.None ? Click.Tick
                : Click.TickAndDrop;

        // A finished step gets the ticked blue as a bar at the bottom once the player stopped the guiding to it.
        public static bool HasBar(bool confirmed, bool dropped) => confirmed && dropped;

        public static bool CanTick(bool achievementDone, int bit) => !achievementDone && bit >= 0;

        // The API lists the finished steps only while the achievement is open: of 215 finished ones in a real account, none had any.
        // Then every step is done if the achievement needs them all. Some need fewer, such as 4 of 5, and nothing says which.
        public static bool IsConfirmed(bool achievementDone, IReadOnlyCollection<int> finishedBits, int bit, int needed, int listed)
            => finishedBits?.Count > 0
                ? bit >= 0 && finishedBits.Contains(bit)
                : achievementDone && listed > 0 && needed >= listed;
    }
}
