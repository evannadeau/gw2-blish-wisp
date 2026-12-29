using System.Collections.Generic;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class CompletionTests
    {
        [Theory]
        [InlineData(true, true, true, true, AfterCompletion.Keep)] // a weekly in All characters
        [InlineData(true, true, true, false, AfterCompletion.Untrack)]
        [InlineData(true, true, true, null, AfterCompletion.AskTheApi)]
        [InlineData(true, true, false, true, AfterCompletion.Untrack)] // on one character: as before
        [InlineData(true, true, false, null, AfterCompletion.Untrack)]
        [InlineData(false, true, true, false, AfterCompletion.Keep)]
        [InlineData(true, false, true, false, AfterCompletion.Keep)]
        public void OnlyADailyOrWeeklyForAllStays(bool untrackWhenCompleted, bool tracked, bool forAll, bool? resets, AfterCompletion expected)
            => Assert.Equal(expected, CompletionRule.Decide(untrackWhenCompleted, tracked, forAll, resets));

        [Fact]
        public void AWeeklyIsReportedAgainAfterItsReset_InOneSession()
        {
            var latch = new CompletionLatch();
            var finished = new HashSet<int>();
            var tracked = new[] { 1, 2 };
            (IReadOnlyList<int> Done, IReadOnlyList<int> StartedAgain) Sweep() => latch.Sweep(tracked, finished.Contains, id => id == 1);

            Assert.Empty(Sweep().Done);
            finished.UnionWith(tracked);
            Assert.Equal(tracked, Sweep().Done);
            Assert.Empty(Sweep().Done);

            // The reset. 2 doesn't reset, so it reading as unfinished is a hiccup.
            finished.Clear();
            Assert.Equal(new[] { 1 }, Sweep().StartedAgain);
            Assert.Empty(Sweep().StartedAgain);
            finished.UnionWith(tracked);
            Assert.Equal(new[] { 1 }, Sweep().Done);
        }

        [Fact]
        public void OneReportedAtTheStartIsntReportedTwice()
        {
            var latch = new CompletionLatch();
            latch.Reported(1);
            Assert.Empty(latch.Sweep(new[] { 1 }, _ => true, _ => true).Done);
            Assert.Equal(new[] { 1 }, latch.Sweep(new[] { 1 }, _ => false, _ => true).StartedAgain);
        }
    }
}
