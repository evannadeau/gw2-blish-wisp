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
        private readonly object stateLock = new object();
        private readonly Dictionary<int, List<DismissedPin>> pinsByAchievement = new Dictionary<int, List<DismissedPin>>();

        public event Action Changed;

        public DismissedPinService(Action<string> debug, Action<string> info)
        {
            this.debug = debug;
            this.info = info;
        }

        // What to save for what one click drops: each piece with one of its points.
        public static IReadOnlyList<DismissedPin> Entries(IEnumerable<(RoutePiece Piece, AchievementObjective Point)> pieces, int? step)
            => pieces.Select((p, i) => new DismissedPin
            {
                MapId = p.Point.MapId,
                X = p.Point.X,
                Y = p.Piece.IsTrail ? p.Point.Y : 0f,
                Z = p.Point.Z,
                Trail = p.Piece.IsTrail,
                Step = step,
                WithPrevious = i > 0,
            }).ToList();

        public static bool Matches(DismissedPin dropped, AchievementObjective point)
            => dropped.MapId == point.MapId && Math.Abs(dropped.X - point.X) <= MatchTolerance && Math.Abs(dropped.Z - point.Z) <= MatchTolerance
                && (!dropped.Trail || (point.IsTrail && Math.Abs(dropped.Y - point.Y) <= MatchTolerance));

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
                    if (!p.Trail && Matches(p, pin))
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
                    && pins.Any(p => p.Trail && p.MapId == trail.Points[0].MapId && trail.Points.Any(point => Matches(p, point)));
            }
        }

        public IReadOnlyList<DismissedPin> ForStep(int achievementId, int step)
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
                if (!this.pinsByAchievement.TryGetValue(achievementId, out var pins) || pins.Count == 0)
                {
                    return false;
                }

                bool withPrevious;

                do
                {
                    withPrevious = pins[pins.Count - 1].WithPrevious;
                    pins.RemoveAt(pins.Count - 1);
                }
                while (withPrevious && pins.Count > 0);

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
                return this.pinsByAchievement.TryGetValue(achievementId, out var pins) ? pins.Count(p => !p.WithPrevious) : 0;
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
