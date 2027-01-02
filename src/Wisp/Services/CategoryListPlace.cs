// 1.1.0: where the category list on All achievements is scrolled to after it was made again for the badge filter. Pure, so the tests
// compile it.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    public static class CategoryListPlace
    {
        // A line per group, and under an open one a line per category.
        public static List<(Guid Group, int? Category)> Lines(IEnumerable<(Guid Group, IEnumerable<int> Categories)> groups, Func<Guid, bool> isOpen)
            => groups
                .SelectMany(g => new[] { (g.Group, (int?)null) }.Concat(isOpen(g.Group) ? g.Categories.Select(c => (g.Group, (int?)c)) : Enumerable.Empty<(Guid, int?)>()))
                .ToList();

        // Keeps the first line in view that's still there where it is. A list that's at the top stays at the top.
        public static int Offset<T>(IReadOnlyList<T> before, IReadOnlyList<T> after, int offset, int lineHeight)
        {
            if (offset <= 0)
            {
                return 0;
            }

            var places = Enumerable.Range(0, after.Count).ToDictionary(i => after[i], i => i);

            for (var i = offset / lineHeight; i < before.Count; i++)
            {
                if (places.TryGetValue(before[i], out var now))
                {
                    return Math.Max(0, offset + ((now - i) * lineHeight));
                }
            }

            return offset;
        }
    }
}
