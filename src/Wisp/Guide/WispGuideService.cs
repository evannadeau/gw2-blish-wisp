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

        private readonly INearestObjectiveService nearestObjectiveService;
        private readonly IAchievementTrackerService trackerService;
        private readonly IAchievementService achievementService;
        private readonly ICurrentMapService currentMapService;
        private readonly IObjectiveHintService objectiveHintService;
        private readonly ITextureService textureService;
        private readonly SettingEntry<bool> followNearest;
        private readonly SettingEntry<GuideStyle> style;
        private readonly SettingEntry<int> screenBoxPct;
        private readonly SettingEntry<int> screenSpritePct;
        private readonly SettingEntry<int> screenOffsetX;
        private readonly SettingEntry<int> screenOffsetY;
        private readonly SettingEntry<bool> screenDiagnostics;
        private readonly SettingEntry<bool> hideInCombat;
        private readonly SettingEntry<WispLayer> layer;
        private readonly SettingEntry<WispTrailing> trailing;
        private readonly SettingEntry<int> worldSizePct;
        private readonly SettingEntry<int> frontMetres;
        private readonly SettingEntry<int> backMetres;
        private WispArt art;
        private readonly Logger logger;

        private WispGuideEntity entity;
        private ScreenWispControl screenWisp;
        private readonly LiveHold liveHold = new LiveHold();
        private bool lastScreenStyle;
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
            SettingEntry<GuideStyle> style,
            SettingEntry<int> screenBoxPct,
            SettingEntry<int> screenSpritePct,
            SettingEntry<int> screenOffsetX,
            SettingEntry<int> screenOffsetY,
            SettingEntry<bool> screenDiagnostics,
            Logger logger,
            SettingEntry<bool> hideInCombat,
            SettingEntry<WispLayer> layer,
            SettingEntry<WispTrailing> trailing,
            SettingEntry<int> worldSizePct,
            SettingEntry<int> frontMetres,
            SettingEntry<int> backMetres)
        {
            this.nearestObjectiveService = nearestObjectiveService;
            this.trackerService = trackerService;
            this.achievementService = achievementService;
            this.currentMapService = currentMapService;
            this.objectiveHintService = objectiveHintService;
            this.textureService = textureService;
            this.followNearest = followNearest;
            this.style = style;
            this.screenBoxPct = screenBoxPct;
            this.screenSpritePct = screenSpritePct;
            this.screenOffsetX = screenOffsetX;
            this.screenOffsetY = screenOffsetY;
            this.screenDiagnostics = screenDiagnostics;
            this.logger = logger;
            this.hideInCombat = hideInCombat;
            this.layer = layer;
            this.trailing = trailing;
            this.worldSizePct = worldSizePct;
            this.frontMetres = frontMetres;
            this.backMetres = backMetres;

            this.trackerService.AchievementUntracked += this.TrackerService_AchievementUntracked;
        }

        public event Action Changed;

        // 0.31.0: the achievement the wisp leads to right now, and whether it's the 3D one. Null while there's no wisp to follow.
        public (int AchievementId, bool World)? Guiding { get; private set; }

        // 0.32.0: whether the 3D wisp can show: live positions, or a drop shorter than LiveHold's.
        public bool Live { get; private set; }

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

        // Loaded with the first wisp shown.
        private WispArt Art => this.art ?? (this.art = new WispArt(this.textureService));

        // Called every frame by the module.
        public void Update(GameTime gameTime)
        {
            if (this.disposed)
            {
                return;
            }

            // Every frame, wisp or no wisp, so that how long live positions have been gone is always known.
            var live = this.Live = this.liveHold.Update(LiveCamera.IsLive, gameTime.ElapsedGameTime.TotalSeconds);

            var wanted = this.activeAchievementId != null || (this.followNearest != null && this.followNearest.Value);
            if (!wanted)
            {
                this.Guiding = null;
                this.RemoveEntity();
                this.RemoveScreenWisp();
                return;
            }

            // 0.12.8: "Hide the guide wisp in combat" only hides it (both styles): the active row-icon target and the
            // follow-nearest setting are left alone, so it comes straight back to the same target afterwards.
            if (this.hideInCombat != null && GameService.Gw2Mumble.IsAvailable && Wisp.Services.CombatRule.ShouldHide(this.hideInCombat.Value, GameService.Gw2Mumble.PlayerCharacter.IsInCombat))
            {
                this.Guiding = null;
                this.RemoveEntity();
                this.RemoveScreenWisp();
                this.sinceRefresh = RefreshSeconds; // resolve on the first frame after combat
                return;
            }

            // Only one style is ever active: the setting is read every frame, so a switch takes effect now.
            // 0.17.5: World needs live positions; without them it is the 2D wisp, because the 3D one would jitter.
            var screenStyle = !live || (this.style != null && this.style.Value == GuideStyle.Screen);
            if (screenStyle != this.lastScreenStyle)
            {
                this.lastScreenStyle = screenStyle;
                this.sinceRefresh = RefreshSeconds; // show the other one on this frame, not up to 0.25 s later
            }

            if (screenStyle)
            {
                this.RemoveEntity();
            }
            else
            {
                this.RemoveScreenWisp();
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

            var target = this.ResolveTarget(GameService.Gw2Mumble.PlayerCharacter.Position, out var targetId);
            this.Guiding = target is null ? ((int, bool)?)null : (targetId, !screenStyle);

            if (target is null)
            {
                this.entity?.ClearTarget();
                this.screenWisp?.ClearTarget();
                return;
            }

            var mapId = this.currentMapService.MapId;
            if (mapId != this.lastMapId)
            {
                this.lastMapId = mapId;
                this.entity?.NotifyMapChanged();
                this.screenWisp?.NotifyMapChanged();
            }

            if (screenStyle)
            {
                if (this.screenWisp is null)
                {
                    this.screenWisp = new ScreenWispControl(this.Art, this.screenBoxPct, this.screenSpritePct, this.screenOffsetX, this.screenOffsetY, this.screenDiagnostics);
                    this.logger.Info("Wisp guide: screen wisp added");
                }

                this.screenWisp.SetTarget(target.Position, target.Precision == ObjectivePrecision.Exact);
                return;
            }

            if (this.entity is null)
            {
                this.entity = new WispGuideEntity(this.Art, this.layer, this.trailing, this.worldSizePct, this.frontMetres, this.backMetres);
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
            this.RemoveScreenWisp();
            this.Changed = null;
        }

        // The row icon wins while active; otherwise the nearest across every tracked, unlocked item.
        private RemainingObjective ResolveTarget(Vector3 player, out int achievementId)
        {
            achievementId = 0;
            var mapId = this.currentMapService.MapId;

            if (this.activeAchievementId is int active)
            {
                achievementId = active;
                return this.TopFor(active, mapId, player);
            }

            RemainingObjective best = null;
            foreach (var id in this.trackerService.ActiveAchievements.ToList())
            {
                var top = this.TopFor(id, mapId, player);
                if (top != null && (best is null || top.DistanceMetres < best.DistanceMetres))
                {
                    best = top;
                    achievementId = id;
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

        private void RemoveScreenWisp()
        {
            if (this.screenWisp is null)
            {
                return;
            }

            this.screenWisp.Dispose();
            this.screenWisp = null;
            this.logger.Info("Wisp guide: screen wisp removed");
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
