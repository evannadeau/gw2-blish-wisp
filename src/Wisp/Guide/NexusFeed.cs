// 0.12.27: reads the Nexus addon's shared-memory feed (docs/NEXUS-ADDON-DESIGN.md, "Shared-memory layout"). The
// addon copies RTAPI's character and camera into a 128-byte named mapping every frame; this file is the pure half:
// the layout, parsing, validation, the seqlock retry loop and the open/retry/status bookkeeping. The only thing that
// touches Windows is MmfFeedView, behind INexusFeedView. Pure (no Blish or MonoGame types) so the test project
// compiles it directly. To remove the feature: delete this file, MmfFeedView.cs, and the "UseNexusFeed" wiring.
using System;
using System.Threading;

namespace Wisp.Guide
{
    // Version 1 of the contract. Offsets are bytes from the start of the mapping, little-endian, packed.
    public static class NexusFeedLayout
    {
        public const string MappingName = @"Local\WispNexusFeed";

        // The four bytes 'W' 'S' 'P' 'F' in that order at offset 0 (so a hex dump reads "WSPF").
        public const uint Magic = 0x46505357;
        public const uint Version = 1;
        public const int Size = 128;

        public const int MagicOffset = 0;
        public const int VersionOffset = 4;
        public const int SizeOffset = 8;
        public const int SequenceOffset = 12;
        public const int GameProcessIdOffset = 16;
        public const int GameBuildOffset = 20;
        public const int FrameCountOffset = 24;
        public const int QpcTimestampOffset = 32;
        public const int CharacterPositionOffset = 40;
        public const int CharacterFacingOffset = 52;
        public const int CameraPositionOffset = 64;
        public const int CameraFacingOffset = 76;
        public const int CameraFovOffset = 88;
        public const int MapIdOffset = 92;
        public const int FlagsOffset = 96;

        public const uint FlagIsActionCamera = 1;
    }

    // One parsed frame, exactly as the addon wrote it (game space: Mumble's axes, not yet swapped).
    public struct NexusFeedSnapshot
    {
        public uint GameProcessId;
        public uint GameBuild;
        public ulong FrameCount;
        public long QpcTimestamp;
        public float CharacterX, CharacterY, CharacterZ;
        public float CharacterFacingX, CharacterFacingY, CharacterFacingZ;
        public float CameraX, CameraY, CameraZ;
        public float CameraFacingX, CameraFacingY, CameraFacingZ;
        public float CameraFov;
        public uint MapId;
        public uint Flags;

        public bool IsActionCamera => (this.Flags & NexusFeedLayout.FlagIsActionCamera) != 0;
    }

    public enum NexusFeedParse
    {
        Ok,
        TooShort,
        BadHeader,   // magic, version or size isn't version 1's
        NonFinite,   // a NaN or infinity in any float
    }

    public static class NexusFeedParser
    {
        public static NexusFeedParse TryParse(byte[] buffer, out NexusFeedSnapshot snapshot)
        {
            snapshot = default;
            if (buffer == null || buffer.Length < NexusFeedLayout.Size || !BitConverter.IsLittleEndian)
            {
                return NexusFeedParse.TooShort;
            }

            if (U32(buffer, NexusFeedLayout.MagicOffset) != NexusFeedLayout.Magic
                || U32(buffer, NexusFeedLayout.VersionOffset) != NexusFeedLayout.Version
                || U32(buffer, NexusFeedLayout.SizeOffset) != NexusFeedLayout.Size)
            {
                return NexusFeedParse.BadHeader;
            }

            var s = new NexusFeedSnapshot
            {
                GameProcessId = U32(buffer, NexusFeedLayout.GameProcessIdOffset),
                GameBuild = U32(buffer, NexusFeedLayout.GameBuildOffset),
                FrameCount = BitConverter.ToUInt64(buffer, NexusFeedLayout.FrameCountOffset),
                QpcTimestamp = BitConverter.ToInt64(buffer, NexusFeedLayout.QpcTimestampOffset),
                CharacterX = F(buffer, NexusFeedLayout.CharacterPositionOffset),
                CharacterY = F(buffer, NexusFeedLayout.CharacterPositionOffset + 4),
                CharacterZ = F(buffer, NexusFeedLayout.CharacterPositionOffset + 8),
                CharacterFacingX = F(buffer, NexusFeedLayout.CharacterFacingOffset),
                CharacterFacingY = F(buffer, NexusFeedLayout.CharacterFacingOffset + 4),
                CharacterFacingZ = F(buffer, NexusFeedLayout.CharacterFacingOffset + 8),
                CameraX = F(buffer, NexusFeedLayout.CameraPositionOffset),
                CameraY = F(buffer, NexusFeedLayout.CameraPositionOffset + 4),
                CameraZ = F(buffer, NexusFeedLayout.CameraPositionOffset + 8),
                CameraFacingX = F(buffer, NexusFeedLayout.CameraFacingOffset),
                CameraFacingY = F(buffer, NexusFeedLayout.CameraFacingOffset + 4),
                CameraFacingZ = F(buffer, NexusFeedLayout.CameraFacingOffset + 8),
                CameraFov = F(buffer, NexusFeedLayout.CameraFovOffset),
                MapId = U32(buffer, NexusFeedLayout.MapIdOffset),
                Flags = U32(buffer, NexusFeedLayout.FlagsOffset),
            };

            // Every float in the payload, 40 through 91.
            for (var o = NexusFeedLayout.CharacterPositionOffset; o < NexusFeedLayout.MapIdOffset; o += 4)
            {
                var v = F(buffer, o);
                if (float.IsNaN(v) || float.IsInfinity(v))
                {
                    return NexusFeedParse.NonFinite;
                }
            }

            snapshot = s;
            return NexusFeedParse.Ok;
        }

