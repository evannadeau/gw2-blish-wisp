using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Interfaces;
using Wisp.Models.Persistence;

namespace Wisp.Services
{
    // 0.24.0 (docs/PROFILES-PAGE-DESIGN.md): the lists on the Profiles page, and what Copy takes. Blish-free, so the test project
    // links it.
    public static class CharacterLists
    {
        public const string AllCharacters = "All characters";

        public enum Whose
        {
            Everyone,
            You,
            Another,
        }

        public sealed class Row
        {
            public Row(Whose whose, string character, IReadOnlyList<int> ids)
            {
                this.Whose = whose;
                this.Character = character;
                this.Ids = ids;
            }

            public Whose Whose { get; }

            // Null for All characters.
            public string Character { get; }

            public IReadOnlyList<int> Ids { get; }

            public string Label => this.Whose == Whose.Everyone ? AllCharacters : this.Whose == Whose.You ? $"{this.Character} (you)" : this.Character;
        }

        // All characters, the one you're on, then the others by name. An item that's for all counts there only.
        public static IReadOnlyList<Row> Rows(string live, IEnumerable<int> shown, IReadOnlyList<int> forAll, IReadOnlyDictionary<string, CharacterList> others)
        {
            var rows = new List<Row>
            {
                new Row(Whose.Everyone, null, forAll),
                new Row(Whose.You, live, shown.Except(forAll).ToList()),
            };

            rows.AddRange(others
                .Where(o => o.Key != live)
                .OrderBy(o => o.Key, StringComparer.CurrentCultureIgnoreCase)
                .Select(o => new Row(Whose.Another, o.Key, o.Value.Tracked.Except(forAll).ToList())));

            return rows;
        }

        // Tracks them as a click on each would, in their order. Adds only: skips what's tracked and what's done, and stops at the limit.
        public static CopyResult Copy(IEnumerable<int> achievementIds, IAchievementTrackerService tracker, Func<int, bool> isFinished)
        {
            var ids = achievementIds.Distinct().ToList();
            var wanted = ids.Where(id => !tracker.IsBeingTracked(id)).ToList();
            var there = ids.Count - wanted.Count;
            var open = wanted.Where(id => !isFinished(id)).ToList();
            var added = 0;

            while (added < open.Count && tracker.FreeSlots > 0 && tracker.TrackAchievement(open[added]))
            {
                added++;
            }

            return new CopyResult(added, there, wanted.Count - open.Count, open.Count - added);
        }
    }

    public readonly struct CopyResult
    {
        public CopyResult(int added, int alreadyThere, int finished, int leftOut)
        {
            this.Added = added;
            this.AlreadyThere = alreadyThere;
            this.Finished = finished;
            this.LeftOut = leftOut;
        }

        public int Added { get; }

        public int AlreadyThere { get; }

        public int Finished { get; }

        // Didn't fit under the Target List's limit.
        public int LeftOut { get; }

        public string Describe()
        {
            var parts = new List<string> { $"Copied {this.Added}." };

            if (this.AlreadyThere > 0)
            {
                parts.Add($"{this.AlreadyThere} already tracked.");
            }

            if (this.Finished > 0)
            {
                parts.Add($"{this.Finished} done.");
            }

            if (this.LeftOut > 0)
            {
                parts.Add($"{this.LeftOut} didn't fit: the Target List is full.");
            }

            return string.Join(" ", parts);
        }
    }
}
