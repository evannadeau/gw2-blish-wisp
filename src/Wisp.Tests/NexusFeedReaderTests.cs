using System;
using Wisp.Guide;
using Xunit;
using static Wisp.Tests.NexusFeedTests;

namespace Wisp.Tests
{
    public class NexusFeedReaderTests
    {
        private const long Freq = 10_000_000;
        private const long Now = 5_000_000_000;

        private static NexusFeedStatus Poll(NexusFeedReader r, double seconds, long ts = Now, uint pid = 1234)
            => r.Poll(seconds, ts, Freq, pid, out _);

        [Fact]
        public void NotFound_RetriesAtMostEveryTwoSeconds()
        {
            var opens = 0;
            using (var r = new NexusFeedReader(() => { opens++; return null; }))
            {
                Assert.Equal(NexusFeedStatus.NotFound, Poll(r, 0));
                Assert.Equal(NexusFeedStatus.NotFound, Poll(r, 1.9));
                Assert.Equal(1, opens);
                Assert.Equal(NexusFeedStatus.NotFound, Poll(r, 2.0));
                Assert.Equal(2, opens);
            }
        }

        [Fact]
        public void TimestampOverload_MeasuresTheRetryGapOnTheSameClock()
        {
            var opens = 0;
            using (var r = new NexusFeedReader(() => { opens++; return null; }))
            {
                r.Poll(Now, Freq, 1234, out _);
                r.Poll(Now + (Freq * 19 / 10), Freq, 1234, out _); // 1.9 s later
                Assert.Equal(1, opens);
                r.Poll(Now + (Freq * 2), Freq, 1234, out _);
                Assert.Equal(2, opens);
            }
        }

        [Fact]
        public void AnOpenThatThrows_IsNotFound()
        {
            using (var r = new NexusFeedReader(() => throw new UnauthorizedAccessException()))
            {
                Assert.Equal(NexusFeedStatus.NotFound, Poll(r, 0));
                Assert.Equal(NexusFeedStatus.NotFound, r.LastStatus);
            }
        }

        [Fact]
        public void Fresh_GivesTheSnapshot_AndKeepsTheViewOpen()
        {
            var opens = 0;
            using (var r = new NexusFeedReader(() => { opens++; return new FakeView(Buffer()); }))
            {
                Assert.Equal(NexusFeedStatus.Fresh, r.Poll(0, Now, Freq, 1234, out var s));
                Assert.Equal(99ul, s.FrameCount);
                Assert.Equal(NexusFeedStatus.Fresh, Poll(r, 0.1));
                Assert.Equal(1, opens);
                Assert.Equal(NexusFeedStatus.Fresh, r.LastStatus);
            }
        }

        [Fact]
        public void WrongVersion_AndStaleCases()
        {
            using (var r = new NexusFeedReader(() => new FakeView(Buffer(version: 2))))
            {
                Assert.Equal(NexusFeedStatus.WrongVersion, Poll(r, 0));
            }

            using (var r = new NexusFeedReader(() => new FakeView(Buffer(gameBuild: 0))))
            {
                Assert.Equal(NexusFeedStatus.Stale, Poll(r, 0));
            }

            using (var r = new NexusFeedReader(() => new FakeView(Buffer(charX: float.NaN))))
            {
                Assert.Equal(NexusFeedStatus.Stale, Poll(r, 0));
            }

            using (var r = new NexusFeedReader(() => new FakeView(Buffer())))
            {
                Assert.Equal(NexusFeedStatus.Stale, Poll(r, 0, ts: Now + Freq)); // a second old
                Assert.Equal(NexusFeedStatus.Stale, Poll(r, 0, pid: 42)); // another GW2
            }

            using (var r = new NexusFeedReader(() => new FakeView(Buffer(sequence: 7)) { AlwaysSequence = 7 }))
            {
                Assert.Equal(NexusFeedStatus.Stale, Poll(r, 0)); // mid-write every try: this frame is missing
            }
        }

        [Fact]
        public void AViewThatFails_IsDroppedAndReopenedLater()
        {
            FakeView last = null;
            var opens = 0;
            using (var r = new NexusFeedReader(() => { opens++; last = new FakeView(Buffer()); return last; }))
            {
                Assert.Equal(NexusFeedStatus.Fresh, Poll(r, 0));
                last.Throw = true;
                var broken = last;
                Assert.Equal(NexusFeedStatus.NotFound, Poll(r, 0.5));
                Assert.True(broken.Disposed);
                Assert.Equal(NexusFeedStatus.NotFound, Poll(r, 1.0)); // waits out the retry gap
                Assert.Equal(1, opens);
                Assert.Equal(NexusFeedStatus.Fresh, Poll(r, 2.5));
                Assert.Equal(2, opens);
            }
        }

        [Fact]
        public void Dispose_ClosesTheView_AndLaterPollsAreNotFound()
        {
            var view = new FakeView(Buffer());
            var r = new NexusFeedReader(() => view);
            Assert.Equal(NexusFeedStatus.Fresh, Poll(r, 0));
            r.Dispose();
            Assert.True(view.Disposed);
            Assert.Equal(NexusFeedStatus.NotFound, Poll(r, 10));
        }

        [Theory]
        [InlineData(NexusFeedStatus.NotFound, "addon not found")]
        [InlineData(NexusFeedStatus.WrongVersion, "addon found, wrong version")]
        [InlineData(NexusFeedStatus.Stale, "addon found, no fresh data")]
        [InlineData(NexusFeedStatus.Fresh, "addon found, data fresh, units unchecked")]
        public void StatusText_IsPlain(NexusFeedStatus status, string expected)
        {
            Assert.Equal(expected, NexusFeedStatusText.For(status));
        }

        [Fact]
        public void SettingName_CarriesTheStatus()
        {
            Assert.Equal("Use Nexus addon camera data (addon not found)", NexusFeedStatusText.SettingName(NexusFeedStatus.NotFound));
        }
    }
}
