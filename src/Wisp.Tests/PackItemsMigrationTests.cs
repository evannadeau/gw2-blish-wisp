using Wisp.Models;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class PackItemsMigrationTests
    {
        [Fact]
        public void HuntModeOnBecomesTrackedAndClearsTheBool()
        {
            var (mode, huntMode) = PackItemsMigration.Migrate(true, PackItemsMode.Off);
            Assert.Equal(PackItemsMode.Tracked, mode);
            Assert.False(huntMode);
        }

        [Fact]
        public void HuntModeOffKeepsWhateverPackItemsSays()
        {
            Assert.Equal((PackItemsMode.Off, false), PackItemsMigration.Migrate(false, PackItemsMode.Off));
            Assert.Equal((PackItemsMode.LeaveAlone, false), PackItemsMigration.Migrate(false, PackItemsMode.LeaveAlone));
        }

        [Fact]
        public void ASecondRunIsANoOp()
        {
            var first = PackItemsMigration.Migrate(true, PackItemsMode.Off);
            Assert.Equal(first, PackItemsMigration.Migrate(first.HuntMode, first.Mode));
        }
    }
}
