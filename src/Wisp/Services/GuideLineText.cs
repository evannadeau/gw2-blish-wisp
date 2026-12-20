// Pure text and layout decisions for the Target List's guide line and heading (0.12.13). No Blish or MonoGame types, so
// the test project compiles this file directly. The caller measures text with the font it is drawn in.
using System;

namespace Wisp.Services
{
    // How a tracked row shows its nearest objective.
    public enum RowLineMode
    {
        // Nothing to say below or beside the name: one line, no second line.
        OneLine,

        // The objective only repeats the achievement name: its arrow and distance sit on the name's own line.
        Inline,

        // The objective has its own name: a second line (arrow, objective name, distance).
        TwoLine,
    }

    public static class GuideLineText
    {
        public const string PinnedText = "pinned";
        public const string Separator = " · ";

        // True when the objective adds nothing to the achievement's name: it has no name of its own, or the same one
        // (trimmed, ignoring case).
        public static bool NameRepeats(string objectiveName, string achievementName)
        {
            var objective = (objectiveName ?? string.Empty).Trim();

            if (objective.Length == 0)
            {
                return true;
            }

            return string.Equals(objective, (achievementName ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);
        }

        public static RowLineMode Decide(bool nameRepeats, bool arrowShown, bool distanceShown)
            => !nameRepeats ? RowLineMode.TwoLine
            : (arrowShown || distanceShown) ? RowLineMode.Inline
            : RowLineMode.OneLine;

        // The distance as shown, or null when "Show distance" is off.
        public static string DistanceOrNull(bool showDistance, string distanceText)
            => showDistance && !string.IsNullOrWhiteSpace(distanceText) ? distanceText : null;

        // " · 12 m", or nothing when there is no distance to show.
        public static string DistanceSuffix(string distance)
            => string.IsNullOrEmpty(distance) ? string.Empty : Separator + distance;

        // Whether the inline block (arrow and distance) fits after the name's text without trimming the name:
        // the name's text, a gap, the block, all within the room left of the right-hand columns.
        public static bool InlineFits(int nameTextWidth, int blockWidth, int roomWidth, int gap = 8)
            => nameTextWidth + gap + blockWidth <= roomWidth;

        // The line under the name when the objective has its own name: "Objective · 12 m" (the name is trimmed by the
        // caller to the room left after this suffix).
        public static string SecondLineSuffix(string distance) => DistanceSuffix(distance);

        // What the guide heading calls the target: the objective's name, or the achievement's when the objective only
        // repeats it.
        public static string HeadingName(string objectiveName, string achievementName)
            => NameRepeats(objectiveName, achievementName) ? (achievementName ?? string.Empty).Trim() : objectiveName.Trim();

        // What follows the heading's name (never trimmed): " (pinned)" when a row icon chose it, then " · 12 m".
        public static string HeadingSuffix(bool pinned, string distance)
            => (pinned ? " (" + PinnedText + ")" : string.Empty) + DistanceSuffix(distance);

        // The heading's tooltip.
        public static string HeadingTooltip(string headingName, string achievementName, bool pinned)
        {
            var text = "Guiding to: " + headingName;
            if (!NameRepeats(headingName, achievementName))
            {
                text += " (" + (achievementName ?? string.Empty).Trim() + ")";
            }

            return pinned ? text + ". Chosen with a row's wisp icon; click it again to go back to the nearest." : text + ". The nearest objective across your targets.";
        }
    }
}
