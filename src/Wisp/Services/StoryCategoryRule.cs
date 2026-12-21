using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Models;

namespace Wisp.Services
{
    // 0.13.0 (docs/NO-SPOILERS-DESIGN.md, "What counts as a story category"): which Pathing categories Hide story items
    // turns off. Pure, so the test project links it.
    //
    // A. Story folder: the last namespace segment is "story" or ends in "_story", or the display name is exactly "Story"
    //    or "Story Achievements". Anchored, because a plain substring catches "A History Most Violent".
    // B. Story achievement: the category's own achievement id is in the API's Story Journal group
    //    (story_journal_achievements.json). Living World map achievements count: the game files them under the episode.
    // Excluded: a display name containing "Insight" (mastery insights sit in the same API categories), with everything
    // under it (the insight markers themselves). The topmost match takes its whole subtree, except an excluded category
    // inside it and the folders between that category and the match (#103): Pathing hides a category when any ancestor
    // is off, so those folders stay on and their other children are turned off one by one.
    public static class StoryCategoryRule
    {
        public static bool IsStoryFolder(string categoryNamespace, string displayName)
        {
            var name = (displayName ?? string.Empty).Trim();
            if (string.Equals(name, "Story", StringComparison.OrdinalIgnoreCase) || string.Equals(name, "Story Achievements", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (string.IsNullOrEmpty(categoryNamespace))
            {
                return false;
            }

            var last = categoryNamespace.Substring(categoryNamespace.LastIndexOf('.') + 1);
            return string.Equals(last, "story", StringComparison.OrdinalIgnoreCase) || last.EndsWith("_story", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsExcluded(string displayName)
            => (displayName ?? string.Empty).IndexOf("Insight", StringComparison.OrdinalIgnoreCase) >= 0;

        // journalIds null = the Story Journal list isn't available: folders only.
        public static bool Matches(PathingCategoryInfo category, ICollection<int> journalIds)
        {
            if (category is null || IsExcluded(category.DisplayName))
            {
                return false;
            }

            return IsStoryFolder(category.Namespace, category.DisplayName)
                || (journalIds != null && category.AchievementId != PathingCategoryInfo.NoAchievement && journalIds.Contains(category.AchievementId));
        }

        // categories in tree order (a parent before its children, as Pathing's tree is walked). Returns every topmost
        // match and everything under it, in that order.
        public static List<PathingCategoryInfo> Scope(IReadOnlyList<PathingCategoryInfo> categories, ICollection<int> journalIds)
        {
            var inScope = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var keepOn = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var candidates = new List<PathingCategoryInfo>();

            foreach (var category in categories ?? Array.Empty<PathingCategoryInfo>())
            {
                if (string.IsNullOrEmpty(category?.Namespace))
                {
                    continue;
                }

                var ancestors = Ancestors(category.Namespace).ToList();
                if (ancestors.Any(excluded.Contains))
                {
                    _ = excluded.Add(category.Namespace);
                    continue;
                }

                if (ancestors.Any(inScope.Contains))
                {
                    if (IsExcluded(category.DisplayName))
                    {
                        _ = excluded.Add(category.Namespace);
                        keepOn.UnionWith(ancestors);
                        continue;
                    }

                    _ = inScope.Add(category.Namespace);
                    candidates.Add(category);
                }
                else if (Matches(category, journalIds))
                {
                    _ = inScope.Add(category.Namespace);
                    candidates.Add(category);
                }
            }

            return keepOn.Count == 0 ? candidates : candidates.Where(c => !keepOn.Contains(c.Namespace)).ToList();
        }

        // "a.b.c" -> "a.b", "a".
        private static IEnumerable<string> Ancestors(string ns)
        {
            for (var dot = ns.LastIndexOf('.'); dot > 0; dot = ns.LastIndexOf('.', dot - 1))
            {
                yield return ns.Substring(0, dot);
            }
        }
    }
}
