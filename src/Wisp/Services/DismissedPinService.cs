using Blish_HUD;
using Wisp.Interfaces;
using Wisp.Models.Markers;
using Wisp.Models.Persistence;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // Reached from the UI thread (Inspector buttons), the module's update path (NearestObjectiveService
    // asking IsDismissed) and the autosave task (PersistenceService.Save), so every entry point takes
    // the lock, the same rule HereExclusionService follows.
    public class DismissedPinService : IDismissedPinService
    {
        // "The same pin": pack coordinates are floats read from XML, so allow a unit of slack.
        private const float MatchTolerance = 1.0f;

        private readonly Logger logger;
        private readonly object stateLock = new object();
        private readonly Dictionary<int, List<DismissedPin>> pinsByAchievement = new Dictionary<int, List<DismissedPin>>();

        public event Action Changed;

        public DismissedPinService(Logger logger)
        {
            this.logger = logger;
        }

        public void Dismiss(int achievementId, int mapId, float x, float z)
        {
            lock (this.stateLock)
            {
                if (!this.pinsByAchievement.TryGetValue(achievementId, out var pins))
                {
                    pins = new List<DismissedPin>();
                    this.pinsByAchievement[achievementId] = pins;
                }

                pins.Add(new DismissedPin { MapId = mapId, X = x, Z = z });
            }

            this.logger.Debug($"Dismissed pin on map {mapId} for achievement {achievementId}.");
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
                    if (p.MapId == pin.MapId && Math.Abs(p.X - pin.X) <= MatchTolerance && Math.Abs(p.Z - pin.Z) <= MatchTolerance)
                    {
                        return true;
                    }
                }

                return false;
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

                pins.RemoveAt(pins.Count - 1);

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
                return this.pinsByAchievement.TryGetValue(achievementId, out var pins) ? pins.Count : 0;
            }
        }

        // A deep copy, not the live lists: PersistenceService.Save walks this while a click can be
        // mutating them.
        public Dictionary<int, List<DismissedPin>> Snapshot()
        {
            lock (this.stateLock)
            {
                return this.pinsByAchievement.ToDictionary(
                    kv => kv.Key,
                    kv => kv.Value.Select(p => new DismissedPin { MapId = p.MapId, X = p.X, Z = p.Z }).ToList());
            }
        }

        public void Load(IPersistenceService persistenceService)
        {
            var storage = persistenceService.Get();

            lock (this.stateLock)
            {
                foreach (var entry in storage.DismissedPins ?? new Dictionary<int, List<DismissedPin>>())
                {
                    this.pinsByAchievement[entry.Key] = entry.Value.Select(p => new DismissedPin { MapId = p.MapId, X = p.X, Z = p.Z }).ToList();
                }

                this.logger.Info($"DismissedPinService: loaded dismissed pins for {this.pinsByAchievement.Count} achievement(s).");
            }
        }
    }
}
