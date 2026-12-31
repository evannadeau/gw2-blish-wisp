using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Models;

namespace Wisp.Services
{
    // 0.13.0 (docs/NO-SPOILERS-DESIGN.md, "Snapshot and restore"): the record of what the hide buttons turned off, the
    // mirror of HuntService's rule that Wisp only reverts what it turned on. Persisted as wisp/pathing_snapshot.json
    // (PathingSnapshotStore). Pure, so the test project links it.
    public sealed class PathingSnapshot
    {
        // Categories that were on (their own state) before Wisp hid them: Restore turns these back on.
        public HashSet<string> WasOn { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Categories that were off before, or on only because Wisp's route records turned them on.
        public HashSet<string> WasOff { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public bool IsEmpty => this.WasOn.Count == 0 && this.WasOff.Count == 0;

        public bool Knows(string categoryNamespace) => this.WasOn.Contains(categoryNamespace) || this.WasOff.Contains(categoryNamespace);

        // Records each category's state before a hide and returns the ones to turn off (those on now). A category on now
        // that Wisp doesn't hold is the player's: it's recorded as on, even if an earlier hide saw it off (they turned it
        // on since). One held by a Wisp record keeps what an earlier hide saw, else is recorded as off. One off now keeps
        // what an earlier hide saw (it may be off because of that hide), else is recorded as off.
        public List<PathingCategoryInfo> RecordForHide(IEnumerable<PathingCategoryInfo> scope, ICollection<string> wispHeld)
        {
            var toHide = new List<PathingCategoryInfo>();

            foreach (var category in scope ?? Enumerable.Empty<PathingCategoryInfo>())
            {
                var ns = category.Namespace;

                if (!category.RawInactive && !(wispHeld?.Contains(ns) ?? false))
                {
                    _ = this.WasOn.Add(ns);
                    _ = this.WasOff.Remove(ns);
                }
                else if (!this.Knows(ns))
                {
                    _ = this.WasOff.Add(ns);
                }

                if (!category.RawInactive)
                {
                    toHide.Add(category);
                }
            }

            return toHide;
        }

        // What Restore turns on: loaded categories that were on and are off now. Never one to turn off. Parents come before
        // their children (#105; a stable sort by depth, so Pathing's tree order is kept within a level), and the pass
        // writes in this order. An ancestor the player had off before the hide stays off: Restore only puts back what was.
        public List<PathingCategoryInfo> PlanRestore(IEnumerable<PathingCategoryInfo> loaded)
            => (loaded ?? Enumerable.Empty<PathingCategoryInfo>())
                .Where(c => c.RawInactive && this.WasOn.Contains(c.Namespace))
                .OrderBy(c => Depth(c.Namespace))
                .ToList();

        private static int Depth(string categoryNamespace) => (categoryNamespace ?? string.Empty).Count(ch => ch == '.');

        // After a restore: forgets every loaded namespace except one whose turn-on failed. A namespace whose pack isn't
        // loaded stays for a later restore (writing it now would leave a permanent override in Pathing).
        public void CommitRestore(IEnumerable<string> loadedNamespaces, ICollection<string> failed)
        {
            foreach (var ns in loadedNamespaces ?? Enumerable.Empty<string>())
            {
                if (failed != null && failed.Contains(ns))
                {
                    continue;
                }

                _ = this.WasOn.Remove(ns);
                _ = this.WasOff.Remove(ns);
            }
        }

        // Everything an earlier one remembers too. On in either is on: Restore only turns on.
        public void Add(PathingSnapshot other)
        {
            this.WasOn.UnionWith(other?.WasOn ?? Enumerable.Empty<string>());
            this.WasOff.UnionWith(other?.WasOff ?? Enumerable.Empty<string>());
            this.WasOff.ExceptWith(this.WasOn);
        }

        public PathingSnapshot Clone()
        {
            var copy = new PathingSnapshot();
            copy.WasOn.UnionWith(this.WasOn);
            copy.WasOff.UnionWith(this.WasOff);
            return copy;
        }
    }
}
