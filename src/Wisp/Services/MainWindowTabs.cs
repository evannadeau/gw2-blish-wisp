// 0.12.19: the Wisp window's tab names and the tooltip each shows on hover in the sidebar. Blish 1.0.0's Tab has no tooltip
// of its own: TabbedWindow2 shows the hovered tab's Name as the window's tooltip, and uses Name for nothing else, so
// AchievementOverviewWindow passes Tooltip(name) as each Tab's Name.
using System.Collections.Generic;

namespace Wisp.Services
{
    public static class MainWindowTabs
    {
        public const string Story = "Story";
        public const string Here = "Here";
        public const string ClosestToDone = "Closest to done";
        public const string AllAchievements = "All achievements";
        public const string Settings = "Settings";
        public const string Support = "Support";

        // In sidebar order.
        public static readonly IReadOnlyList<string> Names = new[] { Story, Here, ClosestToDone, AllAchievements, Settings, Support };

        private static readonly IReadOnlyDictionary<string, string> Descriptions = new Dictionary<string, string>
        {
            [Story] = "Your current character's story seasons and quests, with the achievements tied to each.",
            [Here] = "Achievements you can work on in the map you're on now.",
            [ClosestToDone] = "The achievements you're closest to finishing, wherever they are.",
            [AllAchievements] = "Every achievement by category, with a search box.",
            [Settings] = "Wisp's settings, grouped by the window or feature they change.",
            [Support] = "Report a problem with Wisp.",
        };

        public static string Description(string name)
            => name != null && Descriptions.TryGetValue(name, out var text) ? text : null;

        // The tab name on the first line, the sentence on the second. Unknown names pass through unchanged.
        public static string Tooltip(string name)
        {
            var description = Description(name);
            return description is null ? name : name + "\n" + description;
        }
    }
}