        private static uint U32(byte[] b, int o) => BitConverter.ToUInt32(b, o);

        private static float F(byte[] b, int o) => BitConverter.ToSingle(b, o);
    }

    public static class NexusFeedFreshness
    {
        public const double MaxAgeSeconds = 0.25;

        // nowTimestamp and frequency: Stopwatch.GetTimestamp() and Stopwatch.Frequency, the same QPC clock the addon
        // stamps with. expectedProcessId: Mumble's GW2 PID, 0 when it isn't known yet (then it isn't checked).
        public static bool IsFresh(NexusFeedSnapshot s, long nowTimestamp, long frequency, uint expectedProcessId)
        {
            if (s.GameBuild == 0 || frequency <= 0)
            {
                return false;
            }

            if (expectedProcessId != 0 && s.GameProcessId != expectedProcessId)
            {
                return false;
            }

            var maxTicks = (long)(MaxAgeSeconds * frequency);
            var age = nowTimestamp - s.QpcTimestamp;
            return age <= maxTicks && age >= -maxTicks;
        }
    }

    // The mapping, seen as a sequence number and a 128-byte copy. MmfFeedView is the real one.
    public interface INexusFeedView : IDisposable
    {
        uint ReadSequence();

        void Copy(byte[] destination);
    }

    // The read side of the addon's seqlock: the writer makes Sequence odd, writes, then makes it even again. A copy
    // counts only if Sequence was even before it and unchanged after it. The full fences keep the JIT and CPU from
    // moving the copy outside the two sequence reads. A view failure propagates to the caller, which owns the view.
    public static class SeqlockReader
    {
        public const int MaxAttempts = 3;

        public static bool TryRead(INexusFeedView view, byte[] destination)
        {
            for (var attempt = 0; attempt < MaxAttempts; attempt++)
            {
                var before = view.ReadSequence();
                if ((before & 1) != 0)
                {
                    continue; // mid-write
                }

                Thread.MemoryBarrier();
                view.Copy(destination);
                Thread.MemoryBarrier();

                if (view.ReadSequence() == before)
                {
                    return true;
                }
            }

            return false;
        }
    }

    public enum NexusFeedStatus
    {
        NotFound,
        WrongVersion,
        Stale,
        Fresh,
    }

    public static class NexusFeedStatusText
    {
        public static string For(NexusFeedStatus status)
        {
            switch (status)
            {
                case NexusFeedStatus.Fresh:
                    return "addon found, sending live positions";
                case NexusFeedStatus.Stale:
                    return "addon found, no fresh data";
                case NexusFeedStatus.WrongVersion:
                    return "addon found, wrong version";
                default:
                    return "addon not found";
            }
        }

    }

    // Owns the view: opens it lazily, retries a missing mapping at most every RetrySeconds, drops a view that fails.
    // Never throws. Poll is cheap (two 4-byte reads and a 128-byte copy), so the wisp calls it every frame while the
    // setting is on. While it's off only the settings label polls, and the view it opens stays open (read-only, harmless).
    public sealed class NexusFeedReader : IDisposable
    {
        public const double RetrySeconds = 2.0;

        private readonly Func<INexusFeedView> open;
        private readonly byte[] buffer = new byte[NexusFeedLayout.Size];
        private readonly object gate = new object();
        private INexusFeedView view;
        private double lastOpenAttempt = double.NegativeInfinity;
        private bool disposed;

        public NexusFeedReader(Func<INexusFeedView> open)
        {
            this.open = open;
        }

        public NexusFeedStatus LastStatus { get; private set; } = NexusFeedStatus.NotFound;

        // What the module calls: the retry gap is measured on the same QPC clock, so every caller agrees on it.
        public NexusFeedStatus Poll(long nowTimestamp, long frequency, uint expectedProcessId, out NexusFeedSnapshot snapshot)
            => this.Poll(frequency > 0 ? nowTimestamp / (double)frequency : 0, nowTimestamp, frequency, expectedProcessId, out snapshot);

        // nowSeconds: the clock for the retry gap; every caller must use the same one. The rest as in
        // NexusFeedFreshness.IsFresh.
        public NexusFeedStatus Poll(double nowSeconds, long nowTimestamp, long frequency, uint expectedProcessId, out NexusFeedSnapshot snapshot)
        {
            lock (this.gate)
            {
                snapshot = default;
                this.LastStatus = this.PollCore(nowSeconds, nowTimestamp, frequency, expectedProcessId, ref snapshot);
                return this.LastStatus;
            }
        }

