using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Interfaces;
using Wisp.Models.Markers;
using Wisp.Models.Persistence;

namespace Wisp.Services
{
    // Reached from the UI thread (Inspector buttons), the module's update path (NearestObjectiveService
    // asking IsDismissed) and the autosave task (PersistenceService.Save), so every entry point takes
    // the lock, the same rule HereExclusionService follows. Free of Blish types.
    public class DismissedPinService : IDismissedPinService
    {
        // "The same pin": pack coordinates are floats read from XML, so allow a unit of slack.
        private const float MatchTolerance = 1.0f;

        private readonly Action<string> debug;
        private readonly Action<string> info;
        private readonly Func<int, int, bool> stepCounts;
        private readonly object stateLock = new object();
        private readonly Dictionary<int, List<DismissedPin>> pinsByAchievement = new Dictionary<int, List<DismissedPin>>();

        public event Action Changed;

        // stepCounts (achievement, API bit): what was dropped for this step stays dropped. So not while the step is open: after a reset, on
        // another account, or unticked.
        public DismissedPinService(Action<string> debug, Action<string> info, Func<int, int, bool> stepCounts)
        {
            this.stepCounts = stepCounts;
            this.debug = debug;
            this.info = info;
        }

        // What to save for what one click drops.
        public static IReadOnlyList<DismissedPin> Entries(IEnumerable<RoutePiece> pieces, int? step)
            => pieces.Select((p, i) => new DismissedPin
            {
                MapId = p.Points[0].MapId,
                X = p.Points[0].X,
                Z = p.Points[0].Z,
                Trail = p.IsTrail,
                Y = p.IsTrail ? p.Points[0].Y : 0f,
                EndX = p.IsTrail ? p.Points[p.Points.Count - 1].X : 0f,
                EndY = p.IsTrail ? p.Points[p.Points.Count - 1].Y : 0f,
                EndZ = p.IsTrail ? p.Points[p.Points.Count - 1].Z : 0f,
                Metres = p.Metres,
                Step = step,
                WithPrevious = i > 0,
            }).ToList();

        public static bool Matches(DismissedPin dropped, RoutePiece piece)
        {
            if (!dropped.Trail || !piece.IsTrail)
            {
                return !dropped.Trail && !piece.IsTrail && Matches(dropped, piece.Points[0]);
            }

            var (first, last) = (piece.Points[0], piece.Points[piece.Points.Count - 1]);
            return dropped.MapId == first.MapId && Near(dropped.Metres, piece.Metres)
                && Near(dropped.X, first.X) && Near(dropped.Y, first.Y) && Near(dropped.Z, first.Z)
                && Near(dropped.EndX, last.X) && Near(dropped.EndY, last.Y) && Near(dropped.EndZ, last.Z);
        }

        private static bool Matches(DismissedPin dropped, AchievementObjective point)
            => dropped.MapId == point.MapId && Near(dropped.X, point.X) && Near(dropped.Z, point.Z);

        private static bool Near(float a, float b) => Math.Abs(a - b) <= MatchTolerance;

        private bool Counts(int achievementId, DismissedPin pin) => pin.Step is null || this.stepCounts(achievementId, pin.Step.Value);

        public void Dismiss(int achievementId, IReadOnlyList<DismissedPin> together)
        {
            if (together.Count == 0)
            {
                return;
            }

            lock (this.stateLock)
            {
                if (!this.pinsByAchievement.TryGetValue(achievementId, out var pins))
                {
                    pins = new List<DismissedPin>();
                    this.pinsByAchievement[achievementId] = pins;
                }

                pins.AddRange(together.Select(p => p.Clone()));
            }

            this.debug($"Dismissed {together.Count} pin(s) or trail(s) on map {together[0].MapId} for achievement {achievementId}.");
            this.Changed?.Invoke();
        }

        public bool IsDismissed(int achievementId, AchievementObjective pin)
        {
            lock (this.stateLock)
            {
                // Asked about every unlabelled pin on every refresh, so no lambda: it would allocate even with nothing dismissed.
                if (!this.pinsByAchievement.TryGetValue(achievementId, out var pins))
                {
                    return false;
                }

                foreach (var p in pins)
                {
                    if (!p.Trail && Matches(p, pin) && this.Counts(achievementId, p))
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        public bool IsTrailDropped(int achievementId, RoutePiece trail)
        {
            lock (this.stateLock)
            {
                return this.pinsByAchievement.TryGetValue(achievementId, out var pins)
                    && pins.Any(p => p.Trail && Matches(p, trail) && this.Counts(achievementId, p));
            }
        }

        public IReadOnlyList<DismissedPin> ForStep(int achievementId, int? step)
        {
            lock (this.stateLock)
            {
                return this.pinsByAchievement.TryGetValue(achievementId, out var pins)
                    ? pins.Where(p => p.Step == step).ToList()
                    : (IReadOnlyList<DismissedPin>)Array.Empty<DismissedPin>();
            }
        }

        public bool UndoLast(int achievementId)
        {
            lock (this.stateLock)
            {
                // A click's pins are all for one step, so they count or don't count together.
                if (!this.pinsByAchievement.TryGetValue(achievementId, out var pins))
                {
                    return false;
                }

                var last = pins.FindLastIndex(p => this.Counts(achievementId, p));

                if (last < 0)
                {
                    return false;
                }

                var first = last;

                while (first > 0 && pins[first].WithPrevious)
                {
                    first--;
                }

                pins.RemoveRange(first, last - first + 1);

                if (pins.Count == 0)
                {
                    _ = this.pinsByAchievement.Remove(achievementId);
                }
            }

            this.Changed?.Invoke();
            return true;
        }

        public bool UndoStep(int achievementId, int step)
        {
            lock (this.stateLock)
            {
                // A click's pins are all for one step, so none that stays loses the one before it.
                if (!this.pinsByAchievement.TryGetValue(achievementId, out var pins) || pins.RemoveAll(p => p.Step == step) == 0)
                {
                    return false;
                }

                if (pins.Count == 0)
                {
                    _ = this.pinsByAchievement.Remove(achievementId);
                }
            }

            this.Changed?.Invoke();
            return true;
        }

        public int Count(int achievementId)
        {
            lock (this.stateLock)
            {
                return this.pinsByAchievement.TryGetValue(achievementId, out var pins) ? pins.Count(p => !p.WithPrevious && this.Counts(achievementId, p)) : 0;
            }
        }

        // A deep copy, not the live lists: PersistenceService.Save walks this while a click can be
        // mutating them.
        public Dictionary<int, List<DismissedPin>> Snapshot()
        {
            lock (this.stateLock)
            {
                return this.pinsByAchievement.ToDictionary(kv => kv.Key, kv => kv.Value.Select(p => p.Clone()).ToList());
            }
        }

        public void Load(IReadOnlyDictionary<int, List<DismissedPin>> saved)
        {
            lock (this.stateLock)
            {
                foreach (var entry in saved ?? new Dictionary<int, List<DismissedPin>>())
                {
                    this.pinsByAchievement[entry.Key] = entry.Value.Select(p => p.Clone()).ToList();
                }

                this.info($"DismissedPinService: loaded dismissed pins for {this.pinsByAchievement.Count} achievement(s).");
            }
        }
    }
}
