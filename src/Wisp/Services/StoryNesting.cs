using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // 0.7.1: one row of a nested achievement list. A parent carries its children, split like the list it
    // sits in; a plain achievement has none.
    public sealed class NestedAchievement
    {
        public int Id { get; set; }

        public IReadOnlyList<NestedAchievement> Open { get; set; } = Array.Empty<NestedAchievement>();

        public IReadOnlyList<NestedAchievement> Done { get; set; } = Array.Empty<NestedAchievement>();

        public bool IsParent => this.Open.Count + this.Done.Count > 0;
    }

    // 0.7.1: parents and children in the Story tab's achievement lists. Free of Blish types so it can be
    // exercised outside Blish. childIdsOf returns null for an achievement that isn't a parent.
    public static class StoryNesting
    {
        // A listed achievement that sits under another listed one isn't repeated beside it. A child of two
        // parents shows under both. A parent's children show whether or not the list names them.
        public static (IReadOnlyList<NestedAchievement> Open, IReadOnlyList<NestedAchievement> Done) Layout(
            IEnumerable<int> ids, Func<int, IReadOnlyList<int>> childIdsOf, Func<int, bool> isDone, Func<int, double> share)
        {
            var listed = ids.Distinct().ToList();
            var below = listed.ToDictionary(id => id, id => Descendants(id, childIdsOf));
            var claimed = new HashSet<int>(listed.SelectMany(id => below[id]));
            var covered = new HashSet<int>(listed.Where(id => !claimed.Contains(id)).SelectMany(id => below[id].Concat(new[] { id })));

            // Parents that name each other are all claimed: the first one listed heads them.
            var roots = new HashSet<int>(listed.Where(id => !claimed.Contains(id)));
            foreach (var id in listed)
            {
                if (!covered.Contains(id))
                {
                    roots.Add(id);
                    covered.Add(id);
                    covered.UnionWith(below[id]);
                }
            }

            return Level(listed.Where(roots.Contains), new HashSet<int>(), childIdsOf, isDone, share);
        }

        // What "Track unfinished" should add: a parent stands for its unfinished achievements, not itself,
        // and a finished parent for none.
        public static IEnumerable<int> TrackIds(IEnumerable<int> ids, Func<int, IReadOnlyList<int>> childIdsOf, Func<int, bool> isDone)
        {
            var seen = new HashSet<int>();
            return ids.SelectMany(id => Leaves(id, childIdsOf, isDone, seen)).Distinct().ToList();
        }

        // The children in the order the rows are sorted; with no key, as listed.
        public static Func<int, IReadOnlyList<int>> Sorted(Func<int, IReadOnlyList<int>> childIdsOf, Func<int, double> key)
            => key is null ? childIdsOf : id => childIdsOf(id)?.OrderByDescending(key).ToList();

        private static (IReadOnlyList<NestedAchievement> Open, IReadOnlyList<NestedAchievement> Done) Level(
            IEnumerable<int> ids, HashSet<int> above, Func<int, IReadOnlyList<int>> childIdsOf, Func<int, bool> isDone, Func<int, double> share)
        {
            var (open, done) = StoryOrdering.Arrange(ids, isDone, share);

            NestedAchievement Build(int id)
            {
                var node = new NestedAchievement { Id = id };
                above.Add(id);
                var children = childIdsOf(id)?.Where(child => !above.Contains(child)).ToList();
                if (children != null)
                {
                    (node.Open, node.Done) = Level(children, above, childIdsOf, isDone, share);
                }

                above.Remove(id);
                return node;
            }

            return (open.Select(Build).ToList(), done.Select(Build).ToList());
        }

        private static IReadOnlyList<int> Descendants(int id, Func<int, IReadOnlyList<int>> childIdsOf)
        {
            var seen = new HashSet<int> { id };
            var result = new List<int>();
            var pending = new Queue<int>(childIdsOf(id) ?? Array.Empty<int>());
            while (pending.Count > 0)
            {
                var next = pending.Dequeue();
                if (!seen.Add(next))
                {
                    continue;
                }

                result.Add(next);
                foreach (var child in childIdsOf(next) ?? Array.Empty<int>())
                {
                    pending.Enqueue(child);
                }
            }

            return result;
        }

        private static IEnumerable<int> Leaves(int id, Func<int, IReadOnlyList<int>> childIdsOf, Func<int, bool> isDone, HashSet<int> seen)
        {
            if (!seen.Add(id))
            {
                yield break;
            }

            var children = childIdsOf(id);
            if (children is null)
            {
                if (!isDone(id))
                {
                    yield return id;
                }

                yield break;
            }

            if (isDone(id))
            {
                yield break;
            }

            foreach (var child in children)
            {
                foreach (var leaf in Leaves(child, childIdsOf, isDone, seen))
                {
                    yield return leaf;
                }
            }
        }
    }
}
