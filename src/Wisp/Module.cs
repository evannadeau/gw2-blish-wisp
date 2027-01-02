using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Blish_HUD.Input;
using Blish_HUD.Modules;
using Blish_HUD.Modules.Managers;
using Blish_HUD.Settings;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Services;
using Wisp.UserInterface;
using Wisp.UserInterface.Controls;
using Wisp.UserInterface.Views;
using Wisp.UserInterface.Windows;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp
{
    [Export(typeof(Blish_HUD.Modules.Module))]
    public class Module : Blish_HUD.Modules.Module
    {
        private static readonly Logger Logger = Logger.GetLogger<Module>();
        private readonly DependencyInjectionContainer dependencyInjectionContainer;
        private readonly Logger logger;
        private AchievementOverviewWindow overviewWindow;
        private SupportForm supportForm;
        private SupportSender supportSender;
        private WispServer usageServer;
        private UsageStats usage;
        private AchievementTrackWindow window;
        private CornerIcon cornerIcon;
        private ContextMenuStrip cornerMenu;
        private ContextMenuStripItem inspectorMenuItem;
        private IEscapeForwardingService escapeForwardingService;
        private SettingEntry<bool> hereToast;
        private SettingEntry<int> hereToastDelay;
        private SettingEntry<bool> showCornerIcon;
        private SettingEntry<bool> bitAlignmentValidation;
        private SettingEntry<bool> huntMode;
        private SettingEntry<bool> autoUntrackCompleted;
        private SettingEntry<bool> huntRevertOnUnload;
        private double settleRoutesSeconds;
        private SettingEntry<Wisp.Models.RouteParts> routeParts;
        private double routePartsSeconds;
        private SettingEntry<bool> targetListPerCharacter;
        private SettingEntry<PackItemsMode> packItems;
        private SettingEntry<bool> escClosesOverview;
        private SettingEntry<bool> escClosesTargetList;
        private SettingEntry<bool> targetListOverlay;
        private SettingEntry<int> targetListOverlayOpacity;
        private SettingEntry<Wisp.Services.TextSizeStep> targetListTextSize;
        private SettingEntry<Wisp.Services.TextSizeStep> inspectorTextSize;
        private SettingEntry<bool> inspectorOverlay;
        private SettingEntry<int> inspectorOverlayOpacity;
        private SettingEntry<bool> targetListHideInCombat;
        private SettingEntry<bool> inspectorHideInCombat;
        private SettingEntry<bool> guideHideInCombat;
        private bool? wasInGame;
        private SettingEntry<Wisp.Services.WindowBackgroundStyle> targetListBackground;
        private SettingEntry<Wisp.Services.WindowBackgroundStyle> inspectorBackground;
        private SettingEntry<Wisp.Services.WindowHeightMode> targetListHeightMode;
        private SettingEntry<Wisp.Services.WindowHeightMode> inspectorHeightMode;
        private SettingEntry<bool> hereInTargetList;
        private SettingEntry<bool> showArrowOnGuideHeading;
        private SettingEntry<bool> showDistanceOnGuideHeading;
        private SettingEntry<bool> showDistance;
        private SettingEntry<bool> showArrowOnListItems;
        private SettingEntry<Wisp.Services.TargetListRowLayout> targetListRowLayout;
        private SettingEntry<bool> targetListGuideHeading;
        private SettingEntry<bool> guideToNearest;
        private SettingEntry<Wisp.Guide.GuideStyle> guideStyle;
        private SettingEntry<Wisp.Guide.WispLayer> guideLayer;
        private SettingEntry<int> guideWorldSizePct;
        private SettingEntry<int> guideWorldFrontMetres;
        private SettingEntry<int> guideWorldBackMetres;
        private SettingEntry<Wisp.Guide.WispTrailing> guideTrailing;
        private SettingEntry<int> guideScreenBoxPct;
        private SettingEntry<int> guideScreenSpritePct;
        private SettingEntry<int> guideScreenOffsetX;
        private SettingEntry<int> guideScreenOffsetY;
        private SettingEntry<bool> guideScreenDiagnostics;
        private Wisp.Guide.WispGuideService guideService;
        private SettingCollection settingDefaults;

        private SettingEntry<bool> escClosesInspector;
        private SettingEntry<HereGuidanceFilter> hereGuidanceFilter;
        private SettingEntry<int> hereCap;
        private SettingEntry<StorySortOrder> storySort;
        private SettingEntry<KeyBinding> toggleTrackWindowKeyBind;
        private bool suppressNextHereToast = true;
        // Bumped on every map change; a delayed toast only fires if it is still the latest one.
        private int hereToastSerial;
        // Set by the first SubtokenUpdated, which can land before LoadAsync has built AchievementService.
        private volatile bool subtokenReceived;
        // A fully invalid key never gets a subtoken (no "Subtoken updated" at all), so after this long
        // without one Update marks it received anyway and the status can say NoPermission.
        private static readonly TimeSpan SubtokenWaitTimeout = TimeSpan.FromMinutes(2);
        private Stopwatch subtokenWaitStopwatch;
        private static readonly TimeSpan HereToastCooldown = TimeSpan.FromMinutes(10);
        private readonly Dictionary<int, DateTime> lastHereToastByMapId = new Dictionary<int, DateTime>();
        private CancellationTokenSource cts;
        private CancellationTokenSource saveDebounceCts;
        private readonly object saveDebounceLock = new object();
        private Stopwatch loadStopwatch;

        #region Service Managers
        internal SettingsManager SettingsManager => this.ModuleParameters.SettingsManager;
        internal ContentsManager ContentsManager => this.ModuleParameters.ContentsManager;
        internal DirectoriesManager DirectoriesManager => this.ModuleParameters.DirectoriesManager;
        internal Gw2ApiManager Gw2ApiManager => this.ModuleParameters.Gw2ApiManager;
        #endregion

        [ImportingConstructor]
        public Module([Import("ModuleParameters")] ModuleParameters moduleParameters)
            : base(moduleParameters)
        {
            this.logger = Logger;
            this.dependencyInjectionContainer = new DependencyInjectionContainer(this.Gw2ApiManager, this.ContentsManager, GameService.Content, this.DirectoriesManager, this.logger, GameService.Graphics);
        }

        // The dots under Guide wisp render style, and the line below them.
        private (System.Collections.Generic.IReadOnlyList<Wisp.Guide.StatusItem> Items, string Note) ReadLiveWispStatus()
        {
            var lens = GameService.Module.Modules.FirstOrDefault(m => m.Manifest?.Namespace == Wisp.Guide.LiveWispStatus.BhudLensNamespace);
            var live = Wisp.Guide.LiveCamera.IsLive;
            return (Wisp.Guide.LiveWispStatus.Items(lens != null, lens != null && lens.Enabled, live), Wisp.Guide.LiveWispStatus.Note(this.guideStyle.Value, this.LiveForWisp));
        }

        // What decides between the 3D and the 2D wisp: unlike the dots, it rides out short drops.
        private bool LiveForWisp => this.guideService?.Live ?? Wisp.Guide.LiveCamera.IsLive;

        protected override void DefineSettings(SettingCollection settings)
        {
            // 0.29.0: over an empty collection first, so the diagnostics file knows every default (Blish doesn't keep them). The run
            // over the real one sets the fields again.
            if (this.settingDefaults is null)
            {
                this.settingDefaults = new SettingCollection();
                this.DefineSettings(this.settingDefaults);
                this.toggleTrackWindowKeyBind.Value.Enabled = false;
            }

            this.showCornerIcon = settings.DefineSetting("ShowCornerIcon", true, () => "Show corner icon", () => "Show a corner icon to open the Wisp window. Turn off if you only use the keybind or the Target List button.");

            this.bitAlignmentValidation = settings.DefineSetting("BitAlignmentValidation", false, () => "Validate bit alignment (debug)", () => "One-time startup check: aligns every collection/objective achievement and logs a summary, including a comparison against the old hand-written table. Leave off unless debugging \"what's left\" text.");

            this.escClosesOverview = settings.DefineSetting("EscClosesOverview", true, () => "Esc closes the Wisp window", () => "Pressing Esc closes the Wisp window. Turn off to keep it open; close it with its X instead.");

            this.escClosesTargetList = settings.DefineSetting("EscClosesTargetList", false, () => "Esc closes the Target List", () => "Pressing Esc closes the Target List. Turn off to keep it open; close it with its X or the keybind instead.");

            this.escClosesInspector = settings.DefineSetting("EscClosesInspector", true, () => "Esc closes Inspector windows", () => "Pressing Esc closes Inspector windows, pinned ones included. Turn off to keep them open; close them with their X instead.");

            // 0.12.25: HuntMode is kept for a release so the stored value can be read, but it's hidden (SettingGroups.Hidden)
            // and migrated to PackItems here. Hunt mode on becomes Tracked; off leaves PackItems at Off.
            this.huntMode = settings.DefineSetting("HuntMode", false, () => "Hunt mode (old)", () => "Replaced by Pack items.");

            this.packItems = settings.DefineSetting("PackItems", PackItemsMode.Tracked, () => "Pack items", () => "Off: you switch on a route's points or paths yourself, on its card or in the Inspector. Dropping a tracked achievement hides its route.\nTracked: tracking an achievement shows its route; dropping it hides it.\nLeave alone: Wisp never touches Pathing.\nNeeds the Pathing module.");

            this.routeParts = settings.DefineSetting("RouteParts", Wisp.Models.RouteParts.PointsOnly, () => "Tracked routes show", () => "What tracking turns on: a route's points, its paths or both. Only used when Pack items is Tracked. You can still switch the points and paths of one achievement on its card or in the Inspector.");

            var migrated = PackItemsMigration.Migrate(this.huntMode.Value, this.packItems.Value);
            if (migrated.Mode != this.packItems.Value)
            {
                this.packItems.Value = migrated.Mode;
            }

            if (migrated.HuntMode != this.huntMode.Value)
            {
                this.huntMode.Value = migrated.HuntMode;
            }

            this.autoUntrackCompleted = settings.DefineSetting("AutoUntrackCompleted", true, () => "Untrack when completed", () => "Automatically untrack an achievement once it's Done, with a short \"Done: \" notification. A daily or weekly in All characters stays for the next time.");

            this.huntRevertOnUnload = settings.DefineSetting("HuntRevertOnUnload", false, () => "Turn off Wisp's routes on disable", () => "When you disable Wisp or restart Blish, turn off every route Wisp turned on, tracked or shown with a click. Leave it off to find your routes still on when you come back.");

            this.targetListPerCharacter = settings.DefineSetting("TargetListPerCharacter", false, () => "Target List per character", () => "Each character keeps its own Target List and routes, and Wisp switches when you do. The character you're on keeps the current list, and one Wisp hasn't seen yet starts with an empty one. What's in All characters shows on every character.\nTurn off to use the current list for every character. The other lists are kept, and come back when you turn it on again.");

            this.toggleTrackWindowKeyBind = settings.DefineSetting("ToggleTrackWindow", new KeyBinding(), () => "Toggle Target List", () => "Shows or hides the Target List.");
            this.toggleTrackWindowKeyBind.Value.BlockSequenceFromGw2 = true;
            this.toggleTrackWindowKeyBind.Value.Enabled = true;

            this.targetListOverlay = settings.DefineSetting("TargetListOverlay", false, () => "Target List overlay mode", () => "Show the Target List as floating text with no window body. The ◐ button on the Target List flips this too.");

            this.targetListOverlayOpacity = settings.DefineSetting("TargetListOverlayOpacity", 0, () => "Overlay background opacity (%)", () => "How dark the backdrop behind the Target List is in overlay mode. 0 is fully transparent.");
            this.targetListOverlayOpacity.SetRange(0, 100);

            this.targetListTextSize = settings.DefineSetting("TargetListTextSize", Wisp.Services.TextSize.TargetListDefault, () => "Target List text size", () => "Text size in the Target List: Small, Medium, Large or ExtraLarge (real Blish font sizes 12, 14, 16 and 18). The default is Medium. Applies at once.");

            this.inspectorTextSize = settings.DefineSetting("InspectorTextSize", Wisp.Services.TextSize.InspectorDefault, () => "Inspector text size", () => "Text size in the Inspector: Small, Medium, Large or ExtraLarge (real Blish font sizes 12, 14, 16 and 18). The default is Large. Applies at once.");

            this.inspectorOverlay = settings.DefineSetting("InspectorOverlay", false, () => "Inspector overlay mode", () => "Show the Inspector as floating text with no window body. The ◐ button on the Inspector flips this too.");

            this.inspectorOverlayOpacity = settings.DefineSetting("InspectorOverlayOpacity", 0, () => "Inspector overlay opacity (%)", () => "How dark the backdrop behind the Inspector is in overlay mode. 0 is fully transparent.");
            this.inspectorOverlayOpacity.SetRange(0, 100);

            this.targetListHideInCombat = settings.DefineSetting("TargetListHideInCombat", true, () => "Hide the Target List in combat", () => "Hide the Target List while in combat and bring it back afterwards.");

            this.inspectorHideInCombat = settings.DefineSetting("InspectorHideInCombat", true, () => "Hide the Inspector in combat", () => "Hide the Inspector (the main one and any pinned ones) while in combat and bring back the ones it hid afterwards. A window you close yourself stays closed.");

            this.targetListBackground = settings.DefineSetting("TargetListBackground", Wisp.Services.WindowBackgroundStyle.Textured, () => "Target List background", () => "Textured = the game's panel texture, like the main Wisp window. Black = the flat black body. Overlay mode hides both. Applies at once.");

            this.inspectorBackground = settings.DefineSetting("InspectorBackground", Wisp.Services.WindowBackgroundStyle.Textured, () => "Inspector background", () => "Textured = the game's panel texture, like the main Wisp window. Black = the flat black body. Overlay mode hides both. Applies at once.");

            this.targetListHeightMode = settings.DefineSetting("TargetListHeightMode", Wisp.Services.WindowHeightMode.FitToContent, () => "Target List height", () => "Fit to content = the window is as tall as its rows, up to 15 rows, then it scrolls. Drag its bottom corner to set your own maximum; double-click the corner for 15 again. Fixed = the height you drag it to. Your fixed height is kept while Fit to content is on.");

            this.inspectorHeightMode = settings.DefineSetting("InspectorHeightMode", Wisp.Services.WindowHeightMode.FitToContent, () => "Inspector height", () => "Fit to content = the window is as tall as what it shows, up to 85% of the screen height, then scrolls. Fixed = the usual fixed height.");

            this.hereToast = settings.DefineSetting("HereToast", true, () => "Notify on map change", () => "Show a short notification when the current map has nearly-complete achievements");

            this.hereToastDelay = settings.DefineSetting("HereToastDelaySeconds", 5, () => "Notification delay (sec)", () => "How long to wait after you arrive on a map before the notification shows, so it doesn't land on top of the game's map-name text. 0 shows it straight away. If you change map again before it shows, it is dropped.");
            this.hereToastDelay.SetRange(0, 30);

            this.hereInTargetList = settings.DefineSetting("HereInTargetList", false, () => "Show Here in the Target List", () => "Show the Here section at the bottom of the Target List. Turn off to keep it out of the way; Here is still in the main window's Here tab.");


            // 0.12.15: list-rows-only (the guide heading has its own two switches since 0.14.0). Key kept so the stored value stays.
            this.showArrowOnListItems = settings.DefineSetting("ShowArrowOnListItems", false, () => "Show arrow on list items", () => "Show the small direction arrow on each Target List row. Turn off to leave it out (the row's name then starts at the left edge). The guide heading has its own arrow switch.");
            this.showDistance = settings.DefineSetting("ShowDistance", false, () => "Show distance on list items", () => "Show how far the nearest objective is (for example 233 m) on each Target List row. Turn off to hide the number on the rows. The guide heading has its own distance switch. The Inspector's Next line and the Here cards keep their own wording.");
            this.targetListRowLayout = settings.DefineSetting("TargetListRowLayout", Wisp.Services.TargetListRowLayout.TwoLines, () => "Target List row layout", () => "Single line = each target is one line: arrow, name, distance, then the count, the eye and the wisp icon on the right; the name takes the leftover width. Two lines = the name on the first line, and the arrow, objective, distance, count, eye and wisp icon on the second.");
            this.targetListGuideHeading = settings.DefineSetting("TargetListGuideHeading", true, () => "Show guide heading in the Target List", () => "A highlighted strip under the Target List's title bar that says what the wisp is guiding you to right now (the nearest objective, or the one a row's wisp icon pinned). It takes no space while nothing is being guided to.");
            this.showArrowOnGuideHeading = settings.DefineSetting("ShowArrowOnGuideHeading", true, () => "Show arrow on guide heading", () => "Show the small direction arrow at the left of the Target List's guide heading, pointing the way to the objective the wisp is guiding you to, relative to where your camera looks. It turns smoothly with the camera, becomes a dot within 3 m, and is dimmer for wiki-sourced positions, which are only good to the ground plane. Areas (no exact spot) get no arrow. Turn off to leave it out.");
            this.showDistanceOnGuideHeading = settings.DefineSetting("ShowDistanceOnGuideHeading", true, () => "Show distance on guide heading", () => "Show how far the objective is (for example 233 m) at the end of the Target List's guide heading. Turn off to hide the number.");

            this.guideToNearest = settings.DefineSetting("GuideToNearest", true, () => "Guide to nearest objective", () => "Wisp guides to the nearest tracked objective. A small blue wisp floats ahead of you in the world and leads the way to the nearest remaining objective across everything you track (locked items and objectives with no exact spot are skipped). On by default. A Target List row's wisp icon overrides this while it is on.");

            this.guideHideInCombat = settings.DefineSetting("GuideHideInCombat", true, () => "Hide the guide wisp in combat", () => "Hide the guide wisp (3D or 2D) while in combat and bring it back afterwards, still leading to the same target. The direction arrows in the Target List and Here cards are not part of the wisp and are not hidden; they follow their own arrow settings.");

            this.guideStyle = settings.DefineSetting("GuideStyle", Wisp.Guide.GuideStyle.World, () => "Guide wisp render style", () => "World (3D) = the wisp floats in the game world (default). It needs live positions from the BhudLens module and the RTAPI addon in Nexus; without them you get the 2D wisp. Screen (2D) = a flat wisp drawn in a fixed box on your screen that drifts toward the objective's direction, is bigger the nearer you are, and pulses when you arrive. It circles around the middle of its area following where the objective is relative to where the camera looks: dead ahead at the top, to the right or left on that edge, directly behind you at the bottom (smaller, in a narrower sweep); an objective above or below you nudges it slightly up or down. Only one is shown at a time. Below are the options of the one that showed when you opened this page or changed the style. Changes apply instantly.");
            this.guideLayer = settings.DefineSetting("GuideLayer", Wisp.Guide.WispLayer.OverGameUi, () => "Draw 3D wisp", () => "Where the 3D wisp is drawn while BhudLens draws Blish HUD's 3D elements inside the game. Over Game UI = on top of the game's windows and HUD, and the steadiest. Behind Game UI = the game's windows and HUD cover it. It changes nothing when BhudLens is off, when its own Draw 3D Elements is set to Over Game UI, or without the gw2-good-render addon in Nexus. Changes apply instantly.");
            this.guideWorldSizePct = settings.DefineSetting("GuideWorldSizePct", Wisp.Guide.GuideMath.DefaultSizePct, () => "3D wisp size (%)", () => "Size of the 3D wisp, from 20 to 200. The default is 50. Changes apply instantly.");
            this.guideWorldSizePct.SetRange(Wisp.Guide.GuideMath.MinSizePct, Wisp.Guide.GuideMath.MaxSizePct);
            this.guideWorldFrontMetres = settings.DefineSetting("GuideWorldFrontMetres", Wisp.Guide.GuideMath.DefaultFrontMetres, () => "3D wisp distance in front (m)", () => "How far ahead of you the 3D wisp floats when the objective is where the camera looks, from 3 to 20. The default is 8. It changes to the distance below as you turn away. Further out on a mount. Changes apply instantly.");
            this.guideWorldFrontMetres.SetRange(Wisp.Guide.GuideMath.MinFrontMetres, Wisp.Guide.GuideMath.MaxFrontMetres);
            this.guideWorldBackMetres = settings.DefineSetting("GuideWorldBackMetres", Wisp.Guide.GuideMath.DefaultBackMetres, () => "3D wisp distance behind (m)", () => "How far from you the 3D wisp floats when the objective is right behind you, from 1 to 10. The default is 3. At the sides it is in between. Further out on a mount. Lower it if the wisp leaves the screen there. Changes apply instantly.");
            this.guideWorldBackMetres.SetRange(Wisp.Guide.GuideMath.MinBackMetres, Wisp.Guide.GuideMath.MaxBackMetres);
            this.guideTrailing = settings.DefineSetting("GuideTrailing", Wisp.Guide.WispTrailing.Medium, () => "3D wisp trailing", () => "How far the 3D wisp gets left behind when you jump, dash, turn or run off, before it catches up. Off = it stays exactly in its spot. Changes apply instantly.");
            this.guideScreenBoxPct = settings.DefineSetting("GuideScreenBoxPct", Wisp.Guide.ScreenWispMath.DefaultBoxPct, () => "2D wisp area (% screen)", () => "Size of the area the 2D wisp swings in, as a percentage of the screen height. It orbits the middle of the area, at the top when the objective is ahead and the edge when it is 90 degrees to the side. Relative to the screen height, so it looks the same at any resolution. Only for the 2D wisp: the Screen style, or World without live positions.");
            this.guideScreenBoxPct.SetRange(Wisp.Guide.ScreenWispMath.MinBoxPct, Wisp.Guide.ScreenWispMath.MaxBoxPct);
            this.guideScreenSpritePct = settings.DefineSetting("GuideScreenSpritePct", Wisp.Guide.ScreenWispMath.DefaultSpritePct, () => "2D wisp size (%)", () => "Size of the wisp itself, 100 = about 4% of the screen height at mid distance (bigger when nearer). Only for the 2D wisp: the Screen style, or World without live positions.");
            this.guideScreenSpritePct.SetRange(Wisp.Guide.ScreenWispMath.MinSpritePct, Wisp.Guide.ScreenWispMath.MaxSpritePct);
            this.guideScreenOffsetX = settings.DefineSetting("GuideScreenOffsetX", 0, () => "2D wisp box X offset (px)", () => "Moves the box left (negative) or right (positive) from the screen centre. Only for the 2D wisp: the Screen style, or World without live positions.");
            this.guideScreenOffsetX.SetRange(-2500, 2500);
            this.guideScreenOffsetY = settings.DefineSetting("GuideScreenOffsetY", 0, () => "2D wisp box Y offset (px)", () => "Moves the box up (negative) or down (positive) from its default spot, a little above the screen's vertical centre. Only for the 2D wisp: the Screen style, or World without live positions.");
            this.guideScreenOffsetY.SetRange(-1500, 1500);
            this.guideScreenDiagnostics = settings.DefineSetting("GuideScreenDiagnostics", false, () => "2D wisp diagnostics log", () => "Writes a 'Wisp screen:' line to the Blish log about once a second while the 2D wisp is showing: target, bearing, elevation, camera pitch and where the wisp is. For troubleshooting; off by default.");

            this.hereGuidanceFilter = settings.DefineSetting("HereGuidanceFilter", HereGuidanceFilter.Everything, () => "Here: minimum guidance", () => "Only list achievements this well guided on the current map. Tagged Only = marker-pack objectives that disappear as you finish them; Coordinates Or Better = those plus wiki coordinates; Any Guidance = anything with a route or an area; Everything = no filter.");

            this.storySort = settings.DefineSetting("StorySort", StorySortOrder.StoryOrder, () => "Story: achievement order", () => "How the Story tab orders a story's unfinished achievements. Closest to done puts the ones in progress first; Story order follows the story's quests; Wiki order follows the wiki's achievement pages.");

            this.hereCap = settings.DefineSetting("HereCap", 10, () => "Here: how many to list", () => "How many achievements Here lists for the current map. Smaller is the point.");
            this.hereCap.SetRange(5, 15);
        }

        protected override void Initialize()
        {
            this.Gw2ApiManager.SubtokenUpdated += this.Gw2ApiManager_SubtokenUpdated;
        }

        private async void Gw2ApiManager_SubtokenUpdated(object sender, EventArgs args)
        {
            try
            {
                this.logger.Info("Subtoken updated");
                this.subtokenReceived = true;
                if (this.dependencyInjectionContainer?.AchievementService != null)
                {
                    this.dependencyInjectionContainer.AchievementService.MarkSubtokenReceived();
                    this.dependencyInjectionContainer.StoryService?.OnSubtokenUpdated();
                    await this.dependencyInjectionContainer.AchievementService.OnNewKeyAsync();
                }
            }
            catch (Exception ex)
            {
                this.logger.Error(ex, "Exception occured handling SubtokenUpdated");
            }
        }

        protected override async Task LoadAsync()
        {
            this.cts = new CancellationTokenSource();
            var token = this.cts.Token;
            this.loadStopwatch = Stopwatch.StartNew();

            // First-run diagnostics for the Wisp fork: which build is this, and where does it keep and fetch things.
            this.logger.Info($"Wisp (schmevn.wisp) starting; data folder '{ModuleConstants.DataDirectoryName}', markers folder '{ModuleConstants.MarkerPacksDirectoryName}'.");

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(3), token);
                this.logger.Info($"Startup timing: fixed startup delay took {this.loadStopwatch.ElapsedMilliseconds} ms");
                this.dependencyInjectionContainer.InspectorTextSize = this.inspectorTextSize;
                this.dependencyInjectionContainer.InspectorOverlay = this.inspectorOverlay;
                this.dependencyInjectionContainer.InspectorOverlayOpacity = this.inspectorOverlayOpacity;
                this.dependencyInjectionContainer.InspectorBackground = this.inspectorBackground;
                this.dependencyInjectionContainer.InspectorHeightMode = this.inspectorHeightMode;
                this.dependencyInjectionContainer.InspectorHideInCombat = this.inspectorHideInCombat;
                this.dependencyInjectionContainer.RouteParts = this.routeParts;
                this.dependencyInjectionContainer.TargetListPerCharacter = this.targetListPerCharacter;
                this.dependencyInjectionContainer.RevertRoutesFromLastSession = this.huntRevertOnUnload.Value;
                await this.dependencyInjectionContainer.InitializeAsync(this.packItems, this.hereGuidanceFilter, this.hereCap, token);

                // 0.12.10: rank the closest-to-done list in the background as soon as the account's progress is in, so the tab
                // opens on a finished answer. Never awaited: it must not hold up the rest of the load.
                var precomputeCap = this.hereCap;
                this.dependencyInjectionContainer.HereService.StartPrecompute(() => precomputeCap.Value);

                if (this.subtokenReceived)
                {
                    this.dependencyInjectionContainer.AchievementService.MarkSubtokenReceived();
                    this.dependencyInjectionContainer.StoryService.OnSubtokenUpdated();
                }
                else
                {
                    this.subtokenWaitStopwatch = Stopwatch.StartNew();
                }
                this.dependencyInjectionContainer.AchievementTrackerService.AchievementTracked += this.AchievementTrackerService_AchievementTracked;
                this.dependencyInjectionContainer.AchievementTrackerService.AchievementTracked += this.DebounceSave;
                this.dependencyInjectionContainer.AchievementTrackerService.AchievementUntracked += this.DebounceSave;
                this.dependencyInjectionContainer.DismissedPinService.Changed += () => this.DebounceSave(0);
                this.dependencyInjectionContainer.AchievementService.ManualStepsChanged += () => this.DebounceSave(0);
                this.dependencyInjectionContainer.StoryService.StateChanged += () => this.DebounceSave(0);
                // 0.12.5: with the periodic save gone, a hide/snooze from Here is saved soon after too.
                this.dependencyInjectionContainer.HereExclusionService.Changed += () => this.DebounceSave(0);
                this.dependencyInjectionContainer.HuntService.RevealsChanged += () => this.DebounceSave(0);
                this.dependencyInjectionContainer.RoutePartsService.Changed += () => this.DebounceSave(0);
                this.dependencyInjectionContainer.CharacterSwitchService.Changed += this.CharacterSwitchService_Changed;
                this.dependencyInjectionContainer.CharacterSwitchService.ForAllChanged += () => this.DebounceSave(0);
                this.packItems.SettingChanged += this.PackItems_SettingChanged;
                this.routeParts.SettingChanged += this.RouteParts_SettingChanged;
                this.dependencyInjectionContainer.AchievementTrackerService.AchievementTracked += this.PrefetchBitAlignment;
                this.dependencyInjectionContainer.SessionSummaryService.AchievementCompleted += this.SessionSummaryService_AchievementCompleted;
                this.dependencyInjectionContainer.SessionSummaryService.AchievementStartedAgain += this.SessionSummaryService_AchievementStartedAgain;
                this.dependencyInjectionContainer.SessionSummaryService.TargetListLoaded();

                if (this.bitAlignmentValidation.Value)
                {
                    _ = this.dependencyInjectionContainer.BitAlignmentService.RunValidationAsync(token);
                }

                // Phase 23 gave alignment two triggers -- "tracked" and "opened in detail" -- but
                // AchievementTrackerService.Load() restores the tracked set straight into its list
                // without raising AchievementTracked, so nothing tracked in a *previous* session was
                // ever aligned. MapRowToBit then falls back to identity and the wrong steps show as
                // done. Found 2026-09-11 on "Character Growth" (6333), where the wiki lists the same
                // 16 objectives in a different order than the API: 13 of its 16 rows map to a bit
                // other than their own index. Anything painted before this lands reads the identity
                // mapping until its next refresh.
                _ = Task.Run(() => this.PrefetchTrackedBitAlignment(token), token);

                // The windows and the corner icon are built in OnModuleLoaded (Phase 56, review item 3):
                // Blish runs this method on a thread-pool thread, and those are controls.

                this.dependencyInjectionContainer.CurrentMapService.Changed += this.CurrentMapService_Changed;
                this.CurrentMapService_Changed();
            }
            catch (OperationCanceledException)
            {
                // Module was disabled while LoadAsync was still in flight -- not an error.
            }
            catch (Exception ex)
            {
                this.logger.Error(ex, "Exception occured during module load");
                throw;
            }

            await base.LoadAsync();
        }

        private void InitializeWindow()
        {
            if (this.window is null)
            {
                this.window = new AchievementTrackWindow(
                    this.ContentsManager,
                    this.dependencyInjectionContainer.AchievementTrackerService,
                    this.dependencyInjectionContainer.AchievementService,
                    this.dependencyInjectionContainer.InspectorWindowManager,
                    this.dependencyInjectionContainer.HuntService,
                    this.dependencyInjectionContainer.RoutePartsService,
                    this.dependencyInjectionContainer.PersistenceService,
                    this.dependencyInjectionContainer.SessionSummaryService,
                    this.dependencyInjectionContainer.NearestObjectiveService,
                    this.dependencyInjectionContainer.MarkerPackIndexService,
                    this.dependencyInjectionContainer.CurrentMapService,
                    this.dependencyInjectionContainer.HereService,
                    this.dependencyInjectionContainer.HereExclusionService,
                    this.dependencyInjectionContainer.ObjectiveHintService,
                    this.guideService,
                    this.hereCap,
                    this.dependencyInjectionContainer.CharacterSwitchService,
                    this.logger,
                    this.OpenOverview,
                    this.dependencyInjectionContainer.PlayerActions)
                {
                    Parent = GameService.Graphics.SpriteScreen,
                };

                this.window.OpenNearby = () => { this.OpenOverview(); this.overviewWindow?.ShowHereTab(); };
                this.window.ConfigureLook(this.targetListOverlay, this.targetListOverlayOpacity, this.hereInTargetList, this.targetListTextSize, this.targetListBackground, this.targetListHeightMode, this.showDistance, this.targetListGuideHeading, this.guideToNearest, this.targetListRowLayout, this.showArrowOnListItems, this.showArrowOnGuideHeading, this.showDistanceOnGuideHeading);

                var savedWindowLocation = this.dependencyInjectionContainer.PersistenceService.Get();

                this.logger.Debug($"SavedWindowLocation -  X:{savedWindowLocation.TrackWindowLocationX} Y:{savedWindowLocation.TrackWindowLocationY}");

                // 0.12.3: screen-relative, clamped fully on-screen; old pixel-only files are converted.
                this.window.ApplyStoredPlacement(savedWindowLocation);

                // Save about a second after the last move or resize (the file is small; achievement data is separate).
                this.window.PlacementSettled = this.SavePersistentInformation;

                this.logger.Debug($"AchievementTrackWindowLocation -  X:{this.window.Location.X} Y:{this.window.Location.Y}");

                // The Target List is created lazily, often after OnModuleLoaded applied the Esc settings.
                this.window.CanCloseWithEscape = this.escClosesTargetList.Value;
            }
        }

        // Blish's Manage Modules > Wisp > Module Settings: icon buttons that open our windows, like Pathing's.
        // 0.12.22: three buttons (ModuleSettingsButtons): Settings, Story, Here. The Target List and All achievements stay
        // reachable from the corner icon, its menu, the keybinds and the Wisp window.
        public override IView GetSettingsView()
        {
            return new ModuleSettingsPanelView(ModuleSettingsButtons.All
                .Select(b => (b.Label, this.SettingsPanelIcon(b.Tab), (Action)(() => this.OpenOverviewTab(b.Tab))))
                .ToArray());
        }

        // The same icon as the tab's own in the Wisp window sidebar; Settings keeps the panel's original icon.
        private Blish_HUD.Content.AsyncTexture2D SettingsPanelIcon(string tab)
        {
            switch (tab)
            {
                case MainWindowTabs.Story: return this.ContentsManager.GetTexture("story_tab_icon.png");
                case MainWindowTabs.Here: return Blish_HUD.Content.AsyncTexture2D.FromAssetId(157123);
                default: return Blish_HUD.Content.AsyncTexture2D.FromAssetId(156027);
            }
        }

        private void OpenOverviewTab(string tab)
        {
            switch (tab)
            {
                case MainWindowTabs.Story: this.overviewWindow?.ShowStoryTab(); break;
                case MainWindowTabs.Here: this.overviewWindow?.ShowHereTab(); break;
                default: this.overviewWindow?.ShowSettingsTab(); break;
            }
        }

        private void OpenOverview()
        {
            this.overviewWindow.Show();
            this.overviewWindow.BringWindowToFront();
        }

        private void CreateCornerIcon()
        {
            if (this.cornerIcon != null)
            {
                return;
            }

            this.cornerIcon = new CornerIcon()
            {
                IconName = "Open Wisp",
                Icon = this.ContentsManager.GetTexture(@"corner_icon_inactive.png"),
                HoverIcon = this.ContentsManager.GetTexture(@"corner_icon_active.png"),
                Priority = int.MinValue,
                Width = 64,
                Height = 64,
            };

            this.cornerIcon.Click += (s, e) => this.overviewWindow.ToggleWindow();

            // 0.12.9: right click (Control.Menu opens on RightMouseButtonPressed, like the cards' menus).
            this.cornerMenu = new ContextMenuStrip();
            this.cornerMenu.AddMenuItem("Open Wisp").Click += (s, e) => this.OpenOverview();
            this.cornerMenu.AddMenuItem("Target List").Click += (s, e) => this.ToggleTrackWindow();
            this.inspectorMenuItem = this.cornerMenu.AddMenuItem("Inspector");
            this.inspectorMenuItem.Click += (s, e) => InspectorOpener.Open(this.dependencyInjectionContainer.InspectorWindowManager);

            this.inspectorMenuItem.BasicTooltipText = "Show or hide the Inspector.";

            this.cornerIcon.Menu = this.cornerMenu;
        }

        private void EscClose_SettingChanged(object sender, ValueChangedEventArgs<bool> e)
        {
            this.ApplyEscCloseSettings();
        }

        // Blish closes a WindowBase2 on Esc when CanCloseWithEscape is true (its default); these settings
        // let a window the user keeps open on purpose (the Target List, say) ignore Esc.
        private void ApplyEscCloseSettings()
        {
            if (this.overviewWindow != null)
            {
                this.overviewWindow.CanCloseWithEscape = this.escClosesOverview.Value;
            }

            if (this.window != null)
            {
                this.window.CanCloseWithEscape = this.escClosesTargetList.Value;
            }

            this.dependencyInjectionContainer.InspectorWindowManager?.SetCanCloseWithEscape(this.escClosesInspector.Value);
        }

        private void ShowCornerIcon_SettingChanged(object sender, ValueChangedEventArgs<bool> e) => this.UpdateCornerIcon();

        // From every frame too: the icon can be waiting for gameplay, or for Blish's own setting to change.
        private void UpdateCornerIcon()
        {
            // Not loaded, or on the way out.
            if (this.overviewWindow is null || this.cts is null || this.cts.IsCancellationRequested)
            {
                return;
            }

            var blishHides = GameService.Overlay.DynamicHUDLoading == Blish_HUD.Graphics.DynamicHUDMethod.NeverShow;

            switch (CornerIconRule.Next(this.showCornerIcon.Value, this.cornerIcon != null, blishHides, GameService.GameIntegration.Gw2Instance.IsInGame))
            {
                case CornerIconRule.Step.Create:
                    this.CreateCornerIcon();
                    break;
                case CornerIconRule.Step.Remove:
                    this.RemoveCornerIcon();
                    break;
            }
        }

        private void RemoveCornerIcon()
        {
            this.cornerIcon?.Dispose();
            this.cornerIcon = null;
            this.cornerMenu?.Dispose();
            this.cornerMenu = null;
        }

        private void ToggleTrackWindowKeyBind_Activated(object sender, EventArgs e) => this.ToggleTrackWindow();

        private void ToggleTrackWindow()
        {
            this.InitializeWindow();

            if (this.window.Visible)
            {
                this.window.Hide();
            }
            else
            {
                this.OpenTrackWindow();
            }
        }

        // Not on the screen before gameplay starts, or over the map: it comes up after.
        private void OpenTrackWindow()
        {
            this.InitializeWindow();

            if (this.window.Hold.Open(TargetListMustHide()) == WindowHold.Step.Show)
            {
                this.window.Show();
            }
        }

        private static bool TargetListMustHide()
            => GameplayRule.MustHide(GameService.GameIntegration.Gw2Instance.IsInGame, GameService.Gw2Mumble.IsAvailable, GameService.Gw2Mumble.UI.IsMapOpen);

        private void CurrentMapService_Changed()
        {
            var changeSerial = System.Threading.Interlocked.Increment(ref this.hereToastSerial);
            var suppressToast = this.suppressNextHereToast;
            this.suppressNextHereToast = false;
            var token = this.cts?.Token ?? new CancellationToken(canceled: true);

            _ = Task.Run(async () =>
            {
                try
                {
                    var mapService = this.dependencyInjectionContainer.CurrentMapService;

                    // Phase 56 (review item 19): captured before the await -- two quick zones used to label
                    // the old map's candidates with the new map's name.
                    var mapId = mapService.MapId;
                    var mapName = mapService.MapName;

                    // 0.27.0: saved progress announces nothing.
                    var accountsOwn = this.dependencyInjectionContainer.AchievementService.ApiStatus == AchievementApiStatus.Ok;
                    var result = await this.dependencyInjectionContainer.HereService.GetCandidatesAsync(this.hereCap.Value);

                    var candidateSummary = string.Join(", ", result.Candidates.Select(c => $"{c.Achievement.Name} ({c.Current}/{c.Max}, {c.AchievementPoints}AP)"));

                    this.logger.Debug($"Here candidates [{result.Reason}] for map '{mapName}' (Id={mapId}): {candidateSummary}");

                    // The module may have been disabled, or the map changed again, while the lookup above
                    // was in flight -- don't queue a toast for a stale map or touch Pathing (already
                    // Detach()'d) after that point.
                    if (token.IsCancellationRequested || mapService.MapId != mapId)
                    {
                        return;
                    }

                    // Skip the very first call (right after load) -- Blish is still coming up and the log line
                    // above is enough; a toast at that moment would just be noise on every startup.
                    if (!suppressToast && accountsOwn && this.hereToast.Value && result.Reason == HereResultReason.Ok && result.Candidates.Count > 0)
                    {
                        // 0.8.9: wait out the game's own map-name text. A newer map change, the toast being turned
                        // off, or the module being disabled during the wait drops this one (no stale toast).
                        var delaySeconds = this.hereToastDelay.Value;

                        if (delaySeconds > 0)
                        {
                            await Task.Delay(TimeSpan.FromSeconds(delaySeconds), token);
                        }

                        if (token.IsCancellationRequested || this.hereToastSerial != changeSerial || mapService.MapId != mapId || !this.hereToast.Value)
                        {
                            return;
                        }

                        // Load-test found a 4-line notification (header + 3) clipped at the bottom --
                        // the notification box doesn't grow to fit; dropped to header + 2.
                        // A single task not yet done has no count worth printing ("0/1").
                        var lines = result.Candidates.Take(2).Select(c => AchievementProgress.ShowsCount(c.Current, c.Max) ? $"{c.Achievement.Name}  {c.Current}/{c.Max}" : c.Achievement.Name);
                        var message = $"{mapName}: {result.Candidates.Count} nearly done\n{string.Join("\n", lines)}";

                        // ScreenNotification is a Control and the cooldown dictionary is plain, so both the
                        // check and the show happen on the main thread (concurrent workers used to write
                        // the dictionary from the pool).
                        GameService.Overlay.QueueMainThreadUpdate(gameTime =>
                        {
                            if (token.IsCancellationRequested || this.hereToastSerial != changeSerial || !this.hereToast.Value)
                            {
                                return;
                            }

                            var now = DateTime.UtcNow;

                            if (this.lastHereToastByMapId.TryGetValue(mapId, out var lastToastUtc) && now - lastToastUtc < HereToastCooldown)
                            {
                                this.logger.Debug($"Here toast: suppressed for map '{mapName}' (Id={mapId}) -- shown {(now - lastToastUtc).TotalMinutes:F1} min ago, cooldown is {HereToastCooldown.TotalMinutes} min.");
                                return;
                            }

                            this.lastHereToastByMapId[mapId] = now;
                            ScreenNotification.ShowNotification(message);
                        });
                    }
                }
                catch (OperationCanceledException)
                {
                    // Module was disabled while this map-change was still being processed.
                }
                catch (Exception ex)
                {
                    this.logger.Warn(ex, "Here: the map-change candidates lookup failed.");
                }
            });
        }

        private void AchievementTrackerService_AchievementTracked(int achievement)
        {
            // Can fire before OnModuleLoaded has built the guide service; the window needs it. 0.21.0: a character switch
            // doesn't open a Target List the player closed.
            if (this.guideService is null || this.dependencyInjectionContainer.AchievementTrackerService.IsReplacing)
            {
                return;
            }

            this.InitializeWindow();

            if (!this.window.Visible)
            {
                this.OpenTrackWindow();
            }
        }

        // The restored-tracked-set sweep the event-driven trigger below can't cover (see LoadAsync).
        // One batched achievements fetch first, so the per-achievement aligns all hit
        // BitAlignmentService's cache instead of making a single-id API call each.
        private async Task PrefetchTrackedBitAlignment(CancellationToken cancellationToken)
        {
            try
            {
                var tracked = this.dependencyInjectionContainer.AchievementTrackerService.ActiveAchievements.ToList();

                if (tracked.Count == 0)
                {
                    return;
                }

                _ = await this.dependencyInjectionContainer.BitAlignmentService.GetAchievementsAsync(tracked, cancellationToken);

                var achievementsById = this.dependencyInjectionContainer.AchievementService.AchievementsById;
                var prefetched = 0;

                foreach (var achievementId in tracked)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    if (achievementsById != null && achievementsById.TryGetValue(achievementId, out var achievement))
                    {
                        await this.dependencyInjectionContainer.BitAlignmentService.PrefetchAsync(achievementId, achievement, cancellationToken);
                        prefetched++;
                    }
                }

                this.logger.Info($"Bit alignment: prefetched {prefetched} of {tracked.Count} restored tracked achievement(s).");
            }
            catch (OperationCanceledException)
            {
                // Module was disabled while the sweep was in flight.
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, "Failed to prefetch bit alignment for the restored tracked set; those achievements fall back to identity mapping.");
            }
        }

        // Phase 23's prefetch-on-track trigger (the prefetch-on-open one went with the old detail window in
        // Phase 53; WikiLocationService also prefetches on demand) -- worth aligning even before its detail/Track
        // window control is ever built, since the Track window panel's embedded control needs it too.
        private void PrefetchBitAlignment(int achievementId)
        {
            // 0.21.0: a character switch asks for the whole list at once (CharacterSwitchService_Changed).
            if (this.dependencyInjectionContainer.AchievementTrackerService.IsReplacing)
            {
                return;
            }

            // A counter has no parts list to align, but its target count lives in the same API record.
            this.dependencyInjectionContainer.AchievementService.RequestTargetCounts(new[] { achievementId });

            var achievementsById = this.dependencyInjectionContainer.AchievementService.AchievementsById;

            if (achievementsById != null && achievementsById.TryGetValue(achievementId, out var achievement))
            {
                _ = this.dependencyInjectionContainer.BitAlignmentService.PrefetchAsync(achievementId, achievement, this.cts?.Token ?? default);
            }
        }

        private void CharacterSwitchService_Changed()
        {
            this.DebounceSave(0);
            this.dependencyInjectionContainer.AchievementService.RequestTargetCounts(this.dependencyInjectionContainer.AchievementTrackerService.ActiveAchievements.ToList());
            var token = this.cts?.Token ?? default;
            _ = Task.Run(() => this.PrefetchTrackedBitAlignment(token), token);
        }

        // SessionSummaryService fires this on a background thread (both the baseline sweep and the live
        // diff run off-thread) -- marshal before touching AchievementTrackerService or a Control.
        private void SessionSummaryService_AchievementCompleted(int achievementId)
        {
            GameService.Overlay.QueueMainThreadUpdate(gameTime =>
            {
                // Always, hunt mode on or off -- a finished achievement has nothing left to hunt either way.
                this.dependencyInjectionContainer.HuntService.RevertForCompletion(achievementId);

                this.UntrackCompleted(achievementId, askApi: true);
            });
        }

        // A daily or weekly in All characters stays: it's there for the next time (docs/PROFILES-PAGE-DESIGN.md).
        private void UntrackCompleted(int achievementId, bool askApi)
        {
            var container = this.dependencyInjectionContainer;
            var next = CompletionRule.Decide(
                this.autoUntrackCompleted.Value,
                container.AchievementTrackerService.IsBeingTracked(achievementId),
                container.CharacterSwitchService.IsForAll(achievementId),
                container.BitAlignmentService.Resets(achievementId));

            if (next == AfterCompletion.Untrack)
            {
                var name = this.dependencyInjectionContainer.AchievementService.Achievements?.FirstOrDefault(a => a.Id == achievementId)?.Name ?? $"#{achievementId}";
                this.dependencyInjectionContainer.AchievementTrackerService.RemoveAchievement(achievementId);

                ScreenNotification.ShowNotification($"Done: {name}");
            }
            else if (next == AfterCompletion.AskTheApi && askApi)
            {
                var token = this.cts?.Token ?? new CancellationToken(canceled: true);

                _ = Task.Run(async () =>
                {
                    _ = await container.BitAlignmentService.GetAchievementsAsync(new[] { achievementId }, token);
                    GameService.Overlay.QueueMainThreadUpdate(gameTime =>
                    {
                        if (!token.IsCancellationRequested)
                        {
                            this.UntrackCompleted(achievementId, askApi: false);
                        }
                    });
                }, token);
            }
        }

        private void SessionSummaryService_AchievementStartedAgain(int achievementId)
            => GameService.Overlay.QueueMainThreadUpdate(gameTime => this.dependencyInjectionContainer.HuntService.StartAgain(achievementId));

        // Saves soon after a change (there is no periodic save since 0.12.5), so without this a crash or a killed process loses every
        // track/untrack since the last clean Unload(). Debounced so a burst of tracks/untracks writes
        // once, ~5s after the last one; linked to the module CTS so Unload() cancels a pending save.
        private void DebounceSave(int achievementId)
        {
            // Phase 56 (review item 20): a linked source holds a registration on cts.Token until it is
            // disposed, so the superseded one is disposed here rather than leaked per track/untrack.
            CancellationToken token;

            // Several callers now (track, pins, Story, Here hide/snooze), on different threads.
            lock (this.saveDebounceLock)
            {
                var superseded = this.saveDebounceCts;
                superseded?.Cancel();
                superseded?.Dispose();
                this.saveDebounceCts = CancellationTokenSource.CreateLinkedTokenSource(this.cts.Token);
                token = this.saveDebounceCts.Token;
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), token);
                    this.SavePersistentInformation();
                    this.logger.Debug("Save-on-change: saved tracked achievements after a track/untrack.");
                }
                catch (OperationCanceledException)
                {
                    // Superseded by a newer track/untrack, or the module was disabled.
                }
            });
        }

        // Phase 56 (review item 3): Blish's Module.DoLoad is a Task.Run, so LoadAsync -- and everything
        // it used to build -- ran on a thread-pool thread; OnModuleLoaded is called from the game loop
        // once that task completes (Module.DoUpdate -> CheckForLoaded -> RunState = Loaded, verified
        // against the Blish HUD source 2026-09-14). The windows and the corner icon are controls, so
        // they are constructed here.
        protected override void OnModuleLoaded(EventArgs e)
        {
            // LoadAsync completes normally when the module is disabled mid-load (its
            // OperationCanceledException is swallowed), so this still runs -- with a container that
            // never finished initialising. Nothing to build in that case.
            if (this.cts is null || this.cts.IsCancellationRequested || this.dependencyInjectionContainer.AchievementItemOverviewFactory is null)
            {
                base.OnModuleLoaded(e);
                return;
            }

            this.guideService = new Wisp.Guide.WispGuideService(
                this.dependencyInjectionContainer.NearestObjectiveService,
                this.dependencyInjectionContainer.AchievementTrackerService,
                this.dependencyInjectionContainer.AchievementService,
                this.dependencyInjectionContainer.CurrentMapService,
                this.dependencyInjectionContainer.ObjectiveHintService,
                this.dependencyInjectionContainer.TextureService,
                this.guideToNearest,
                this.guideStyle,
                this.guideScreenBoxPct,
                this.guideScreenSpritePct,
                this.guideScreenOffsetX,
                this.guideScreenOffsetY,
                this.guideScreenDiagnostics,
                this.logger,
                this.guideHideInCombat,
                this.guideLayer,
                this.guideTrailing,
                this.guideWorldSizePct,
                this.guideWorldFrontMetres,
                this.guideWorldBackMetres);

            Wisp.Services.AchievementLock.Icon = this.dependencyInjectionContainer.TextureService.GetRefTexture(Wisp.Models.IconStyle.LockFile);
            HelpWindow.Textures = this.dependencyInjectionContainer.TextureService;
            Wisp.Services.AchievementLock.GameIcon = Blish_HUD.Content.AsyncTexture2D.FromAssetId(Wisp.Services.AchievementLock.GameAssetId);

            this.supportSender = new SupportSender();
            this.supportForm = new SupportForm(new DiagnosticsService(this.DirectoriesManager, this.Gw2ApiManager, this.dependencyInjectionContainer, this.SettingsManager.ModuleSettings, this.settingDefaults, () => this.subtokenReceived, this.supportSender, this.logger).SubmitAsync);

            this.StartUsageStats();

            this.overviewWindow = new AchievementOverviewWindow(
                this.ContentsManager,
                this.dependencyInjectionContainer.AchievementItemOverviewFactory,
                this.dependencyInjectionContainer.AchievementService,
                this.dependencyInjectionContainer.TextureService,
                this.dependencyInjectionContainer.HereService,
                this.dependencyInjectionContainer.CurrentMapService,
                this.dependencyInjectionContainer.AchievementCardFactory,
                this.dependencyInjectionContainer.HereExclusionService,
                this.dependencyInjectionContainer.AchievementTrackerService,
                this.dependencyInjectionContainer.PersistenceService,
                this.dependencyInjectionContainer.StoryService,
                this.dependencyInjectionContainer.InspectorWindowManager,
                this.hereCap,
                this.storySort,
                this.dependencyInjectionContainer.BitAlignmentService,
                this.dependencyInjectionContainer.ObjectiveHintService,
                this.ToggleTrackWindow,
                this.SettingsManager.ModuleSettings,
                this.dependencyInjectionContainer.PathingHideService,
                this.dependencyInjectionContainer.PathingProfileService,
                this.dependencyInjectionContainer.CharacterSwitchService,
                this.ReadLiveWispStatus,
                new Wisp.Guide.GuideOptions(() => this.guideStyle.Value, () => this.LiveForWisp),
                this.supportForm,
                this.usage,
                this.dependencyInjectionContainer.AchievementBadges,
                this.dependencyInjectionContainer.BadgeFilterChoice,
                this.dependencyInjectionContainer.PlayerActions)
            {
                Parent = GameService.Graphics.SpriteScreen,
                Location = new Point(100, 100),
            };

            // 0.12.4: saved placement (fractions of the screen), clamped on-screen; nothing saved keeps the spot above.
            this.overviewWindow.ApplyStoredPlacement();
            this.overviewWindow.PlacementSettled = this.SavePersistentInformation;

            this.UpdateCornerIcon();

            // Measured from LoadAsync's start to here; since Phase 56 that includes the wait for Blish's
            // game loop to notice the load task finished, which is real time the user sees but can also be
            // inflated by the overlay idling while GW2 isn't the active window.
            this.logger.Info($"Startup timing: module load to {(this.cornerIcon is null ? "windows ready, no corner icon yet," : "corner icon visible")} took {this.loadStopwatch?.ElapsedMilliseconds ?? 0} ms");

            this.showCornerIcon.SettingChanged += this.ShowCornerIcon_SettingChanged;

            // 0.12.4: the Inspector's saved position settles about a second after a move; save the small file then.
            this.dependencyInjectionContainer.InspectorWindowManager.PlacementSettled = this.SavePersistentInformation;

            this.ApplyEscCloseSettings();
            this.escClosesOverview.SettingChanged += this.EscClose_SettingChanged;
            this.escClosesTargetList.SettingChanged += this.EscClose_SettingChanged;
            this.escClosesInspector.SettingChanged += this.EscClose_SettingChanged;
            this.escapeForwardingService = new EscapeForwardingService();
            this.toggleTrackWindowKeyBind.Value.Activated += this.ToggleTrackWindowKeyBind_Activated;

            if (this.dependencyInjectionContainer.PersistenceService.Get().ShowTrackWindow)
            {
                this.OpenTrackWindow();
            }

            base.OnModuleLoaded(e);
        }

        // 0.31.0 (docs/USAGE-STATS.md): counts and sends nothing until the player says yes.
        private void StartUsageStats()
        {
            var container = this.dependencyInjectionContainer;
            var reader = new UsageReader(container, this.SettingsManager.ModuleSettings, this.packItems, this.guideService, () => this.overviewWindow, () => this.window);
            var files = new UsageFiles(() => this.DirectoriesManager.GetFullDirectoryPath(ModuleConstants.DataDirectoryName), m => this.logger.Warn(m));

            this.usageServer = new WispServer();
            this.usage = new UsageStats(files, this.usageServer, DiagnosticsService.WispVersion(), reader.Read, m => this.logger.Info(m));

            container.SessionSummaryService.ProgressCame += this.usage.ProgressCame;
            container.PathingHideService.Used += this.usage.Count;
            container.RoutePartsService.Used += this.usage.Count;
            container.CharacterSwitchService.Used += this.usage.Count;
            container.PlayerActions.Used += this.usage.Count;
            container.PlayerActions.Searching += this.usage.Search;
            container.BadgeFilterChoice.Picked += container.PlayerActions.Filtered;
            HelpWindow.Opened = () => container.PlayerActions.Did(UsageAction.HelpOpened);

            // After HuntService's own handler, which turns the route on. A character switch isn't tracking.
            container.AchievementTrackerService.AchievementTracked += id =>
            {
                if (!container.AchievementTrackerService.IsReplacing
                    && container.HuntService.IsTrackedRoute(id)
                    && (container.RoutePartsService.Lit(id) & Wisp.Models.RouteParts.PointsOnly) != 0)
                {
                    this.usage.Count(UsageAction.PointsShown);
                }
            };
        }

        protected override void Update(GameTime gameTime)
        {
            this.usage?.Update(gameTime.ElapsedGameTime.TotalSeconds);
            this.dependencyInjectionContainer?.InspectorWindowManager?.Update();

            // 0.13.0: one chunk of a hide or restore pass per frame, and a restore owed once Pathing is ready.
            (this.dependencyInjectionContainer?.PathingBridge as PathingBridge)?.Update();
            this.dependencyInjectionContainer?.PathingHideService?.Update();

            // The list first, so a profile swap finds the new character's routes.
            this.dependencyInjectionContainer?.CharacterSwitchService?.Update();
            this.dependencyInjectionContainer?.PathingProfileService?.Update(gameTime.ElapsedGameTime.TotalSeconds);

            // 0.19.9: routes left on when Blish last closed go off once Pathing has its packs. Asked once a second.
            this.settleRoutesSeconds += gameTime.ElapsedGameTime.TotalSeconds;
            if (this.settleRoutesSeconds >= 1)
            {
                this.settleRoutesSeconds = 0;
                this.dependencyInjectionContainer?.HuntService?.SettleLastSession();
            }

            // 0.20.0: Pathing fades new markers in over 0.8 s, so ten looks a second hide a part before it can be seen.
            this.routePartsSeconds += gameTime.ElapsedGameTime.TotalSeconds;
            if (this.routePartsSeconds >= 0.1)
            {
                this.routePartsSeconds = 0;
                this.dependencyInjectionContainer?.RoutePartsService?.Update();
            }

            this.escapeForwardingService?.Update();
            this.guideService?.Update(gameTime);
            this.window?.ApplyCombatVisibility(this.targetListHideInCombat.Value, GameService.Gw2Mumble.PlayerCharacter.IsInCombat);

            this.LogGameplay();
            this.UpdateCornerIcon();

            if (this.subtokenWaitStopwatch != null && this.subtokenWaitStopwatch.Elapsed >= SubtokenWaitTimeout)
            {
                this.subtokenWaitStopwatch = null;

                if (!this.subtokenReceived)
                {
                    this.logger.Info("No API subtoken after 2 minutes; treating the API key as lacking permissions until one arrives.");
                    this.dependencyInjectionContainer?.StoryService?.OnSubtokenWaitExpired();
                }

                this.dependencyInjectionContainer?.AchievementService?.MarkSubtokenReceived();
            }

            switch (this.window?.Hold.Update(TargetListMustHide(), this.window.Visible))
            {
                case WindowHold.Step.Hide:
                    this.window.Hide();
                    break;
                case WindowHold.Step.Show:
                    this.window.Show();
                    break;
            }
        }

        // 0.18.1: Blish calls it "not in game" once the game has sent no position for half a second: a cutscene, a loading
        // screen or character select. Logged, so a cutscene that isn't noticed can be told from the log.
        private void LogGameplay()
        {
            var inGame = GameService.GameIntegration.Gw2Instance.IsInGame;
            if (this.wasInGame != inGame)
            {
                this.wasInGame = inGame;
                this.logger.Info(inGame ? "Gameplay on." : "Gameplay off (cutscene, loading screen or character select).");
            }
        }

        /// <inheritdoc />
        private void RouteParts_SettingChanged(object sender, ValueChangedEventArgs<Wisp.Models.RouteParts> e)
            => this.dependencyInjectionContainer?.RoutePartsService?.SettingChanged();

        private void PackItems_SettingChanged(object sender, ValueChangedEventArgs<PackItemsMode> e)
        {
            // Hunt first: switching to Leave alone reverts Wisp's routes, then the hide service restores its snapshot.
            this.dependencyInjectionContainer.HuntService?.ModeChanged(e.PreviousValue, e.NewValue);
            this.dependencyInjectionContainer.PathingHideService?.ModeChanged(e.PreviousValue, e.NewValue);
        }

        // Blish's ModuleManager.Disable clears Enabled before it unloads the module; on exit ModuleService unloads modules
        // that are still Enabled.
        private bool BlishIsClosing()
            => GameService.Module.Modules.Any(m => ReferenceEquals(m.ModuleInstance, this) && m.Enabled);

        protected override void Unload()
        {
            // Position/visibility at the instant Unload starts, for GitHub issue #4 (the Track window
            // sometimes restarting at top-left). Debug: still wanted, not worth a shared-log line.
            this.logger.Debug($"Unload starting: window={(this.window is null ? "null" : "exists")} Location={this.window?.Location} Visible={this.window?.Visible}");

            // Cancelled first, before anything else, so any LoadAsync/CurrentMapService_Changed work still
            // in flight stops touching state we're about to tear down below.
            this.cts?.Cancel();
            this.supportForm?.Stop();
            this.usage?.Stop();
            this.dependencyInjectionContainer.PathingProfileService?.Dispose();

            this.Gw2ApiManager.SubtokenUpdated -= this.Gw2ApiManager_SubtokenUpdated;
            this.packItems.SettingChanged -= this.PackItems_SettingChanged;
            this.routeParts.SettingChanged -= this.RouteParts_SettingChanged;

            if (this.dependencyInjectionContainer.SessionSummaryService != null)
            {
                this.dependencyInjectionContainer.SessionSummaryService.AchievementCompleted -= this.SessionSummaryService_AchievementCompleted;
                this.dependencyInjectionContainer.SessionSummaryService.AchievementStartedAgain -= this.SessionSummaryService_AchievementStartedAgain;
            }

            this.guideService?.Dispose();
            this.guideService = null;

            this.logger.Info(this.dependencyInjectionContainer.SessionSummaryService?.GetSummaryLine() ?? "This session: nothing completed");

            // Disabled by the player: routes off, then the save, so the file never says a route is on that was just turned
            // off. When Blish itself closes, Pathing never saves the change, so the records are kept instead and the next
            // start turns the routes off (SettleLastSession).
            if (this.huntRevertOnUnload.Value && !this.BlishIsClosing())
            {
                this.dependencyInjectionContainer.HuntService?.RevertAllForUnload();
            }

            this.SavePersistentInformation();

            // ShowCornerIcon's SettingEntry and the keybind's KeyBinding value both outlive the module
            // instance (same class as Phase 11's autoSave.SettingChanged leak) -- unsubscribe here.
            this.showCornerIcon.SettingChanged -= this.ShowCornerIcon_SettingChanged;
            this.escClosesOverview.SettingChanged -= this.EscClose_SettingChanged;
            this.escClosesTargetList.SettingChanged -= this.EscClose_SettingChanged;
            this.escClosesInspector.SettingChanged -= this.EscClose_SettingChanged;
            this.escapeForwardingService?.Dispose();
            this.toggleTrackWindowKeyBind.Value.Enabled = false;
            this.toggleTrackWindowKeyBind.Value.Activated -= this.ToggleTrackWindowKeyBind_Activated;

            this.RemoveCornerIcon();
            this.window?.Dispose();
            this.overviewWindow?.Dispose();
            this.supportSender?.Dispose();
            this.usageServer?.Dispose();
            UsageReportWindow.CloseCurrent();
            PackHintWindow.CloseCurrent();
            HelpWindow.CloseCurrent();
            HelpWindow.Textures = null;
            HelpWindow.Opened = null;

            this.dependencyInjectionContainer.HuntService?.Dispose();
            this.dependencyInjectionContainer.RoutePartsService?.RestoreAll();

            // A pass still running ends here; what didn't run stays in the snapshot for Restore, and a profile is put on again at
            // the next start.
            (this.dependencyInjectionContainer.PathingBridge as PathingBridge)?.CancelPasses();

            // CurrentMapService subscribes to the Blish-wide static Gw2Mumble.CurrentMap.MapChanged event;
            // without unsubscribing here, that handler (and everything it closes over -- this Module
            // instance included) keeps running after the module is disabled instead of being cleaned up,
            // which is why toasts/logging/polling kept firing on a "disabled" module.
            if (this.dependencyInjectionContainer.CurrentMapService != null)
            {
                this.dependencyInjectionContainer.CurrentMapService.Changed -= this.CurrentMapService_Changed;
                this.dependencyInjectionContainer.CurrentMapService.Dispose();
            }

            this.dependencyInjectionContainer.InspectorWindowManager?.Dispose();

            this.dependencyInjectionContainer.AchievementService?.Dispose();
            this.dependencyInjectionContainer.StoryService?.Dispose();
            this.dependencyInjectionContainer.PersistenceService?.Dispose();
            Wisp.Services.AchievementLock.Icon = null;
            Wisp.Services.AchievementLock.GameIcon = null;
            this.dependencyInjectionContainer.TextureService?.Dispose();

            // Last, after every task that reads these tokens has been told to stop.
            lock (this.saveDebounceLock)
            {
                this.saveDebounceCts?.Dispose();
                this.saveDebounceCts = null;
            }
            this.cts?.Dispose();
        }

        private void SavePersistentInformation()
        {
            var location = this.window?.Location ?? new Point(-1, -1);

            // For GitHub issue #4 (see Unload). The "different window instance" hypothesis this used to
            // log a hash code for is already ruled out there.
            this.logger.Debug($"SavePersistentInformation: window={(this.window is null ? "null" : "exists")} Location=X:{location.X} Y:{location.Y} Visible={this.window?.Visible}");

            this.dependencyInjectionContainer.PersistenceService?.Save(
                location.X,
                location.Y,
                this.window?.IsOpenOrHeldHidden ?? this.dependencyInjectionContainer.PersistenceService.Get()?.ShowTrackWindow ?? false,
                this.window?.CompactSize.X ?? -1,
                this.window?.CompactSize.Y ?? -1,
                this.overviewWindow?.Size.X ?? -1,
                this.overviewWindow?.Size.Y ?? -1,
                this.window?.PlacementIntent);
        }
    }
}
