// Pure text and layout decisions for the Target List's guide line and heading (0.12.13). No Blish or MonoGame types, so
// the test project compiles this file directly. The caller measures text with the font it is drawn in.
using System;

namespace Wisp.Services
{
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

        // The distance as shown, or null when "Show distance" is off.
        public static string DistanceOrNull(bool showDistance, string distanceText)
            => showDistance && !string.IsNullOrWhiteSpace(distanceText) ? distanceText : null;

        // " · 12 m", or nothing when there is no distance to show.
        public static string DistanceSuffix(string distance)
            => string.IsNullOrEmpty(distance) ? string.Empty : Separator + distance;

        // Two-lines layout, line 2: the objective's own name (null when it only repeats the achievement's: only the
        // distance then shows), trimmed by the caller to the room left after the suffix.
        public static string SecondLineName(string objectiveName, string achievementName)
            => NameRepeats(objectiveName, achievementName) ? null : objectiveName.Trim();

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

            text += pinned ? ". Chosen with a row's wisp icon; click that again to go back to the nearest." : ". The nearest objective across your targets.";
            return text + "\nClick to open it in the Inspector.";
        }
    }
}
