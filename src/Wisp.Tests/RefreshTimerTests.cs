using System.Collections.Generic;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class RefreshTimerTests
    {
        private readonly RefreshTimer timer = new RefreshTimer();
        private readonly List<string> lines = new List<string>();

        private void Run(double from, double to, double milliseconds, int items = 15, int folded = 0, double step = 2)
        {
            for (var now = from; now <= to; now += step)
            {
                if (this.timer.Add(now, milliseconds, items, folded) is string line)
                {
                    this.lines.Add(line);
                }
            }
        }

        [Fact]
        public void OneLineAMinute()
        {
            this.Run(100, 158, 1);
            Assert.Empty(this.lines);
            Assert.Equal("Target List refresh: 15 items (0 folded), average 1.10 ms, longest 4.00 ms, 31 refreshes", this.timer.Add(160, 4, 15, 0));
            this.Run(162, 220, 1);
            Assert.Single(this.lines);
        }

        [Fact]
        public void AnotherNumberOfItemsStartsOver()
        {
            this.Run(0, 50, 90);
            this.Run(52, 110, 1, 50, 10);
            Assert.Empty(this.lines);
            this.Run(112, 112, 1, 50, 10);
            Assert.Equal("Target List refresh: 50 items (10 folded), average 1.00 ms, longest 1.00 ms, 31 refreshes", Assert.Single(this.lines));
        }

        [Fact]
        public void TheTimeItWasClosedDoesntCount()
        {
            this.Run(0, 50, 90);
            this.Run(200, 258, 1);
            Assert.Empty(this.lines);
            this.Run(260, 260, 1);
            Assert.Contains("longest 1.00 ms", Assert.Single(this.lines));
        }
    }
}
