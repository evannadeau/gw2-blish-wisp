using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Models.Markers;
using Wisp.WikiData.Achievement;
using Blish_HUD;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // Phase 17: "what's left, nearest first, and the waypoint to take" for one tracked achievement on the
    // current map. No cache -- one route's objectives is a few hundred points at most, cheap to walk.
    public class NearestObjectiveService : INearestObjectiveService
    {
        // How much closer a waypoint has to land you before it's worth suggesting at all.
        private const float WaypointWorthTakingMarginMetres = 150f;

        private readonly IMarkerPackIndexService markerPackIndexService;
        private readonly IAchievementService achievementService;
        private readonly IBitAlignmentService bitAlignmentService;
        private readonly IWikiLocationService wikiLocationService;
        private readonly ICurrentMapService currentMapService;
        private readonly IDismissedPinService dismissedPinService;
        private readonly IGatheredPinService gatheredPinService;
        private readonly IStepPlacesService stepPlacesService;
        private readonly MapCatalogService mapCatalogService;
        private readonly Logger logger;

        // For the map list last asked about; that list is fetched once a session.
        private volatile MapLookup mapLookup;

        public NearestObjectiveService(IMarkerPackIndexService markerPackIndexService, IAchievementService achievementService, IBitAlignmentService bitAlignmentService, IWikiLocationService wikiLocationService, ICurrentMapService currentMapService, IDismissedPinService dismissedPinService, IGatheredPinService gatheredPinService, IStepPlacesService stepPlacesService, MapCatalogService mapCatalogService, Logger logger)
        {
            this.dismissedPinService = dismissedPinService;
            this.currentMapService = currentMapService;
            this.gatheredPinService = gatheredPinService;
            this.stepPlacesService = stepPlacesService;
            this.mapCatalogService = mapCatalogService;
            this.logger = logger;
            this.markerPackIndexService = markerPackIndexService;
            this.achievementService = achievementService;
            this.bitAlignmentService = bitAlignmentService;
            this.wikiLocationService = wikiLocationService;
        }

        public IReadOnlyList<RemainingObjective> GetRemaining(int achievementId, int mapId, Vector3 player)
        {
            // No pack route is no longer the end of the story -- Phase 28's wiki coordinates can cover an
            // achievement no pack tags, which is the whole point of them.
            _ = this.markerPackIndexService.TryGet(achievementId, out var route);

            // The nearest of each step first, and only then the names: a trail is hundreds of points that all belong to one step.
            var nearestByBit = new Dictionary<int, (AchievementObjective Objective, float Distance)>();
            (AchievementObjective Objective, float Distance)? nearestUntagged = null;

            foreach (var objective in this.RemainingOnMap(route, achievementId, mapId))
            {
                var distance = ObjectiveGeometry.DistanceMetres(player, objective);

                // Untagged (no achievementbit) objectives pool into one entry named after the achievement
                // itself, rather than one per marker.
                if (objective.Bit < 0)
                {
                    if (nearestUntagged is null || distance < nearestUntagged.Value.Distance)
                    {
                        nearestUntagged = (objective, distance);
                    }

                    continue;
                }

                if (!nearestByBit.TryGetValue(objective.Bit, out var existing) || distance < existing.Distance)
                {
                    nearestByBit[objective.Bit] = (objective, distance);
                }
            }

            var result = new List<RemainingObjective>();

            foreach (var step in nearestByBit)
            {
                var row = this.bitAlignmentService.MapBitToRow(achievementId, step.Key);
                var rowDisplayName = this.GetRowDisplayName(achievementId, row);

                // The achievement panel lists these steps in the same row order -- prefixing the number
                // (1-based, matching how the panel reads) is what actually lets you match "the step I
                // just did" against the tooltip's list of similar-sounding remaining steps.
                var name = rowDisplayName != null ? $"{row + 1}. {rowDisplayName}" : $"objective #{step.Key}";
                result.Add(ToRemaining(step.Value.Objective, step.Value.Distance, step.Key, row, name));
            }

            if (nearestUntagged != null)
            {
                result.Add(ToRemaining(nearestUntagged.Value.Objective, nearestUntagged.Value.Distance, -1, -1, this.GetAchievementName(achievementId)));
            }

            return result.Count < 2 ? result : result.OrderBy(r => r.DistanceMetres).ToList();
        }

        private static RemainingObjective ToRemaining(AchievementObjective objective, float distance, int bit, int row, string name)
            => new RemainingObjective
            {
                Bit = bit,
                Row = row,
                Name = name,
                DistanceMetres = distance,
                Namespace = objective.Namespace,
                IsTrail = objective.IsTrail,
                Waypoint = objective.Waypoint,
                GroundDistanceOnly = objective.HeightUnknown,
                AreaHint = objective.SectorName,
                Position = ObjectiveGeometry.ToWorld(objective),
                Precision = ObjectiveGeometry.PrecisionOf(objective),
            };

        public IReadOnlyList<(int MapId, int Bit, bool Strong, int Count)> RemainingEverywhere(int achievementId, IReadOnlyList<MapArea> maps)
        {
            var result = new List<(int MapId, int Bit, bool Strong, int Count)>();

            if (this.achievementService.HasFinishedAchievement(achievementId))
            {
                return result;
            }

            var lookup = this.mapLookup;

            if (lookup is null || !ReferenceEquals(lookup.Maps, maps))
            {
                this.mapLookup = lookup = new MapLookup(maps);
            }

            if (this.markerPackIndexService.TryGet(achievementId, out var route))
            {
                result.AddRange(RouteShape.Of(route).Left(this.FinishedBits(achievementId), this.UntaggedRuleFor(achievementId)));
            }

            foreach (var row in this.wikiLocationService.GetRemainingEverywhere(achievementId))
            {
                if (row.Continent.HasValue)
                {
                    var map = lookup.At(row.Continent.Value.X, row.Continent.Value.Y);

                    if (map != null)
                    {
                        result.Add((map.Id, row.Bit, true, 1));
                    }

                    continue;
                }

                // A place name only says which map when it is a map's own name (not a sector's).
                var named = lookup.Named(row.PlaceNames);

                if (named != null)
                {
                    result.Add((named.Id, row.Bit, true, 1));
                }
            }

            return result;
        }

        // Phase 26. Lives here rather than in a service of its own because it answers the same question
        // from the same data as GetRemaining -- "what's left on this map, and how well do we know it" --
        // and splitting them would put the tagged/untagged rule back in two places.
        public GuidanceInfo GetGuidance(int achievementId, int mapId)
        {
            var remainingTagged = 0;
            var hasRoute = false;
            var hasTrail = false;

            // An untagged pin that's done (UntaggedRuleFor) is not left, so a fully cleaned trail is no route (0.12.26).
            if (this.markerPackIndexService.TryGet(achievementId, out var route))
            {
                var shape = RouteShape.Of(route);
                var tally = RouteTally.Count(
                    shape.On(mapId),
                    mapId,
                    this.FinishedBits(achievementId),
                    shape.UntaggedLeft(mapId, this.UntaggedRuleFor(achievementId)));
                remainingTagged = tally.RemainingTagged;
                hasRoute = tally.HasRoute;
                hasTrail = tally.HasTrail;
            }

            // Tagged wins whenever anything tagged is actually left; once it's all done, an untagged
            // route on the same map is still worth saying so, because there may be more to walk.
            if (remainingTagged > 0)
            {
                return new GuidanceInfo { Tier = GuidanceTier.Tagged, RemainingTagged = remainingTagged, HasRoute = hasRoute, HasTrail = hasTrail };
            }

            // Phase 28: a wiki coordinate outranks an untagged route, because it knows which step it
            // belongs to and therefore goes away when that step is done. Phase 29 extends this to a
            // sector-centroid match -- GetRemainingOnMap covers both, so this check is unchanged.
            if (this.wikiLocationService.GetRemainingOnMap(achievementId, mapId).Count > 0)
            {
                return new GuidanceInfo { Tier = GuidanceTier.Coordinate, HasRoute = hasRoute, HasTrail = hasTrail };
            }

            if (hasRoute)
            {
                return new GuidanceInfo { Tier = GuidanceTier.Route, HasRoute = true, HasTrail = hasTrail };
            }

            // Phase 29: nothing resolved to a coordinate, but a remaining row still names this map's own
            // zone -- somewhere to go, no distance to count down. Checked last: Route (an actual drawn
            // trail or markers) outranks a bare area name, per GuidanceTier's ordering.
            return this.wikiLocationService.HasAreaOnlyRemaining(achievementId, mapId)
                ? new GuidanceInfo { Tier = GuidanceTier.Area }
                : GuidanceInfo.None;
        }

        public bool? IsDoneOn(int achievementId, int mapId)
        {
            if (!this.markerPackIndexService.TryGet(achievementId, out var route))
            {
                return false;
            }

            var stepOrderKnown = this.bitAlignmentService.TryGetRowToBit(achievementId, out _);

            if (!stepOrderKnown && this.achievementService.AchievementsById.TryGetValue(achievementId, out var achievement))
            {
                _ = this.bitAlignmentService.PrefetchAsync(achievementId, achievement);
            }

            return new DoneOnMapRule
            {
                HasRouteHere = RouteShape.Of(route).On(mapId).Count > 0,
                AchievementDone = this.achievementService.PlayerAchievementsById.TryGetValue(achievementId, out var progress) && progress.Done,
                EveryStepDone = this.achievementService.HasFinishedAchievement(achievementId),
                HasWikiSteps = this.wikiLocationService.HasAnyLocations(achievementId),
                StepOrderKnown = stepOrderKnown,
                MapKnown = this.currentMapService.TryGetMapName(mapId, out _) && this.currentMapService.TryGetSectors(mapId, out _),
                ProgressKnown = this.achievementService.HasProgress,
                Guidance = () => this.GetGuidance(achievementId, mapId).Tier,
            }.Answer;
        }

        // Phase 28 gave objectives a second source but left the Track window still asking the marker-pack
        // index directly, so a wiki-only achievement (Master of Ceremonies on Grothmar Valley) got the
        // guidance badge but no "Next:" line at all -- the panel simply never built one.
        public bool HasAnyObjectives(int achievementId)
            => this.markerPackIndexService.TryGet(achievementId, out _) || this.wikiLocationService.HasAnyLocations(achievementId);

        public bool DropNearestUntagged(int achievementId, int mapId, Vector3 player)
        {
            _ = this.markerPackIndexService.TryGet(achievementId, out var route);
            var nearest = RouteAt.Nearest(player, this.UntaggedLeft(route, achievementId, mapId));

            if (nearest is null)
            {
                return false;
            }

            this.dismissedPinService.Dismiss(achievementId, DismissedPinService.Entries(new[] { nearest }, step: null));
            return true;
        }

        public RouteKind UntaggedHere(int achievementId, int mapId, Vector3 player)
            => RouteAt.KindOf(this.PiecesHere(achievementId, mapId, player));

        public bool DropUntaggedHere(int achievementId, int mapId, Vector3 player, int step)
        {
            var here = this.PiecesHere(achievementId, mapId, player);
            this.dismissedPinService.Dismiss(achievementId, DismissedPinService.Entries(here, step));
            return here.Count > 0;
        }

        public bool HasDropped(int achievementId, int step)
        {
            var dropped = this.dismissedPinService.ForStep(achievementId, step);

            return dropped.Count > 0
                && this.markerPackIndexService.TryGet(achievementId, out var route)
                && RouteShape.Of(route).Untagged.Any(piece => dropped.Any(d => DismissedPinService.Matches(d, piece)));
        }

        public bool IsAtDropped(int achievementId, int mapId, Vector3 player, int step)
        {
            var dropped = this.dismissedPinService.ForStep(achievementId, step);

            return dropped.Count > 0
                && this.markerPackIndexService.TryGet(achievementId, out var route)
                && RouteShape.Of(route).Untagged.Any(piece => piece.Points[0].MapId == mapId && dropped.Any(d => DismissedPinService.Matches(d, piece)) && RouteAt.IsAt(player, piece));
        }

        private IReadOnlyList<RoutePiece> PiecesHere(int achievementId, int mapId, Vector3 player)
        {
            _ = this.markerPackIndexService.TryGet(achievementId, out var route);
            return RouteAt.Here(player, this.UntaggedLeft(route, achievementId, mapId));
        }

        // What's left of the unlabelled points on a map, whether or not something better outranks them there.
        private IEnumerable<(RoutePiece Piece, IReadOnlyList<AchievementObjective> Left)> UntaggedLeft(AchievementRoute route, int achievementId, int mapId)
            => route is null || this.achievementService.HasFinishedAchievement(achievementId)
                ? Enumerable.Empty<(RoutePiece, IReadOnlyList<AchievementObjective>)>()
                : RouteShape.Of(route).UntaggedLeft(mapId, this.UntaggedRuleFor(achievementId));

        // The one answer to "is this unlabelled point done", for everything in here. For one pass, not to keep.
        private UntaggedRule UntaggedRuleFor(int achievementId)
            => new UntaggedRule
            {
                MapFinished = mapId => this.IsMapFinished(achievementId, mapId),
                Areas = mapId => this.wikiLocationService.GetStepAreas(achievementId, mapId),
                AnyDismissed = this.dismissedPinService.Count(achievementId) > 0,
                PinDone = pin => this.IsPinDone(achievementId, pin),
                TrailDropped = trail => this.dismissedPinService.IsTrailDropped(achievementId, trail),
            };

        // By the wiki's table, where it gives every step a public map. No for anything that isn't known (yet).
        private bool IsMapFinished(int achievementId, int mapId)
        {
            var places = this.stepPlacesService.For(achievementId);

            if (places is null || !places.HasMaps || this.mapCatalogService.ById is null || !this.mapCatalogService.ById.TryGetValue(mapId, out var map) || !map.IsPublic)
            {
                return false;
            }

            if (!this.bitAlignmentService.TryGetRowToBit(achievementId, out var rowToBit))
            {
                if (this.achievementService.AchievementsById.TryGetValue(achievementId, out var achievement))
                {
                    _ = this.bitAlignmentService.PrefetchAsync(achievementId, achievement);
                }

                return false;
            }

            return places.IsFinished(map.Name, rowToBit, this.FinishedBits(achievementId));
        }

        public IReadOnlyList<string> Waypoints(int achievementId)
            => this.markerPackIndexService.TryGet(achievementId, out var route) ? (IReadOnlyList<string>)route.Waypoints.ToList() : System.Array.Empty<string>();

        // "Which waypoint actually helps?" -- NOT "which waypoint is nearest the next objective", which is
        // what this did first and what made it look erratic in the load-test. Anchoring on one objective
        // means that in a cluster of remaining work the anchor flips between neighbours as you move, and
        // each neighbour has a different closest waypoint, so the answer jitters between waypoints that
        // are all individually correct. Worse, it happily told you to port somewhere when you were already
        // standing next to the thing.
        //
        // So: score every waypoint by how close it puts you to the NEAREST REMAINING objective, and only
        // offer one if porting there actually beats walking from where you stand. Nothing to gain is a
        // real answer, and saying so is more useful than naming a waypoint you shouldn't take.
        public WaypointSuggestion NearestWaypoint(int achievementId, int mapId, Vector3 player)
        {
            _ = this.markerPackIndexService.TryGet(achievementId, out var route);

            var remaining = this.RemainingOnMap(route, achievementId, mapId);

            if (remaining.Count == 0)
            {
                return null;
            }

            var onFoot = remaining.Min(o => ObjectiveGeometry.DistanceMetres(player, o));

            if (this.currentMapService.TryGetWaypoints(mapId, out var mapWaypoints))
            {
                MapWaypoint best = null;
                var bestDistance = float.MaxValue;

                foreach (var waypoint in mapWaypoints)
                {
                    var from = new Vector3(waypoint.World.X, waypoint.World.Y, 0f);
                    var distance = remaining.Min(o => GroundDistance(from, o));

                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = waypoint;
                    }
                }

                if (best != null)
                {
                    return new WaypointSuggestion
                    {
                        Code = best.ChatLink,
                        Name = best.Name,
                        MetresFromObjective = bestDistance,
                        // A waypoint is worth taking only if it lands you meaningfully closer than you
                        // already are. The margin stops it flickering on and off as you walk.
                        WorthTaking = bestDistance + WaypointWorthTakingMarginMetres < onFoot,
                        MetresOnFoot = onFoot,
                    };
                }
            }

            // No API answer for this map yet -- fall back to the pack's own annotations. They name a
            // waypoint per marker rather than positioning one, so there's no distance to report.
            if (route is null)
            {
                return null;
            }

            string nearestCode = null;
            var nearestPackDistance = float.MaxValue;
            var anchor = this.NearestRemainingPosition(route, achievementId, mapId, player) ?? player;

            foreach (var objective in route.Objectives)
            {
                if (objective.MapId != mapId || string.IsNullOrEmpty(objective.Waypoint))
                {
                    continue;
                }

                var distance = ObjectiveGeometry.DistanceMetres(anchor, objective);
                if (distance < nearestPackDistance)
                {
                    nearestPackDistance = distance;
                    nearestCode = objective.Waypoint;
                }
            }

            return nearestCode is null ? null : new WaypointSuggestion { Code = nearestCode, WorthTaking = true };
        }

        // Waypoints and wiki coordinates have no height, so every comparison against one is on the
        // ground plane.
        private static float GroundDistance(Vector3 from, AchievementObjective objective)
        {
            var world = ObjectiveGeometry.ToWorld(objective);
            var dx = from.X - world.X;
            var dy = from.Y - world.Y;
            return (float)System.Math.Sqrt((dx * dx) + (dy * dy));
        }

        // Where to lead on this map: the objectives that still count as "left to do", under one rule shared by the
        // Next line, the waypoint anchor and the guidance badge so they can never disagree. Of those, a step's trail only if it has
        // no marker left (RouteAt.PinsFirst, 0.33.2); the cards and Here count the trail all the same.
        //
        // Precedence, best evidence first (DECISIONS 2026-09-09, extended in Phase 28):
        //   1. bit-tagged pack markers  -- a real position AND completion data
        //   2. wiki coordinates         -- completion data (via the row->bit map) but no in-world icon
        //   3. untagged pack markers    -- a position, but nothing ever disappears as you finish
        //
        // Each level speaks only when the ones above it have nothing left to say. An untagged marker has
        // no bit to check against, so it can never disappear once done and will happily claim to be the
        // "nearest" thing left in an area you have already cleared -- found in the load-test, where an
        // untagged pack's trail sent the player back over finished ground while tagged objectives showed
        // what remained elsewhere on the map.
        private List<AchievementObjective> RemainingOnMap(AchievementRoute route, int achievementId, int mapId)
        {
            // A finished achievement has nothing left anywhere, and must never fall through to the
            // untagged fallback below -- doing so made a completed collection keep a live "Next: … 7 m"
            // line off 738 breadcrumb markers, so the panel looked like work remained (load-test
            // 2026-09-10).
            if (this.achievementService.HasFinishedAchievement(achievementId))
            {
                return new List<AchievementObjective>();
            }

            var tagged = new List<AchievementObjective>();

            if (route != null)
            {
                var finished = this.FinishedBits(achievementId);

                foreach (var objective in RouteShape.Of(route).On(mapId))
                {
                    if (objective.Bit >= 0 && !finished(objective.Bit))
                    {
                        tagged.Add(objective);
                    }
                }
            }

            var remaining = new List<AchievementObjective>(tagged);

            // A wiki coordinate for a bit a pack already tags adds nothing but a second dot on the same
            // step, so the pack wins per-bit rather than per-map.
            var taggedBits = new HashSet<int>(tagged.Select(o => o.Bit));

            foreach (var wikiObjective in this.wikiLocationService.GetRemainingOnMap(achievementId, mapId))
            {
                if (!taggedBits.Contains(wikiObjective.Bit))
                {
                    remaining.Add(wikiObjective);
                }
                else
                {
                    this.LogWikiVersusPack(achievementId, wikiObjective, tagged);
                }
            }

            // Last resort only. Note this is per *remaining* work, not per map: once everything tagged
            // here is finished, an untagged route on the same map is worth showing again, because it may
            // well cover steps the pack never tagged.
            if (remaining.Count == 0)
            {
                // Asked for even with nothing on this map at all, the usual case for most of the list, so that it's there by the time the
                // player gets to a map that has something.
                if (this.achievementService.AchievementsById.TryGetValue(achievementId, out var achievement))
                {
                    _ = this.bitAlignmentService.PrefetchAsync(achievementId, achievement);
                }

                foreach (var (_, left) in this.UntaggedLeft(route, achievementId, mapId))
                {
                    remaining.AddRange(left);
                }
            }

            return RouteAt.PinsFirst(remaining);
        }

        // Measurement, not a gate (direction-guidance design, "Precision plan" step 2): where a bit has both a
        // pack marker and a wiki coordinate, log how far apart they are on the ground, once per bit per
        // session. That gap is the real error bar for a wiki-only (GroundOnly) arrow; a typical gap over
        // about 10 m would argue for dropping the arrow for wiki positions. Nothing here changes what is shown.
        private readonly HashSet<(int AchievementId, int Bit)> loggedWikiGaps = new HashSet<(int, int)>();

        private void LogWikiVersusPack(int achievementId, AchievementObjective wikiObjective, List<AchievementObjective> tagged)
        {
            lock (this.loggedWikiGaps)
            {
                if (!this.loggedWikiGaps.Add((achievementId, wikiObjective.Bit)))
                {
                    return;
                }
            }

            var wiki = ObjectiveGeometry.ToWorld(wikiObjective);
            var nearestGap = float.MaxValue;

            foreach (var pack in tagged)
            {
                if (pack.Bit == wikiObjective.Bit)
                {
                    nearestGap = System.Math.Min(nearestGap, GroundDistance(wiki, pack));
                }
            }

            this.logger.Info($"Wisp wiki-vs-pack: achievement {achievementId} bit {wikiObjective.Bit}: wiki coordinate is {nearestGap:F1} m (ground) from the nearest pack marker");
        }

        // An unlabelled pin the player already took (Pathing's own saved "gathered" state) or dismissed in the Inspector.
        private bool IsPinDone(int achievementId, AchievementObjective pin)
            => this.dismissedPinService.IsDismissed(achievementId, pin) || this.gatheredPinService.IsGathered(pin.Guid);

        // HasFinishedBitIndex for one achievement, remembering the last answer: the points of a trail come in a row and all have the
        // same bit. For one pass over a route, not to keep.
        private System.Func<int, bool> FinishedBits(int achievementId)
        {
            var last = -1;
            var lastFinished = false;

            return bit =>
            {
                if (bit != last)
                {
                    lastFinished = this.achievementService.HasFinishedBitIndex(achievementId, bit);
                    last = bit;
                }

                return lastFinished;
            };
        }

        private Vector3? NearestRemainingPosition(AchievementRoute route, int achievementId, int mapId, Vector3 player)
        {
            Vector3? nearest = null;
            var nearestDistance = float.MaxValue;

            foreach (var objective in this.RemainingOnMap(route, achievementId, mapId))
            {
                var distance = ObjectiveGeometry.DistanceMetres(player, objective);
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = ObjectiveGeometry.ToWorld(objective);
                }
            }

            return nearest;
        }

        private string GetAchievementName(int achievementId)
            => this.achievementService.AchievementsById.TryGetValue(achievementId, out var achievement) ? achievement.Name : $"#{achievementId}";

        // Same Collection/Objective description entry lists AchievementProgress.GetRemainingCollectionText
        // walks for the row-order case -- row < 0 (unresolved bit) falls back to the "objective #<bit>" caller.
        private string GetRowDisplayName(int achievementId, int row)
        {
            if (row < 0 || !this.achievementService.AchievementsById.TryGetValue(achievementId, out var achievement))
            {
                return null;
            }

            switch (achievement.Description)
            {
                case CollectionDescription collection when row < collection.EntryList.Count:
                    return collection.EntryList[row].DisplayName;
                case ObjectivesDescription objectives when row < objectives.EntryList.Count:
                    return objectives.EntryList[row].DisplayName;
                default:
                    return null;
            }
        }
    }
}
