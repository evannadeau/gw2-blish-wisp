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

        // The child achievement id for each row (-1 where none), or null when this isn't a parent. A row's
        // own wiki link ("...#achievement461") names its child exactly and wins over the name. Without one, a
        // name shared by several achievements counts only if exactly one sits in the parent's category:
        // no child is better than the wrong one. To keep false positives out: at least two rows must match,
        // at most one in five may miss, and a row that is an item (ItemId set) rules the whole list out.
        public static int[] Match(int parentId, IReadOnlyList<(string Name, int ItemId, string Link)> rows, IReadOnlyDictionary<string, List<int>> idsByName, Func<int, bool> exists, Func<int, int?> categoryOf)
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
                var linked = LinkedId(rows[i].Link);

                if (linked != parentId && exists(linked))
                {
                    result[i] = linked;
                }
                else if (idsByName.TryGetValue(name, out var ids))
                {
                    var candidates = ids.Where(id => id != parentId).ToList();

                    if (candidates.Count > 1)
                    {
                        candidates = candidates.Where(id => category != null && categoryOf(id) == category).ToList();
                    }

                    result[i] = candidates.Count == 1 ? candidates[0] : -1;
                }

                matched += result[i] >= 0 ? 1 : 0;
            }

            return matched >= 2 && named - matched <= named / 5 ? result : null;
        }

        private static int LinkedId(string link)
        {
            const string Anchor = "#achievement";
            var at = link?.IndexOf(Anchor, StringComparison.Ordinal) ?? -1;
            return at >= 0 && int.TryParse(link.Substring(at + Anchor.Length), out var id) ? id : -1;
        }

        // The parent's own count can lag behind its children, so whichever is further along wins.
        public static int Remaining(int max, int current, int doneRows)
            => Math.Max(0, max - Math.Max(current, doneRows));

        public static string Describe(int remaining)
            => remaining == 1 ? "Complete 1 more achievement" : $"Complete {remaining} more achievements";
    }
}
