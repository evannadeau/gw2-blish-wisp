using Blish_HUD;
using Blish_HUD.Modules.Managers;
using Wisp.Interfaces;
using Wisp.UserInterface.Windows;
using Wisp.WikiData.Achievement;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Services
{
    // Phase 45. Owns one "default" (unpinned) InspectorWindow, reused by replacing its content on every
    // Show* call -- a pinned copy stops being the default and lives on its own, closed the normal way.
    public class InspectorWindowManager : IInspectorWindowManager
    {
        private static readonly Logger Logger = Logger.GetLogger<InspectorWindowManager>();

        private readonly GraphicsService graphicsService;
        private readonly ContentsManager contentsManager;
        private readonly IAchievementService achievementService;
        private readonly IWikiSubpageDataService wikiSubpageDataService;
        private readonly IBitAlignmentService bitAlignmentService;
        private readonly IHuntService huntService;
        private readonly INearestObjectiveService nearestObjectiveService;
        private readonly IDismissedPinService dismissedPinService;
        private readonly ICurrentMapService currentMapService;
        private readonly IFormattedLabelHtmlService formattedLabelHtmlService;
        private readonly IExternalImageService externalImageService;
        private readonly IAchievementTrackerService achievementTrackerService;
        private readonly IObjectiveHintService objectiveHintService;
        private readonly ITextureService textureService;
        private readonly System.Func<IPersistenceService> persistence;
        private readonly Blish_HUD.Settings.SettingEntry<TextSizeStep> textSize;
        private readonly Blish_HUD.Settings.SettingEntry<bool> overlay;
        private readonly Blish_HUD.Settings.SettingEntry<int> overlayOpacity;
        private readonly Blish_HUD.Settings.SettingEntry<WindowBackgroundStyle> background;
        private readonly Blish_HUD.Settings.SettingEntry<WindowHeightMode> heightMode;
        private readonly Blish_HUD.Settings.SettingEntry<bool> hideInCombat;
        private readonly IRoutePartsService routeParts;
        private readonly CharacterSwitchService characterSwitchService;
        private readonly AchievementBadges badges;
        private readonly PlayerActions playerActions;
        private readonly List<InspectorWindow> pinnedWindows = new List<InspectorWindow>();

        // ArranPell, 2026-09-13: windows Update() hid for the world-map-open rule, not by the user closing
        // them -- a window's own Hidden handler checks this before disposing, the same guard
        // the old detail-window manager used for the same reason (retired in Phase 53).
        // 0.12.8: two reasons can hold a window hidden (world map open, in combat); HideReasons keeps them apart so
        // neither brings a window back while the other still wants it hidden, and a closed window is forgotten.
        private readonly HideReasons<InspectorWindow> forciblyHidden = new HideReasons<InspectorWindow>();

        private InspectorWindow defaultWindow;
        private bool canCloseWithEscape = true;

        public InspectorWindowManager(
            GraphicsService graphicsService,
            ContentsManager contentsManager,
            IAchievementService achievementService,
            IWikiSubpageDataService wikiSubpageDataService,
            IBitAlignmentService bitAlignmentService,
            IHuntService huntService,
            INearestObjectiveService nearestObjectiveService,
            IDismissedPinService dismissedPinService,
            ICurrentMapService currentMapService,
            IFormattedLabelHtmlService formattedLabelHtmlService,
            IExternalImageService externalImageService,
            IAchievementTrackerService achievementTrackerService,
            IObjectiveHintService objectiveHintService,
            ITextureService textureService,
            System.Func<IPersistenceService> persistence = null,
            Blish_HUD.Settings.SettingEntry<TextSizeStep> textSize = null,
            Blish_HUD.Settings.SettingEntry<bool> overlay = null,
            Blish_HUD.Settings.SettingEntry<int> overlayOpacity = null,
            Blish_HUD.Settings.SettingEntry<WindowBackgroundStyle> background = null,
            Blish_HUD.Settings.SettingEntry<WindowHeightMode> heightMode = null,
            Blish_HUD.Settings.SettingEntry<bool> hideInCombat = null,
            IRoutePartsService routeParts = null,
            CharacterSwitchService characterSwitchService = null,
            AchievementBadges badges = null,
            PlayerActions playerActions = null)
        {
            this.playerActions = playerActions;
            this.characterSwitchService = characterSwitchService;
            this.badges = badges;
            this.routeParts = routeParts;
            this.background = background;
            this.heightMode = heightMode;
            this.hideInCombat = hideInCombat;
            this.overlay = overlay;
            this.overlayOpacity = overlayOpacity;
            this.persistence = persistence;
            this.textSize = textSize;
            this.objectiveHintService = objectiveHintService;
            this.textureService = textureService;
            this.graphicsService = graphicsService;
            this.contentsManager = contentsManager;
            this.achievementService = achievementService;
            this.wikiSubpageDataService = wikiSubpageDataService;
            this.bitAlignmentService = bitAlignmentService;
            this.huntService = huntService;
            this.nearestObjectiveService = nearestObjectiveService;
            this.dismissedPinService = dismissedPinService;
            this.currentMapService = currentMapService;
            this.formattedLabelHtmlService = formattedLabelHtmlService;
            this.externalImageService = externalImageService;
            this.achievementTrackerService = achievementTrackerService;
            this.achievementTrackerService.AchievementUntracked += this.Tracker_Untracked;
        }

        private AchievementTableEntry recentAchievement;
        private readonly InspectorSelection selection = new InspectorSelection();

        public bool IsShown => (this.defaultWindow != null && !this.defaultWindow.Disposed && this.defaultWindow.Visible) || this.pinnedWindows.Any(w => w.Visible);

        public bool HasRecent => this.recentAchievement != null;

        // 0.12.10: what the default Inspector shows leaves the Target List (dropped, or finished and auto-untracked):
        // it stops showing it and goes back to the placeholder, and "reopen" no longer brings it back. Pinned copies
        // keep what they show (they were pinned to keep it). The event can come from any thread.
        private void Tracker_Untracked(int achievementId)
        {
            if (!this.selection.OnUntracked(achievementId))
            {
                return;
            }

            this.recentAchievement = null;

            GameService.Overlay.QueueMainThreadUpdate(gameTime =>
            {
                if (this.defaultWindow != null && !this.defaultWindow.Disposed && !this.selection.HasShown)
                {
                    this.defaultWindow.ShowPlaceholder();
                }
            });
        }

        public void ClearDefault(InspectorWindow window)
        {
            if (!InspectorSelection.ShouldClear(window == this.defaultWindow, window.IsPinned))
            {
                return;
            }

            this.selection.Clear();
            this.recentAchievement = null;
            window.ShowPlaceholder();
        }

        public bool ToggleDefault()
        {
            if (this.defaultWindow != null && !this.defaultWindow.Disposed && this.defaultWindow.Visible)
            {
                this.defaultWindow.Hide();
                return true;
            }

            if (this.recentAchievement == null)
            {
                this.ShowPlaceholder();
                return true;
            }

            this.ShowAchievement(this.recentAchievement);
            return true;
        }

        private void ShowPlaceholder()
        {
            var window = this.GetOrCreateDefaultWindow();

            try
            {
                window.ShowPlaceholder();
            }
            catch (System.Exception ex)
            {
                Logger.Warn(ex, "Inspector: couldn't build the placeholder.");
            }

            window.Show();
        }

        public void ShowAchievement(AchievementTableEntry achievement)
        {
            if (achievement != null)
            {
                this.recentAchievement = achievement;
                this.selection.Show(achievement.Id);
            }

            var window = this.GetOrCreateDefaultWindow();

            // Building the content can throw (it reads live API, pin and wiki data). Without this the click
            // did nothing and logged nothing; log it and still show whatever was built.
            try
            {
                window.SetAchievement(achievement);
            }
            catch (System.Exception ex)
            {
                Logger.Warn(ex, $"Inspector: couldn't build content for achievement {achievement?.Id}.");
            }

            window.Show();
        }

        public void NotifyPinned(InspectorWindow window)
        {
            this.pinnedWindows.Add(window);

            if (this.defaultWindow == window)
            {
                this.defaultWindow = null;
            }

            // Load-test 2026-09-13: pinning was invisible -- the pinned window's Id-based SavesPosition
            // means the *next* fresh default window restores the exact same saved spot and lands right on
            // top of it, so nothing looked different. Move the pinned copy itself, once, so the click has
            // a visible effect regardless of where the next default window ends up.
            window.Location = new Point(window.Location.X + 30, window.Location.Y + 30);

            window.Hidden += (s, e) =>
            {
                if (this.forciblyHidden.IsHeld(window))
                {
                    return;
                }

                _ = this.pinnedWindows.Remove(window);
                window.Dispose();
            };
        }

        private InspectorWindow GetOrCreateDefaultWindow()
        {
            if (this.defaultWindow != null)
            {
                return this.defaultWindow;
            }

            var window = new InspectorWindow(
                this.contentsManager,
                this.achievementService,
                this.wikiSubpageDataService,
                this.bitAlignmentService,
                this.huntService,
                this.nearestObjectiveService,
                this.dismissedPinService,
                this.currentMapService,
                this.formattedLabelHtmlService,
                this.externalImageService,
                this.achievementTrackerService,
                this.objectiveHintService,
                this.textureService,
                this,
                isDefault: true,
                textSizeSetting: this.textSize,
                persistenceService: this.persistence?.Invoke(),
                placementSettled: () => this.PlacementSettled?.Invoke(),
                overlayMode: this.overlay,
                overlayOpacity: this.overlayOpacity,
                backgroundStyle: this.background,
                heightMode: this.heightMode,
                routeParts: this.routeParts,
                characterSwitchService: this.characterSwitchService,
                badges: this.badges,
                playerActions: this.playerActions)
            {
                Parent = this.graphicsService.SpriteScreen,
                CanCloseWithEscape = this.canCloseWithEscape,
            };

            window.Hidden += (s, e) =>
            {
                if (this.forciblyHidden.IsHeld(window))
                {
                    return;
                }

                window.FlushPlacement();

                if (this.defaultWindow == window)
                {
                    this.defaultWindow = null;
                }

                window.Dispose();
            };

            this.defaultWindow = window;

            // Everything that gets here is a click that opens it. With the window there already, also while the map or combat hides it, a click
            // only changes what it shows.
            this.playerActions?.Did(UsageAction.InspectorOpened);
            return window;
        }

        // Raised when the default Inspector's placement has settled; the module writes the file.
        public System.Action PlacementSettled { get; set; }

        public void SetCanCloseWithEscape(bool canCloseWithEscape)
        {
            this.canCloseWithEscape = canCloseWithEscape;

            foreach (var window in this.pinnedWindows)
            {
                window.CanCloseWithEscape = canCloseWithEscape;
            }

            if (this.defaultWindow != null)
            {
                this.defaultWindow.CanCloseWithEscape = canCloseWithEscape;
            }
        }

        // ArranPell, 2026-09-13: same rule the Target List already has (Module.cs's own Update loop) --
        // hidden while the world map is open or the player isn't in-game, shown again once it closes.
        // Called from Module.Update().
        public void Update()
        {
            var positionKnown = GameService.Gw2Mumble.IsAvailable;

            var liveWindows = (this.defaultWindow != null
                ? this.pinnedWindows.Append(this.defaultWindow)
                : this.pinnedWindows.AsEnumerable()).ToList();

            bool IsAlive(InspectorWindow w) => !w.Disposed && (w == this.defaultWindow || this.pinnedWindows.Contains(w));

            var combatHides = positionKnown && CombatRule.ShouldHide(this.hideInCombat != null && this.hideInCombat.Value, GameService.Gw2Mumble.PlayerCharacter.IsInCombat);

            var mapBlocks = GameplayRule.MustHide(GameService.GameIntegration.Gw2Instance.IsInGame, positionKnown, GameService.Gw2Mumble.UI.IsMapOpen);

            if (mapBlocks)
            {
                foreach (var window in liveWindows)
                {
                    if (window.Visible)
                    {
                        this.forciblyHidden.HoldForMap(window);
                        window.Hide();
                    }
                }
            }
            else
            {
                // The map closed: bring back what it hid, unless combat still wants those hidden too.
                foreach (var window in this.forciblyHidden.ReleaseMap(IsAlive))
                {
                    if (combatHides)
                    {
                        this.forciblyHidden.HoldForCombat(window);
                    }
                    else
                    {
                        window.Show();
                    }
                }
            }

            if (combatHides)
            {
                // A window opened or shown again during combat (a click on a row) is hidden again too.
                foreach (var window in liveWindows)
                {
                    if (window.Visible)
                    {
                        this.forciblyHidden.HoldForCombat(window);
                        window.Hide();
                    }
                }
            }
            else
            {
                foreach (var window in this.forciblyHidden.ReleaseCombat(IsAlive))
                {
                    if (mapBlocks)
                    {
                        this.forciblyHidden.HoldForMap(window);
                    }
                    else
                    {
                        window.Show();
                    }
                }
            }
        }

        public void Dispose()
        {
            this.achievementTrackerService.AchievementUntracked -= this.Tracker_Untracked;
            this.forciblyHidden.Clear();
            this.defaultWindow?.Dispose();
            this.defaultWindow = null;

            foreach (var window in this.pinnedWindows)
            {
                window.Dispose();
            }

            this.pinnedWindows.Clear();
        }
    }
}
