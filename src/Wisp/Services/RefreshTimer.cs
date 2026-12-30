using System;
using System.Globalization;

namespace Wisp.Services
{
    // 0.24.0 (docs/PROFILES-PAGE-DESIGN.md): how long a refresh of the Target List takes. One line at most once a minute, for one
    // number of items; when that changes, what was measured before it is dropped. Every refresh does the whole list in one frame, so
    // the time is both what that frame paid and what a full pass costs. Blish-free, so the test project links it.
    public class RefreshTimer
    {
        private const double PeriodSeconds = 60;

        // The list refreshes at least every 2 seconds while it's open. Longer than this and it was closed in between.
        private const double GapSeconds = 5;

        private int items = -1;
        private int folded;
        private int refreshes;
        private double total;
        private double longest;
        private double started;
        private double last;

        // now: any clock in seconds that only goes up. Null when there's nothing to log yet.
        public string Add(double now, double milliseconds, int items, int folded)
        {
            if (items != this.items || folded != this.folded || now - this.last > GapSeconds)
            {
                this.items = items;
                this.folded = folded;
                this.Restart(now);
            }

            this.last = now;
            this.refreshes++;
            this.total += milliseconds;
            this.longest = Math.Max(this.longest, milliseconds);

            if (now - this.started < PeriodSeconds)
            {
                return null;
            }

            var line = string.Format(
                CultureInfo.InvariantCulture,
                "Target List refresh: {0} items ({1} folded), average {2:0.00} ms, longest {3:0.00} ms, {4} refreshes",
                items,
                folded,
                this.total / this.refreshes,
                this.longest,
                this.refreshes);
            this.Restart(now);
            return line;
        }

        private void Restart(double now)
        {
            this.refreshes = 0;
            this.total = 0;
            this.longest = 0;
            this.started = now;
        }
    }
}
