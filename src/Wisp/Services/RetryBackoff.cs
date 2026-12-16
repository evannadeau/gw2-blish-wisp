using System;
using System.Collections.Generic;

namespace Wisp.Services
{
    // 0.7.1: holds off asking again for something that just failed: 30 s, doubling to 10 min.
    public sealed class RetryBackoff
    {
        private static readonly TimeSpan First = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan Longest = TimeSpan.FromMinutes(10);

        private readonly object sync = new object();
        private readonly Dictionary<int, (DateTime Until, TimeSpan Wait)> failed = new Dictionary<int, (DateTime, TimeSpan)>();

        public bool Blocked(int id, DateTime nowUtc)
        {
            lock (this.sync)
            {
                return this.failed.TryGetValue(id, out var entry) && nowUtc < entry.Until;
            }
        }

        public void Failed(IEnumerable<int> ids, DateTime nowUtc)
        {
            lock (this.sync)
            {
                foreach (var id in ids)
                {
                    var wait = this.failed.TryGetValue(id, out var entry) ? TimeSpan.FromTicks(Math.Min(entry.Wait.Ticks * 2, Longest.Ticks)) : First;
                    this.failed[id] = (nowUtc + wait, wait);
                }
            }
        }

        public void Succeeded(IEnumerable<int> ids)
        {
            lock (this.sync)
            {
                foreach (var id in ids)
                {
                    this.failed.Remove(id);
                }
            }
        }
    }
}
