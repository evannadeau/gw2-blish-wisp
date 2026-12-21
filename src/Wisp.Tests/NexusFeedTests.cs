using System;
using System.Collections.Generic;
using Wisp.Guide;
using Xunit;

namespace Wisp.Tests
{
    public class NexusFeedTests
    {
        private const long Freq = 10_000_000; // Stopwatch.Frequency on most Windows boxes
        private const long Now = 5_000_000_000;

        // A valid version 1 buffer, written the way the addon writes it (little-endian, packed).
        internal static byte[] Buffer(
            uint magic = NexusFeedLayout.Magic,
            uint version = NexusFeedLayout.Version,
            uint size = NexusFeedLayout.Size,
            uint sequence = 2,
            uint pid = 1234,
            uint gameBuild = 170000,
            ulong frameCount = 99,
            long qpc = Now,
            float charX = 10f,
            float charY = 20f,
            float charZ = 30f,
            float camX = 11f,
            float camY = 22f,
            float camZ = 25f,
            float fwdX = 0f,
            float fwdY = 0f,
            float fwdZ = 1f,
            float fov = 1.0f,
            uint mapId = 15,
            uint flags = 1)
        {
            var b = new byte[NexusFeedLayout.Size];
            void U32(int o, uint v) => BitConverter.GetBytes(v).CopyTo(b, o);
            void F(int o, float v) => BitConverter.GetBytes(v).CopyTo(b, o);
            U32(0, magic);
            U32(4, version);
            U32(8, size);
            U32(12, sequence);
            U32(16, pid);
            U32(20, gameBuild);
            BitConverter.GetBytes(frameCount).CopyTo(b, 24);
            BitConverter.GetBytes(qpc).CopyTo(b, 32);
            F(40, charX);
            F(44, charY);
            F(48, charZ);
            F(52, 0f);
            F(56, 0f);
            F(60, 1f);
            F(64, camX);
            F(68, camY);
            F(72, camZ);
            F(76, fwdX);
            F(80, fwdY);
            F(84, fwdZ);
            F(88, fov);
            U32(92, mapId);
            U32(96, flags);
            return b;
        }

        [Fact]
        public void Magic_IsTheBytesWSPF()
        {
            var b = BitConverter.GetBytes(NexusFeedLayout.Magic);
            Assert.Equal("WSPF", System.Text.Encoding.ASCII.GetString(b));
            Assert.Equal(128, NexusFeedLayout.Size);
            Assert.Equal(@"Local\WispNexusFeed", NexusFeedLayout.MappingName);
        }

        [Fact]
        public void Parse_ReadsEveryField()
        {
            Assert.Equal(NexusFeedParse.Ok, NexusFeedParser.TryParse(Buffer(), out var s));
            Assert.Equal(1234u, s.GameProcessId);
            Assert.Equal(170000u, s.GameBuild);
            Assert.Equal(99ul, s.FrameCount);
            Assert.Equal(Now, s.QpcTimestamp);
            Assert.Equal(10f, s.CharacterX);
            Assert.Equal(20f, s.CharacterY);
            Assert.Equal(30f, s.CharacterZ);
            Assert.Equal(11f, s.CameraX);
            Assert.Equal(22f, s.CameraY);
            Assert.Equal(25f, s.CameraZ);
            Assert.Equal(0f, s.CameraFacingX);
            Assert.Equal(0f, s.CameraFacingY);
            Assert.Equal(1f, s.CameraFacingZ);
            Assert.Equal(1f, s.CameraFov);
            Assert.Equal(15u, s.MapId);
            Assert.True(s.IsActionCamera);
        }

        [Fact]
        public void Parse_RejectsShortBadMagicVersionAndSize()
        {
            Assert.Equal(NexusFeedParse.TooShort, NexusFeedParser.TryParse(new byte[64], out _));
            Assert.Equal(NexusFeedParse.TooShort, NexusFeedParser.TryParse(null, out _));
            Assert.Equal(NexusFeedParse.BadHeader, NexusFeedParser.TryParse(Buffer(magic: 0x46535057), out _));
            Assert.Equal(NexusFeedParse.BadHeader, NexusFeedParser.TryParse(Buffer(version: 2), out _));
            Assert.Equal(NexusFeedParse.BadHeader, NexusFeedParser.TryParse(Buffer(size: 132), out _));
        }

        [Theory]
        [InlineData(float.NaN)]
        [InlineData(float.PositiveInfinity)]
        [InlineData(float.NegativeInfinity)]
        public void Parse_RejectsNonFiniteFloats(float bad)
        {
            Assert.Equal(NexusFeedParse.NonFinite, NexusFeedParser.TryParse(Buffer(charY: bad), out _));
            Assert.Equal(NexusFeedParse.NonFinite, NexusFeedParser.TryParse(Buffer(fov: bad), out _));
            Assert.Equal(NexusFeedParse.NonFinite, NexusFeedParser.TryParse(Buffer(fwdX: bad), out _));
        }

