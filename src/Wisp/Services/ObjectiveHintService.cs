using Wisp.Interfaces;
using Wisp.Models;
using Wisp.WikiData.Achievement;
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

        // Which achievements are parents doesn't change while the achievement list and categories don't,
        // so it is worked out once each. Main thread only.
        private readonly Dictionary<int, int[]> childIdsByParent = new Dictionary<int, int[]>();
        private object indexedAchievements;
        private object indexedCategories;
        private IReadOnlyDictionary<string, List<int>> idsByName;
        private Dictionary<int, int> categoryByAchievementId;

        public ObjectiveHintService(IAchievementService achievementService, IBitAlignmentService bitAlignmentService, INearestObjectiveService nearestObjectiveService, IWikiLocationService wikiLocationService, IWikiSubpageDataService wikiSubpageDataService, IMarkerPackIndexService markerPackIndexService, ICurrentMapService currentMapService, MapCatalogService mapCatalogService)
        {
            this.achievementService = achievementService;
            this.bitAlignmentService = bitAlignmentService;
            this.nearestObjectiveService = nearestObjectiveService;
            this.wikiLocationService = wikiLocationService;
            this.wikiSubpageDataService = wikiSubpageDataService;
            this.markerPackIndexService = markerPackIndexService;
            this.currentMapService = currentMapService;
            this.mapCatalogService = mapCatalogService;
        }

        public MetaInfo Meta(AchievementTableEntry achievement)
        {
            var childIds = this.ChildIds(achievement);

            if (childIds is null)
            {
                return null;
            }

            var children = new List<(AchievementTableEntry Achievement, bool Done)>();
            var doneRows = 0;

            for (var row = 0; row < childIds.Length; row++)
            {
                var done = this.achievementService.HasFinishedAchievementBit(achievement.Id, row);

                if (childIds[row] >= 0 && this.achievementService.AchievementsById.TryGetValue(childIds[row], out var child))
                {
                    done = done || this.achievementService.HasFinishedAchievement(child.Id);
                    children.Add((child, done));
                }

                if (done)
                {
                    doneRows++;
                }
            }

            // The parent may need fewer than all of them ("any 20 of 30"): its own count says so.
            this.achievementService.PlayerAchievementsById.TryGetValue(achievement.Id, out var record);
            var max = record?.Max ?? 0;

            if (max <= 0)
            {
                max = this.bitAlignmentService.TryGetCachedAchievement(achievement.Id, out var api) ? api.Tiers?.LastOrDefault()?.Count ?? 0 : 0;
            }

            if (max <= 0)
            {
                max = children.Count;
            }

            return new MetaInfo(children.OrderBy(c => c.Done).ToList(), MetaAchievements.Remaining(max, record?.Current ?? 0, doneRows));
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
                    meta.Remaining == 0 ? "All required achievements done" : MetaAchievements.Describe(meta.Remaining),
                    names.Length == 0 ? null : names);
            }

            if (bit is null && this.nearestObjectiveService.GetGuidance(achievement.Id, mapId).Tier == GuidanceTier.Area)
            {
                return new ObjectiveHint("somewhere on this map");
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

        private int[] ChildIds(AchievementTableEntry achievement)
        {
            var achievements = this.achievementService.Achievements;
            var categories = this.achievementService.AchievementCategories;

            if (achievements is null)
            {
                return null;
            }

            if (!ReferenceEquals(achievements, this.indexedAchievements) || !ReferenceEquals(categories, this.indexedCategories))
            {
                this.indexedAchievements = achievements;
                this.indexedCategories = categories;
                this.childIdsByParent.Clear();
                this.idsByName = MetaAchievements.IndexNames(achievements.Select(a => (a.Id, a.Name)));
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

            List<(string Name, int ItemId)> rows = null;

            switch (achievement.Description)
            {
                case CollectionDescription collection:
                    rows = collection.EntryList.Select(e => (e.DisplayName, e.Id)).ToList();
                    break;
                case ObjectivesDescription objectives:
                    rows = objectives.EntryList.Select(e => (e.DisplayName, 0)).ToList();
                    break;
            }

            var childIds = rows is null
                ? null
                : MetaAchievements.Match(achievement.Id, rows, this.idsByName, id => this.categoryByAchievementId.TryGetValue(id, out var category) ? category : (int?)null);

            if (childIds != null)
            {
                // Row -> API bit, so a step the parent has counted lands on the right child.
                _ = this.bitAlignmentService.PrefetchAsync(achievement.Id, achievement);
            }

            this.childIdsByParent[achievement.Id] = childIds;
            return childIds;
        }
    }
}
