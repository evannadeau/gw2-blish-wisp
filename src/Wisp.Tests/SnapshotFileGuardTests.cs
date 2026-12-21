using System;
using System.IO;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // #103 review note: a pathing_snapshot.json that can't be read is moved aside, never overwritten by the next hide.
    public sealed class SnapshotFileGuardTests : IDisposable
    {
        private readonly string dir = Path.Combine(Path.GetTempPath(), "wisp-guard-" + Guid.NewGuid().ToString("N"));

        public SnapshotFileGuardTests() => Directory.CreateDirectory(this.dir);

        public void Dispose() => Directory.Delete(this.dir, true);

        [Fact]
        public void MoveAside_KeepsTheBadFileAsBak_AndFreesThePath()
        {
            var path = Path.Combine(this.dir, "pathing_snapshot.json");
            File.WriteAllText(path, "{ not json");

            var bak = SnapshotFileGuard.MoveAside(path);

            Assert.Equal(path + ".bak", bak);
            Assert.False(File.Exists(path));
            Assert.Equal("{ not json", File.ReadAllText(bak));
        }

        [Fact]
        public void MoveAside_ReplacesAnOlderBak()
        {
            var path = Path.Combine(this.dir, "pathing_snapshot.json");
            File.WriteAllText(path + ".bak", "old");
            File.WriteAllText(path, "new bad");

            var bak = SnapshotFileGuard.MoveAside(path);

            Assert.Equal("new bad", File.ReadAllText(bak));
        }

        [Fact]
        public void MoveAside_NoFile_ReturnsNull()
            => Assert.Null(SnapshotFileGuard.MoveAside(Path.Combine(this.dir, "missing.json")));
    }
}
