using System;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using Wisp.Interfaces;
using Wisp.Models;

namespace Wisp.Guide
{
    // Owns the in-world wisp: decides whether it should exist and which objective it leads to, and adds or
    // removes the entity from Blish's world. Driven once per frame from Module.Update (main thread); the
    // objective lookup runs at a few Hz, the entity itself moves every frame.
    public sealed class WispGuideService : IWispGuideService, IDisposable
    {
        private const double RefreshSeconds = 0.25;
        private const string IconFile = "corner_icon_active.png";

        private readonly INearestObjectiveService nearestObjectiveService;
        private readonly IAchievementTrackerService trackerService;
        private readonly IAchievementService achievementService;
        private readonly ICurrentMapService currentMapService;
        private readonly IObjectiveHintService objectiveHintService;
        private readonly ITextureService textureService;
        private readonly SettingEntry<bool> followNearest;
        private readonly SettingEntry<PositionSource> positionSource;
        private readonly SettingEntry<int> smoothingMs;
        private readonly Logger logger;

        private WispGuideEntity entity;
        private double sinceRefresh = RefreshSeconds;
        private int? activeAchievementId;
        private int lastMapId = -1;
        private bool disposed;

        public WispGuideService(
            INearestObjectiveService nearestObjectiveService,
            IAchievementTrackerService trackerService,
            IAchievementService achievementService,
            ICurrentMapService currentMapService,
            IObjectiveHintService objectiveHintService,
            ITextureService textureService,
            SettingEntry<bool> followNearest,
            SettingEntry<PositionSource> positionSource,
            SettingEntry<int> smoothingMs,
            Logger logger)
        {
            this.nearestObjectiveService = nearestObjectiveService;
            this.trackerService = trackerService;
            this.achievementService = achievementService;
            this.currentMapService = currentMapService;
            this.objectiveHintService = objectiveHintService;
            this.textureService = textureService;
            this.followNearest = followNearest;
            this.positionSource = positionSource;
            this.smoothingMs = smoothingMs;
            this.logger = logger;

            this.trackerService.AchievementUntracked += this.TrackerService_AchievementUntracked;
        }

        public event Action Changed;

        public int? ActiveAchievementId => this.activeAchievementId;

        public bool IsActive(int achievementId) => this.activeAchievementId == achievementId;

        public void Toggle(int achievementId)
        {
            this.activeAchievementId = this.activeAchievementId == achievementId ? (int?)null : achievementId;
            this.sinceRefresh = RefreshSeconds; // resolve on the next frame, not up to 0.25 s later
            this.Changed?.Invoke();
        }

        public void Stop()
        {
            if (this.activeAchievementId is null)
            {
                return;
            }

            this.activeAchievementId = null;
            this.Changed?.Invoke();
        }

        // Called every frame by the module.
        public void Update(GameTime gameTime)
        {
            if (this.disposed)
            {
                return;
            }

            var wanted = this.activeAchievementId != null || (this.followNearest != null && this.followNearest.Value);
            if (!wanted)
            {
                this.RemoveEntity();
                return;
            }

            this.sinceRefresh += gameTime.ElapsedGameTime.TotalSeconds;
            if (this.sinceRefresh < RefreshSeconds)
            {
                return;
            }

            this.sinceRefresh = 0;

            if (!GameService.Gw2Mumble.IsAvailable)
            {
                return;
            }

            var target = this.ResolveTarget(GameService.Gw2Mumble.PlayerCharacter.Position);

            if (target is null)
            {
                this.entity?.ClearTarget();
                return;
            }

            var mapId = this.currentMapService.MapId;
            if (mapId != this.lastMapId)
            {
                this.lastMapId = mapId;
                this.entity?.NotifyMapChanged();
            }

            if (this.entity is null)
            {
                this.entity = new WispGuideEntity(this.textureService.GetRefTexture(IconFile), this.positionSource, this.smoothingMs);
                GameService.Graphics.World.AddEntity(this.entity);
                this.logger.Info("Wisp guide: entity added");
            }

            this.entity.SetTarget(target.Position, target.Precision == ObjectivePrecision.Exact);
        }

        public void Dispose()
        {
            if (this.disposed)
            {
                return;
            }

            this.disposed = true;
            this.trackerService.AchievementUntracked -= this.TrackerService_AchievementUntracked;
            this.RemoveEntity();
            this.Changed = null;
        }

        // The row icon wins while active; otherwise the nearest across every tracked, unlocked item.
        private RemainingObjective ResolveTarget(Vector3 player)
        {
            var mapId = this.currentMapService.MapId;

            if (this.activeAchievementId is int active)
            {
                return this.TopFor(active, mapId, player);
            }

            RemainingObjective best = null;
            foreach (var id in this.trackerService.ActiveAchievements.ToList())
            {
                var top = this.TopFor(id, mapId, player);
                if (top != null && (best is null || top.DistanceMetres < best.DistanceMetres))
                {
                    best = top;
                }
            }

            return best;
        }

        // The item's nearest remaining objective on this map -- the same one its Target List row names --
        // or null when there is nothing to lead to: the account's data has not landed, the item is locked, a
        // parent's hint replaces the line, nothing remains, or the objective is an area with no spot.
        private RemainingObjective TopFor(int achievementId, int mapId, Vector3 player)
        {
            if (this.achievementService.PlayerAchievements is null || this.achievementService.IsLocked(achievementId, out _))
            {
                return null;
            }

            if (this.achievementService.AchievementsById.TryGetValue(achievementId, out var entry) && this.objectiveHintService.Meta(entry) != null)
            {
                return null;
            }

            var remaining = this.nearestObjectiveService.GetRemaining(achievementId, mapId, player);
            var top = remaining.Count > 0 ? remaining[0] : null;
            return top != null && top.Precision != ObjectivePrecision.Area ? top : null;
        }

        private void RemoveEntity()
        {
            if (this.entity is null)
            {
                return;
            }

            // Retire first: it stops drawing and disposes the GPU effect now (this runs on the game thread).
            this.entity.Retire();
            GameService.Graphics.World.RemoveEntity(this.entity);
            this.entity = null;
            this.logger.Info("Wisp guide: entity removed");
        }

        private void TrackerService_AchievementUntracked(int achievementId)
        {
            if (this.activeAchievementId == achievementId)
            {
                this.Stop();
            }
        }
    }
}
