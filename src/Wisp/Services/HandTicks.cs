using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // 1.1.0: a step ticked by hand loses its tick once the game's API has the step too. Accounts share their ticks, so once there can be
    // more than one (ProgressOwner.Careful) only a step that is new since this account's answer before counts: one it did long ago says nothing
    // about the tick. Blish-free, so the test project links it.
    public static class HandTicks
    {
        // before: this account's progress as it was shown until now; null when there was none. True when a tick went.
        public static bool Drop(
            IDictionary<int, List<int>> ticks,
            IEnumerable<(int Id, bool Done, IReadOnlyCollection<int> Bits)> answer,
            IReadOnlyDictionary<int, (bool Done, IReadOnlyCollection<int> Bits)> before,
            bool careful)
        {
            if (before is null && careful)
            {
                return false;
            }

            var dropped = false;

            foreach (var item in answer)
            {
                if (!ticks.TryGetValue(item.Id, out var bits))
                {
                    continue;
                }

                (bool Done, IReadOnlyCollection<int> Bits) had = default;

                if (careful)
                {
                    _ = before.TryGetValue(item.Id, out had);
                }

                if (item.Done)
                {
                    dropped |= !had.Done && ticks.Remove(item.Id);
                }
                else if (item.Bits != null)
                {
                    dropped |= bits.RemoveAll(bit => item.Bits.Contains(bit) && !(had.Bits?.Contains(bit) ?? false)) > 0;
                }
            }

            return dropped;
        }
    }
}
