using Blish_HUD;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.WikiData.Achievement;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    public class ObjectiveHintService : IObjectiveHintService
    {
        private const int MaxNamesInTooltip = 8;

        private readonly IAchievementService achievementService;
        private readonly IBitAlignmentService bitAlignmentService;
        private readonly INearestObjectiveService nearestObjectiveService;
        private readonly IWikiLocationService wikiLocationService;
        private readonly IWikiSubpageDataService wikiSubpageDataService;
        private readonly IMarkerPackIndexService markerPackIndexService;
        private readonly ICurrentMapService currentMapService;
        private readonly MapCatalogService mapCatalogService;
        private readonly IStoryService storyService;

        // Which achievements are parents doesn't change while the achievement list and categories don't,
        // so it is worked out once each. Under the lock: Warm runs off the main thread.
        private readonly object childIdsLock = new object();
        private readonly Dictionary<int, int[]> childIdsByParent = new Dictionary<int, int[]>();
        private object indexedAchievements;
        private object indexedCategories;
        private IReadOnlyDictionary<string, List<int>> idsByName;
        private Dictionary<int, int> categoryByAchievementId;

        public ObjectiveHintService(IAchievementService achievementService, IBitAlignmentService bitAlignmentService, INearestObjectiveService nearestObjectiveService, IWikiLocationService wikiLocationService, IWikiSubpageDataService wikiSubpageDataService, IMarkerPackIndexService markerPackIndexService, ICurrentMapService currentMapService, MapCatalogService mapCatalogService, IStoryService storyService)
        {
            this.achievementService = achievementService;
            this.bitAlignmentService = bitAlignmentService;
            this.nearestObjectiveService = nearestObjectiveService;
            this.wikiLocationService = wikiLocationService;
            this.wikiSubpageDataService = wikiSubpageDataService;
            this.markerPackIndexService = markerPackIndexService;
            this.currentMapService = currentMapService;
            this.mapCatalogService = mapCatalogService;
            this.storyService = storyService;

            // How many a parent needs comes from the API when the account has no record of it: fetched once
            // for all parents, so cards built later have the number.
            // The event comes off the main thread, so the children are matched again here, not in the first refresh after it.
            this.achievementService.ApiAchievementsLoaded += () =>
            {
                this.Warm();
                GameService.Overlay.QueueMainThreadUpdate(_ => this.PrefetchParents());
            };
        }

        public void Warm()
        {
            foreach (var achievement in this.achievementService.Achievements ?? Array.Empty<AchievementTableEntry>())
            {
                _ = this.ChildIds(achievement);
            }
        }

        public event Action ParentsLoaded;

        public IReadOnlyList<int> ChildIdsOf(int achievementId)
        {
            if (!this.achievementService.AchievementsById.TryGetValue(achievementId, out var achievement))
            {
                return null;
            }

            var childIds = this.ChildIds(achievement);

            if (childIds is null || !this.TryGetRequired(achievementId, childIds.Length, out _))
            {
                return null;
            }

            return childIds.Where(id => id >= 0 && this.achievementService.AchievementsById.ContainsKey(id)).Distinct().ToList();
        }

        private async void PrefetchParents()
        {
            var parents = this.achievementService.Achievements?.Where(a => this.ChildIds(a) != null).Select(a => a.Id).ToList();

            if (parents != null)
            {
                try
                {
                    _ = await this.bitAlignmentService.GetAchievementsAsync(parents);
                    this.ParentsLoaded?.Invoke();
                }
                catch (OperationCanceledException)
                {
                    // Module was disabled while the fetch was in flight.
                }
            }
        }

        public MetaInfo Meta(AchievementTableEntry achievement)
        {
            var childIds = this.ChildIds(achievement);

            if (childIds is null)
            {
                return null;
            }

            // Row -> API bit, so a step the parent has counted lands on the right child.
            _ = this.bitAlignmentService.PrefetchAsync(achievement.Id, achievement);

            var children = new List<(AchievementTableEntry Achievement, bool Done)>();
            var listed = new HashSet<int>();
            var doneRows = 0;

            for (var row = 0; row < childIds.Length; row++)
            {
                var done = this.achievementService.HasFinishedAchievementBit(achievement.Id, row);

                if (childIds[row] >= 0 && this.achievementService.AchievementsById.TryGetValue(childIds[row], out var child))
                {
                    done = done || this.achievementService.HasFinishedAchievement(child.Id);

                    // Two rows can name the same child; list it once.
                    if (listed.Add(child.Id))
                    {
                        children.Add((child, done));
                    }
                }

                if (done)
                {
                    doneRows++;
                }
            }

            if (!this.TryGetRequired(achievement.Id, childIds.Length, out var required))
            {
                return null;
            }

            this.achievementService.PlayerAchievementsById.TryGetValue(achievement.Id, out var record);
            var remaining = required > 0 ? MetaAchievements.Remaining(required, record?.Current ?? 0, doneRows) : (int?)null;
            return new MetaInfo(children.OrderBy(c => c.Done).ToList(), remaining);
        }

        // How many children the parent needs (0 while unknown). False when what it counts isn't its rows.
        private bool TryGetRequired(int achievementId, int rowCount, out int required)
        {
            // The parent may need fewer than all of them ("any 20 of 30"): only its own count says so.
            this.achievementService.PlayerAchievementsById.TryGetValue(achievementId, out var record);
            required = record?.Max ?? 0;

            if (this.bitAlignmentService.TryGetCachedAchievement(achievementId, out var api))
            {
                // Item bits mean it counts items that happen to share achievements' names.
                if (api.Bits != null && api.Bits.Any(b => !(b is Gw2Sharp.WebApi.V2.Models.AchievementTextBit)))
                {
                    return false;
                }

                if (required <= 0)
                {
                    required = api.Tiers?.LastOrDefault()?.Count ?? 0;
                }
            }

            // Needing more than it lists means it is counting something else.
            return required <= rowCount;
        }

        public ObjectiveHint Describe(AchievementTableEntry achievement, int mapId, int? bit = null)
        {
            if (this.achievementService.HasFinishedAchievement(achievement.Id))
            {
                return new ObjectiveHint(string.Empty);
            }

            if (this.achievementService.PlayerAchievements is null)
            {
                return new ObjectiveHint(this.achievementService.ApiStatus == AchievementApiStatus.Loading ? "loading progress…" : "progress unavailable");
            }

            var meta = bit is null ? this.Meta(achievement) : null;

            if (meta != null)
            {
                var open = meta.Children.Where(c => !c.Done).Select(c => c.Achievement.Name.Trim()).ToList();
                var names = string.Join("\n", open.Take(MaxNamesInTooltip));

                if (open.Count > MaxNamesInTooltip)
                {
                    names += $"\n(+{open.Count - MaxNamesInTooltip} more)";
                }

                return new ObjectiveHint(
                    meta.Remaining is null ? "Complete its achievements"
                        : meta.Remaining == 0 ? "All required achievements done"
                        : MetaAchievements.Describe(meta.Remaining.Value),
                    names.Length == 0 ? null : names);
            }

            if (bit is null && this.nearestObjectiveService.GetGuidance(achievement.Id, mapId).Tier == GuidanceTier.Area)
            {
                return new ObjectiveHint("somewhere on this map");
            }

            // One step whose only location is this map's own name: the guidance check above covers whole
            // achievements only.
            if (bit.HasValue && this.currentMapService.TryGetMapName(mapId, out var here)
                && this.wikiLocationService.GetRemainingEverywhere(achievement.Id).Any(r => r.Bit == bit.Value && !r.Continent.HasValue
                    && r.PlaceNames != null && r.PlaceNames.Contains(here, System.StringComparer.OrdinalIgnoreCase)))
            {
                return new ObjectiveHint("somewhere on this map");
            }

            // 0.8.2: a story instance's achievement is got in the instance, whatever other maps the wiki names.
            var instanceHint = this.InstanceHint(achievement.Id, mapId);

            if (instanceHint != null)
            {
                return new ObjectiveHint(instanceHint);
            }

            var maps = this.mapCatalogService.Maps;

            if (maps is null)
            {
                this.mapCatalogService.RetryIfFailed();

                if (this.nearestObjectiveService.HasAnyObjectives(achievement.Id))
                {
                    return new ObjectiveHint(this.mapCatalogService.Failed ? "map names unavailable" : "loading map names…");
                }
            }
            else
            {
                var points = this.nearestObjectiveService.RemainingEverywhere(achievement.Id, maps)
                    .Where(p => bit is null || p.Bit == bit.Value);
                this.currentMapService.TryGetMapName(mapId, out var mapName);
                var byId = this.mapCatalogService.ById;
                var ranked = MapPoints.Rank(points, id => byId.TryGetValue(id, out var map) ? map : null, mapId, mapName);

                if (ranked.Count > 0)
                {
                    return new ObjectiveHint(MapPoints.GoTo(ranked), ranked.Count > 1 ? MapPoints.Tooltip(ranked) : null);
                }
            }

            if (!this.markerPackIndexService.Ready || this.wikiSubpageDataService.ByLink.Count == 0)
            {
                return new ObjectiveHint("loading map points…");
            }

            return new ObjectiveHint("no map points known");
        }

        public string InstanceHint(int achievementId, int mapId)
        {
            this.currentMapService.TryGetMapName(mapId, out var mapName);
            return StoryInstances.GoTo(this.storyService.Instances, achievementId, mapName);
        }

        private int[] ChildIds(AchievementTableEntry achievement)
        {
            lock (this.childIdsLock)
            {
                return this.ChildIdsLocked(achievement);
            }
        }

        private int[] ChildIdsLocked(AchievementTableEntry achievement)
        {
            var achievements = this.achievementService.Achievements;
            var categories = this.achievementService.AchievementCategories;

            if (achievements is null)
            {
                return null;
            }

            if (!ReferenceEquals(achievements, this.indexedAchievements) || !ReferenceEquals(categories, this.indexedCategories))
            {
                // The names take the longest, and the categories arrive later than they do.
                if (!ReferenceEquals(achievements, this.indexedAchievements))
                {
                    this.idsByName = MetaAchievements.IndexNames(achievements.Select(a => (a.Id, a.Name)));
                }

                this.indexedAchievements = achievements;
                this.indexedCategories = categories;
                this.childIdsByParent.Clear();
                this.categoryByAchievementId = new Dictionary<int, int>();

                foreach (var category in categories ?? Enumerable.Empty<Gw2Sharp.WebApi.V2.Models.AchievementCategory>())
                {
                    foreach (var id in category.Achievements)
                    {
                        this.categoryByAchievementId[id] = category.Id;
                    }
                }
            }

            if (this.childIdsByParent.TryGetValue(achievement.Id, out var cached))
            {
                return cached;
            }

            List<(string Name, int ItemId, string Link)> rows = null;

            switch (achievement.Description)
            {
                case CollectionDescription collection:
                    rows = collection.EntryList.Select(e => (e.DisplayName, e.Id, e.Link)).ToList();
                    break;
                case ObjectivesDescription objectives:
                    rows = objectives.EntryList.Select(e => (e.DisplayName, 0, e.Link)).ToList();
                    break;
            }

            var childIds = rows is null
                ? null
                : MetaAchievements.Match(achievement.Id, rows, this.idsByName, this.achievementService.AchievementsById.ContainsKey, id => this.categoryByAchievementId.TryGetValue(id, out var category) ? category : (int?)null);

            this.childIdsByParent[achievement.Id] = childIds;
            return childIds;
        }
    }
}
