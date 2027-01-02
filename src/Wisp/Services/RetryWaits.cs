using System;

namespace Wisp.Services
{
    // 1.1.0: how long to wait before asking the game's API again: 10 s, 30 s, then every minute after a failed request.
    public static class RetryWaits
    {
        // After a 404. Mostly there's no such thing, but the API also gives 404 for what exists, at times for hours (gw2-api/issues#141).
        public static readonly TimeSpan NotFound = TimeSpan.FromMinutes(5);

        public static TimeSpan After(int failures) => TimeSpan.FromSeconds(failures <= 1 ? 10 : failures == 2 ? 30 : 60);
    }
}
