using System.Collections.Generic;
using System.Linq;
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
            var latch = new CompletionLatch { TargetListLoaded = true };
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
            var latch = new CompletionLatch { TargetListLoaded = true };
            _ = latch.Look(true, new[] { 1 }, new[] { 1 }, _ => true, _ => true, heard: true);
            Assert.Empty(latch.Sweep(new[] { 1 }, _ => true, _ => true).Done);
            Assert.Equal(new[] { 1 }, latch.Sweep(new[] { 1 }, _ => false, _ => true).StartedAgain);
        }

        // 0.27.0: 1 was done last session, 2 is done in both, 3 was finished while Blish was off.
        [Fact]
        public void SavedProgressReportsNothingAndIsNoBaseline()
        {
            var latch = new CompletionLatch { TargetListLoaded = true };
            var tracked = new[] { 1, 2, 3 };
            var finished = new HashSet<int> { 1, 2 };
            (CompletionLook Look, IReadOnlyList<int> Done, IReadOnlyList<int> StartedAgain) Look(bool accountsOwn)
                => latch.Look(accountsOwn, finished, tracked, finished.Contains, _ => true, heard: true);

            // Twice: the second one is a manual tick while the saved progress is still shown.
            foreach (var look in new[] { Look(false), Look(false) })
            {
                Assert.Equal(CompletionLook.None, look.Look);
                Assert.Empty(look.Done);
                Assert.Empty(look.StartedAgain);
            }

            // The account's own is the first look. 1 has been reset meanwhile: not reported as done, nor as started again.
            finished.Clear();
            finished.UnionWith(new[] { 2, 3, 99 });
            var first = Look(true);
            Assert.Equal(CompletionLook.First, first.Look);
            Assert.Equal(new[] { 2, 3 }, first.Done.OrderBy(id => id));
            Assert.Empty(first.StartedAgain);

            var later = Look(true);
            Assert.Equal(CompletionLook.Later, later.Look);
            Assert.Empty(later.Done);
        }

        [Fact]
        public void WhatNobodyHeardIsReportedAgain()
        {
            var latch = new CompletionLatch { TargetListLoaded = true };
            Assert.Equal(new[] { 1 }, latch.Look(true, new[] { 1 }, new[] { 1 }, _ => true, _ => false, heard: false).Done);
            Assert.Equal(new[] { 1 }, latch.Look(true, new[] { 1 }, new[] { 1 }, _ => true, _ => false, heard: true).Done);
            Assert.Empty(latch.Look(true, new[] { 1 }, new[] { 1 }, _ => true, _ => false, heard: true).Done);
        }
    }
}
