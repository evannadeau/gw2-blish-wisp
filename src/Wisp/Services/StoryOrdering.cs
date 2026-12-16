using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // 0.6.0: how a story's achievements are laid out. Free of Blish types so it can be exercised outside Blish.
    public static class StoryOrdering
    {
        // Done ones are split off, keeping the default order. With a progress share (closest to done),
        // the open ones go highest share first; ties, the untouched included, keep the default order.
        public static (IReadOnlyList<int> Open, IReadOnlyList<int> Done) Arrange(IEnumerable<int> ids, Func<int, bool> isDone, Func<int, double> share)
        {
            var distinct = ids.Distinct().ToList();
            var done = distinct.Where(isDone).ToList();
            var open = distinct.Except(done);
            if (share != null)
            {
                open = open.OrderByDescending(share);
            }

            return (open.ToList(), done);
        }

        // 0.7.1: where each achievement, and everything under the listed ones, comes in story order: the
        // earliest quest it matches, then its place in its parent's wiki list, then the order listed. No
        // quest comes after any quest, and no parent's list after that. A parent takes its earliest child's
        // place. Lower is earlier.
        public static IReadOnlyDictionary<int, int> StoryRanks(IEnumerable<int> ids, Func<int, IReadOnlyList<int>> childIdsOf, Func<int, int?> questIndexOf)
        {
            var all = ids.Distinct().ToList();
            var seen = new HashSet<int>(all);
            var wikiPlace = new Dictionary<int, int>();
            for (var i = 0; i < all.Count; i++)
            {
                var children = childIdsOf(all[i]);
                for (var row = 0; row < (children?.Count ?? 0); row++)
                {
                    if (!wikiPlace.ContainsKey(children[row]))
                    {
                        wikiPlace[children[row]] = row;
                    }

                    if (seen.Add(children[row]))
                    {
                        all.Add(children[row]);
                    }
                }
            }

            (int Quest, int Wiki) Key(int id, HashSet<int> above)
            {
                above.Add(id);
                var children = childIdsOf(id)?.Where(child => !above.Contains(child)).ToList();
                var key = children?.Count > 0
                    ? children.Select(child => Key(child, above)).Min()
                    : (questIndexOf(id) ?? int.MaxValue, wikiPlace.TryGetValue(id, out var place) ? place : int.MaxValue);
                above.Remove(id);
                return key;
            }

            return all.OrderBy(id => Key(id, new HashSet<int>()))
                .Select((id, rank) => (id, rank))
                .ToDictionary(x => x.id, x => x.rank);
        }
    }
}