        [Fact]
        public void Freshness_FreshWhenEverythingMatches()
        {
            NexusFeedParser.TryParse(Buffer(), out var s);
            Assert.True(NexusFeedFreshness.IsFresh(s, Now + (Freq / 100), Freq, 1234));
        }

        [Fact]
        public void Freshness_StaleOnZeroBuildOldTimestampOrOtherProcess()
        {
            NexusFeedParser.TryParse(Buffer(gameBuild: 0), out var zeroBuild);
            Assert.False(NexusFeedFreshness.IsFresh(zeroBuild, Now, Freq, 1234));

            NexusFeedParser.TryParse(Buffer(), out var s);
            Assert.False(NexusFeedFreshness.IsFresh(s, Now + (Freq * 251 / 1000), Freq, 1234)); // 251 ms old
            Assert.True(NexusFeedFreshness.IsFresh(s, Now + (Freq * 249 / 1000), Freq, 1234));
            Assert.False(NexusFeedFreshness.IsFresh(s, Now - Freq, Freq, 1234)); // a second in the future: not ours
            Assert.False(NexusFeedFreshness.IsFresh(s, Now, Freq, 999));
            Assert.True(NexusFeedFreshness.IsFresh(s, Now, Freq, 0)); // Mumble's PID not known yet: don't block on it
            Assert.False(NexusFeedFreshness.IsFresh(s, Now, 0, 1234)); // no clock
        }

        [Fact]
        public void Seqlock_ReadsAStableBuffer()
        {
            var view = new FakeView(Buffer(sequence: 4));
            var buf = new byte[NexusFeedLayout.Size];
            Assert.True(SeqlockReader.TryRead(view, buf));
            Assert.Equal(NexusFeedParse.Ok, NexusFeedParser.TryParse(buf, out _));
            Assert.Equal(1, view.Copies);
        }

        [Fact]
        public void Seqlock_RetriesATornReadThenSucceeds()
        {
            // The writer finished a frame during the first copy: sequence 4 before, 6 after.
            var view = new FakeView(Buffer(sequence: 4));
            view.SequenceScript.Enqueue(4);
            view.SequenceScript.Enqueue(6);
            view.SequenceScript.Enqueue(6);
            view.SequenceScript.Enqueue(6);
            var buf = new byte[NexusFeedLayout.Size];
            Assert.True(SeqlockReader.TryRead(view, buf));
            Assert.Equal(2, view.Copies);
        }

        [Fact]
        public void Seqlock_GivesUpAfterThreeTriesWhileWriting()
        {
            var view = new FakeView(Buffer(sequence: 5)) { AlwaysSequence = 5 }; // odd forever: mid-write
            var buf = new byte[NexusFeedLayout.Size];
            Assert.False(SeqlockReader.TryRead(view, buf));
            Assert.Equal(0, view.Copies); // an odd sequence is never copied
            Assert.Equal(SeqlockReader.MaxAttempts, view.SequenceReads);
        }

        [Fact]
        public void Seqlock_GivesUpWhenTheSequenceKeepsMoving()
        {
            var view = new FakeView(Buffer());
            for (uint i = 0; i < 20; i++)
            {
                view.SequenceScript.Enqueue(i * 2);
            }

            Assert.False(SeqlockReader.TryRead(view, new byte[NexusFeedLayout.Size]));
            Assert.Equal(SeqlockReader.MaxAttempts, view.Copies);
        }

        [Fact]
        public void Seqlock_LetsAViewFailurePropagate()
        {
            // The reader that owns the view catches it and drops the view; the seqlock itself stays dumb.
            var view = new FakeView(Buffer()) { Throw = true };
            Assert.Throws<InvalidOperationException>(() => SeqlockReader.TryRead(view, new byte[NexusFeedLayout.Size]));
        }

        internal sealed class FakeView : INexusFeedView
        {
            private readonly byte[] data;

            public FakeView(byte[] data) => this.data = data;

            public Queue<uint> SequenceScript { get; } = new Queue<uint>();

            public uint? AlwaysSequence { get; set; }

            public bool Throw { get; set; }

            public int Copies { get; private set; }

            public int SequenceReads { get; private set; }

            public bool Disposed { get; private set; }

            public uint ReadSequence()
            {
                if (this.Throw)
                {
                    throw new InvalidOperationException("view gone");
                }

                this.SequenceReads++;
                if (this.AlwaysSequence is uint a)
                {
                    return a;
                }

                return this.SequenceScript.Count > 0 ? this.SequenceScript.Dequeue() : BitConverter.ToUInt32(this.data, 12);
            }

            public void Copy(byte[] destination)
            {
                this.Copies++;
                System.Buffer.BlockCopy(this.data, 0, destination, 0, NexusFeedLayout.Size);
            }

            public void Dispose() => this.Disposed = true;
        }
    }
}
