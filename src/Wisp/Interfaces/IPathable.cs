using System.Collections.Generic;

namespace Wisp.Interfaces
{
    // 0.20.0: one marker or trail Pathing has loaded for the current map.
    public interface IPathable
    {
        // Its category; empty when it has none.
        string Namespace { get; }

        bool IsPath { get; }

        // Hides it in the world and on both maps, or puts back what the pack had set.
        void SetHidden(bool hidden);
    }

    // Everything Pathing has loaded at one moment. The same object comes back until Pathing loads or drops something.
    public class PathableSnapshot
    {
        public PathableSnapshot(IReadOnlyList<IPathable> items)
        {
            this.Items = items;
        }

        public IReadOnlyList<IPathable> Items { get; }
    }
}
