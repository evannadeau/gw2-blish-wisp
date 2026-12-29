using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // 0.24.0 (docs/PROFILES-PAGE-DESIGN.md): the Target List's rows, with All characters as a section of its own at the bottom that
    // folds. The window keeps a row for every item, folded or not, and asks here which ones show and where. Blish-free, so the
    // test project links it. Main thread only.
    public class TargetListSections
    {
        private HashSet<int> forAll = new HashSet<int>();

        public readonly struct Row
        {
            public Row(int id, bool neverStarted, double fraction, string name)
            {
                this.Id = id;
                this.NeverStarted = neverStarted;
                this.Fraction = fraction;
                this.Name = name;
            }

            public int Id { get; }

            public bool NeverStarted { get; }

            public double Fraction { get; }

            public string Name { get; }
        }

        // "Target List per character" is on.
        public bool IsOn { get; private set; }

        public bool Folded { get; set; }

        public void Update(bool isOn, IEnumerable<int> forAll)
        {
            this.IsOn = isOn;
            this.forAll = isOn ? new HashSet<int>(forAll) : new HashSet<int>();
        }

        public bool IsForAll(int achievementId) => this.forAll.Contains(achievementId);

        public bool IsShown(int achievementId) => !this.Folded || !this.IsForAll(achievementId);

        // The heading shows with at least one row under it.
        public int CountForAll(IEnumerable<int> rows) => rows.Count(this.IsForAll);

        // From the top down: this character's rows, the heading (null), the rows for all. In each, never started comes last and the
        // nearest to done first.
        public IReadOnlyList<int?> Order(IEnumerable<Row> rows)
        {
            var sorted = rows
                .OrderBy(r => r.NeverStarted)
                .ThenByDescending(r => r.Fraction)
                .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Id)
                .Select(r => (int?)r.Id)
                .ToList();

            return sorted.Where(id => !this.IsForAll(id.Value))
                .Concat(new int?[] { null })
                .Concat(sorted.Where(id => this.IsForAll(id.Value)))
                .ToList();
        }

        // onThisMap: how many of them have something left on the map you're on. Only said when folded; open, the rows say it.
        public string Heading(int count, int onThisMap)
            => !this.Folded ? $"v {CharacterLists.AllCharacters}  {count}"
                : onThisMap > 0 ? $"> {CharacterLists.AllCharacters}  {count}  ({onThisMap} on this map)"
                : $"> {CharacterLists.AllCharacters}  {count}";

        // The height of what shows, each with the gap under it.
        public int Height(IReadOnlyCollection<int> rows, int rowHeight, int headingHeight, int gap)
            => (rows.Count(this.IsShown) * (rowHeight + gap)) + (this.CountForAll(rows) > 0 ? headingHeight + gap : 0);

        // The closest of the given objectives, folded or not; null with none.
        public static int? Closest(IEnumerable<(int Id, double Metres)> objectives)
        {
            int? closest = null;
            var least = double.MaxValue;

            foreach (var (id, metres) in objectives)
            {
                if (closest is null || metres < least)
                {
                    closest = id;
                    least = metres;
                }
            }

            return closest;
        }
    }
}
