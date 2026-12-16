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
    }
}
