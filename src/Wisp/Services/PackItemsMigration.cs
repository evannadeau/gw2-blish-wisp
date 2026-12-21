using Wisp.Models;

namespace Wisp.Services
{
    // 0.12.25: HuntMode (bool) -> PackItems (docs/PACK-ITEMS-DESIGN.md). Hunt mode on becomes Tracked and the bool is
    // cleared, so a second run changes nothing and no marker is needed. Hunt mode off leaves PackItems as it is (Off by
    // default): nothing turns on without a click.
    public static class PackItemsMigration
    {
        public static (PackItemsMode Mode, bool HuntMode) Migrate(bool huntMode, PackItemsMode current)
            => huntMode ? (PackItemsMode.Tracked, false) : (current, false);
    }
}
