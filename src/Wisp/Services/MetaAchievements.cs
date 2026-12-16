using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // 0.7.0: a parent achievement's steps are the names of other achievements ("Alliance Breaker"). Free of
    // Blish types so it can be exercised outside Blish.
    public static class MetaAchievements
    {
        // Case, surrounding space, a trailing full stop and a leading "the" don't matter.
        public static string Normalize(string name)
        {
            var text = string.Join(" ", (name ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.').ToLowerInvariant();
            return text.StartsWith("the ", StringComparison.Ordinal) ? text.Substring(4) : text;
        }

        public static IReadOnlyDictionary<string, List<int>> IndexNames(IEnumerable<(int Id, string Name)> achievements)
            => achievements.GroupBy(a => Normalize(a.Name), a => a.Id).ToDictionary(g => g.Key, g => g.ToList());

        // The child achievement id for each row (-1 where none), or null when this isn't a parent. To keep
        // false positives out: at least two rows must match, at most one in five may miss, and a row that
        // is an item (ItemId set) rules the whole list out, since items often share an achievement's name.
        public static int[] Match(int parentId, IReadOnlyList<(string Name, int ItemId)> rows, IReadOnlyDictionary<string, List<int>> idsByName, Func<int, int?> categoryOf)
        {
            var result = new int[rows.Count];
            var named = 0;
            var matched = 0;
            var category = categoryOf(parentId);

            for (var i = 0; i < rows.Count; i++)
            {
                result[i] = -1;
                var name = Normalize(rows[i].Name);

                if (name.Length == 0)
                {
                    continue;
                }

                if (rows[i].ItemId != 0)
                {
                    return null;
                }

                named++;

                if (!idsByName.TryGetValue(name, out var ids))
                {
                    continue;
                }

                var candidates = ids.Where(id => id != parentId).ToList();

                if (candidates.Count == 0)
                {
                    continue;
                }

                var sameCategory = candidates.Where(id => category != null && categoryOf(id) == category).ToList();
                // Failing that, a listed achievement beats one the game no longer categorises.
                result[i] = sameCategory.Count > 0 ? sameCategory[0]
                    : candidates.Where(id => categoryOf(id) != null).DefaultIfEmpty(candidates[0]).First();
                matched++;
            }

            return matched >= 2 && named - matched <= named / 5 ? result : null;
        }

        // The parent's own count can lag behind its children, so whichever is further along wins.
        public static int Remaining(int max, int current, int doneRows)
            => Math.Max(0, max - Math.Max(current, doneRows));

        public static string Describe(int remaining)
            => remaining == 1 ? "Complete 1 more achievement" : $"Complete {remaining} more achievements";
    }
}
