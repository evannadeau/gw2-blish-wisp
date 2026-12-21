namespace Wisp.Models
{
    // 0.12.25: what Wisp does to Pathing's categories (docs/PACK-ITEMS-DESIGN.md). Replaces the HuntMode bool.
    public enum PackItemsMode
    {
        // Nothing on its own. A reveal click shows one route; Wisp turns it off again when you hide it.
        Off,

        // Tracking an achievement shows its routes, untracking hides them (the old Hunt mode), plus reveal clicks.
        Tracked,

        // Wisp never touches Pathing. No reveal controls.
        LeaveAlone,
    }
}