        public void Dispose()
        {
            lock (this.gate)
            {
                this.disposed = true;
                this.DropView();
            }
        }

        private NexusFeedStatus PollCore(double nowSeconds, long nowTimestamp, long frequency, uint expectedProcessId, ref NexusFeedSnapshot snapshot)
        {
            if (this.disposed)
            {
                return NexusFeedStatus.NotFound;
            }

            if (this.view == null)
            {
                if (nowSeconds - this.lastOpenAttempt < RetrySeconds)
                {
                    return NexusFeedStatus.NotFound;
                }

                this.lastOpenAttempt = nowSeconds;
                try
                {
                    this.view = this.open();
                }
                catch (Exception)
                {
                    this.view = null;
                }

                if (this.view == null)
                {
                    return NexusFeedStatus.NotFound;
                }
            }

            bool read;
            try
            {
                read = SeqlockReader.TryRead(this.view, this.buffer);
            }
            catch (Exception)
            {
                this.DropView();
                this.lastOpenAttempt = nowSeconds;
                return NexusFeedStatus.NotFound;
            }

            if (!read)
            {
                return NexusFeedStatus.Stale; // the writer kept us out three times: treat this frame as missing
            }

            switch (NexusFeedParser.TryParse(this.buffer, out var s))
            {
                case NexusFeedParse.Ok:
                    if (!NexusFeedFreshness.IsFresh(s, nowTimestamp, frequency, expectedProcessId))
                    {
                        return NexusFeedStatus.Stale;
                    }

                    snapshot = s;
                    return NexusFeedStatus.Fresh;
                case NexusFeedParse.NonFinite:
                    return NexusFeedStatus.Stale;
                default:
                    return NexusFeedStatus.WrongVersion;
            }
        }

        private void DropView()
        {
            try
            {
                this.view?.Dispose();
            }
            catch (Exception)
            {
                // Closing a dead handle: nothing to do.
            }

            this.view = null;
        }
    }

    // A fresh snapshot turned into what the wisp draws with, in Blish's world space, or rejected. The units and axes
    // RTAPI uses are unchecked (the design doc expects Mumble's metres with Y up), so anything that doesn't look like
    // that falls back to the Mumble path instead of drawing the wisp somewhere silly.
    public struct NexusFeedFrame
    {
        // More than the fastest mount covers in a few Mumble ticks: past this the feed and Mumble disagree on units or
        // axes, or one of them is mid-teleport. Either way, use Mumble this frame.
        public const float MaxPlayerMismatchMetres = 25f;

        // Blish clamps Mumble's FOV to (0.01, pi - 0.01) radians; outside that it isn't radians.
        public const float MinFov = 0.01f;
        public const float MaxFov = (float)Math.PI - 0.01f;

        public GuidePoint Player;
        public GuidePoint Camera;
        public GuidePoint Forward;   // unit length
        public float FieldOfView;

        // mumbleRaw: Mumble's avatar position after MumbleSpace.ToWorld. mumbleMapId: 0 when unknown (not checked).
        public static bool TryUse(NexusFeedSnapshot s, GuidePoint mumbleRaw, uint mumbleMapId, out NexusFeedFrame frame)
        {
            frame = default;

            if (mumbleMapId != 0 && s.MapId != mumbleMapId)
            {
                return false;
            }

            if (!TryBuild(MumbleSpace.ToWorld(s.CharacterX, s.CharacterY, s.CharacterZ), MumbleSpace.ToWorld(s.CameraX, s.CameraY, s.CameraZ), MumbleSpace.ToWorld(s.CameraFacingX, s.CameraFacingY, s.CameraFacingZ), s.CameraFov, out var built))
            {
                return false;
            }

            var dx = built.Player.X - mumbleRaw.X;
            var dy = built.Player.Y - mumbleRaw.Y;
            var dz = built.Player.Z - mumbleRaw.Z;
            if ((dx * dx) + (dy * dy) + (dz * dz) > MaxPlayerMismatchMetres * MaxPlayerMismatchMetres)
            {
                return false;
            }

            frame = built;
            return true;
        }

        // One frame from positions already in Blish's world space (0.17.0: also what Blish's own client gives when a module
        // keeps it live). False when the camera makes no sense; the forward it is given needn't be exactly unit length.
        public static bool TryBuild(GuidePoint player, GuidePoint camera, GuidePoint forward, float fieldOfView, out NexusFeedFrame frame)
        {
            frame = default;

            if (!(fieldOfView > MinFov && fieldOfView < MaxFov))
            {
                return false;
            }

            var length = Math.Sqrt((forward.X * forward.X) + (forward.Y * forward.Y) + (forward.Z * forward.Z));
            if (!(length > 0.5 && length < 1.5))
            {
                return false;
            }

            var k = (float)(1.0 / length);
            frame.Player = player;
            frame.Camera = camera;
            frame.Forward = new GuidePoint(forward.X * k, forward.Y * k, forward.Z * k);
            frame.FieldOfView = fieldOfView;
            return true;
        }
    }
}
