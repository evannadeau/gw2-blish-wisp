using System;

namespace Wisp.Services
{
    // 1.1.0: how long to wait before asking the game's API again: 10 s, 30 s, then every minute.
    public static class RetryWaits
    {
        public static TimeSpan After(int failures) => TimeSpan.FromSeconds(failures <= 1 ? 10 : failures == 2 ? 30 : 60);
    }
}
