using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Blish_HUD;
using Wisp.Interfaces;
using Wisp.WikiData.Achievement;

namespace Wisp.Services
{
    // 0.33.2: reads achievement_tables.json (20 MB) once, off the main thread, and keeps only the maps and areas of the steps. Not
    // before something asks, so without packs it's never read.
    public class StepPlacesService : IStepPlacesService
    {
        private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(5);

        private readonly IAchievementService achievementService;
        private readonly MapCatalogService mapCatalogService;
        private readonly Logger logger;

        private volatile IReadOnlyDictionary<int, StepPlaces> byAchievement;
        private int loading;
        private long failedUtcTicks;

        public event Action Loaded;

        public StepPlacesService(IAchievementService achievementService, MapCatalogService mapCatalogService, Logger logger)
        {
            this.achievementService = achievementService;
            this.mapCatalogService = mapCatalogService;
            this.logger = logger;
        }

        public StepPlaces For(int achievementId)
        {
            var places = this.byAchievement;

            if (places is null)
            {
                this.Start();
                return null;
            }

            return places.TryGetValue(achievementId, out var found) ? found : null;
        }

        private void Start()
        {
            // The map names tell which column holds the maps.
            var maps = this.mapCatalogService.Maps;

            if (maps is null || this.achievementService.AchievementsById.Count == 0
                || DateTime.UtcNow.Ticks - Interlocked.Read(ref this.failedUtcTicks) < RetryAfter.Ticks
                || Interlocked.Exchange(ref this.loading, 1) == 1)
            {
                return;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    var stopwatch = Stopwatch.StartNew();
                    var publicMaps = new HashSet<string>(maps.Where(m => m.IsPublic && !string.IsNullOrWhiteSpace(m.Name)).Select(m => m.Name), StringComparer.OrdinalIgnoreCase);
                    var achievements = this.achievementService.AchievementsById;
                    var places = new Dictionary<int, StepPlaces>();

                    foreach (var table in await this.achievementService.ReadAchievementTablesAsync())
                    {
                        var steps = achievements.TryGetValue(table.Id, out var achievement) ? StepNames(achievement) : null;
                        var found = steps is null ? null : StepPlaces.Read(table, steps, publicMaps.Contains);

                        if (found != null)
                        {
                            places[table.Id] = found;
                        }
                    }

                    this.byAchievement = places;
                    this.logger.Info($"StepPlacesService: places for the steps of {places.Count} achievement(s), {places.Values.Count(p => p.HasMaps)} with a map for each, in {stopwatch.ElapsedMilliseconds} ms.");
                    this.Loaded?.Invoke();
                }
                catch (Exception ex)
                {
                    Interlocked.Exchange(ref this.failedUtcTicks, DateTime.UtcNow.Ticks);
                    this.logger.Warn(ex, "StepPlacesService: couldn't read the wiki tables; unlabelled points of finished steps may still count as left.");
                }
                finally
                {
                    _ = Interlocked.Exchange(ref this.loading, 0);
                }
            });
        }

        private static IReadOnlyList<string> StepNames(AchievementTableEntry achievement)
        {
            switch (achievement.Description)
            {
                case CollectionDescription collection:
                    return collection.EntryList.Select(e => e.DisplayName).ToList();
                case ObjectivesDescription objectives:
                    return objectives.EntryList.Select(e => e.DisplayName).ToList();
                default:
                    return null;
            }
        }
    }
}
