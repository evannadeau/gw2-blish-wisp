using Blish_HUD;
using Blish_HUD.Modules.Managers;
using Blish_HUD.Settings;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Services.Factories;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.Services
{
    public class DependencyInjectionContainer
    {
        private readonly Gw2ApiManager gw2ApiManager;
        private readonly ContentsManager contentsManager;
        private readonly ContentService contentService;
        private readonly DirectoriesManager directoriesManager;
        private readonly Logger logger;
        private readonly GraphicsService graphicsService;

        public IAchievementTrackerService AchievementTrackerService { get; set; }

        public IAchievementCardFactory AchievementCardFactory { get; set; }

        public IAchievementItemOverviewFactory AchievementItemOverviewFactory { get; set; }

        public IAchievementService AchievementService { get; set; }

        public ITextureService TextureService { get; set; }

        public IPersistenceService PersistenceService { get; private set; }
        
        // Phase 48: replaces SubPageInformationWindowManager -- the embedded derived_subpages.json
        // instead of the 70 MB subPages.json download.
        public IWikiSubpageDataService WikiSubpageDataService { get; set; }

        // Phase 45. Reached from the Target List's row click (ShowAchievement) and from Module.Update /
        // Unload.
        public IInspectorWindowManager InspectorWindowManager { get; set; }

        public IFormattedLabelHtmlService FormattedLabelHtmlService { get; set; }

        public IExternalImageService ExternalImageService { get; set; }

        public ICurrentMapService CurrentMapService { get; set; }

        public IHereService HereService { get; set; }

        public IHereExclusionService HereExclusionService { get; private set; }

        public IDismissedPinService DismissedPinService { get; private set; }

        // Phase 33a: the Here list's cap, read by HereView and Module's toast path. Default 10 --
        // the product rule's cap stays the default.
        public SettingEntry<int> HereCap { get; private set; }

        public IPathingBridge PathingBridge { get; private set; }

        public IHuntService HuntService { get; private set; }

        // 0.13.0: the No Spoilers buttons (Hide all, Restore, Hide story items).
        public PathingHideService PathingHideService { get; private set; }

        // 0.22.0: named Pathing profiles, with a layer per character.
        public PathingProfileService PathingProfileService { get; private set; }

        // 0.20.0: points, paths or both for a shown route.
        public RoutePartsService RoutePartsService { get; private set; }

        public SettingEntry<RouteParts> RouteParts { get; set; }

        // 0.21.0: a Target List per character.
        public CharacterSwitchService CharacterSwitchService { get; private set; }

        public SettingEntry<bool> TargetListPerCharacter { get; set; }

        public ISessionSummaryService SessionSummaryService { get; set; }

        public IBitAlignmentService BitAlignmentService { get; private set; }

        // 1.1.0: what an achievement gives, and the filter for it in the Wisp window.
        public AchievementBadges AchievementBadges { get; private set; }

        public BadgeFilterChoice BadgeFilterChoice { get; } = new BadgeFilterChoice();

        // 1.1.0: what the player does in the windows, for the usage stats.
        public PlayerActions PlayerActions { get; } = new PlayerActions();

        public IMarkerPackIndexService MarkerPackIndexService { get; private set; }

        public IGatheredPinService GatheredPinService { get; private set; }

        public INearestObjectiveService NearestObjectiveService { get; private set; }

        public IWikiLocationService WikiLocationService { get; private set; }

        // 0.7.0: parent achievements and "go to <map>".
        public IObjectiveHintService ObjectiveHintService { get; private set; }

        // 0.2.0: the Story tab's data -- public story data plus the current character's quest ids.
        public IStoryService StoryService { get; private set; }

        // 0.19.9: HuntRevertOnUnload's value, set by the module before InitializeAsync.
        public bool RevertRoutesFromLastSession { get; set; }

        // 0.12.4: the Inspector's text-size setting, set by the module before InitializeAsync.
        public SettingEntry<TextSizeStep> InspectorTextSize { get; set; }

        public SettingEntry<bool> InspectorOverlay { get; set; }

        public SettingEntry<int> InspectorOverlayOpacity { get; set; }

        // 0.12.8: the Inspector's background style, height mode and in-combat hiding.
        public SettingEntry<WindowBackgroundStyle> InspectorBackground { get; set; }

        public SettingEntry<WindowHeightMode> InspectorHeightMode { get; set; }

        public SettingEntry<bool> InspectorHideInCombat { get; set; }


        public DependencyInjectionContainer(Gw2ApiManager gw2ApiManager, ContentsManager contentsManager, ContentService contentService, DirectoriesManager directoriesManager, Logger logger, GraphicsService graphicsService)
        {
            this.gw2ApiManager = gw2ApiManager;
            this.contentsManager = contentsManager;
            this.contentService = contentService;
            this.directoriesManager = directoriesManager;
            this.logger = logger;
            this.graphicsService = graphicsService;
        }

        public async Task InitializeAsync(SettingEntry<PackItemsMode> packItems, SettingEntry<HereGuidanceFilter> hereGuidanceFilter, SettingEntry<int> hereCap, CancellationToken cancellationToken = default)
        {
            this.ExternalImageService = new ExternalImageService(this.graphicsService, this.logger);
            this.TextureService = new TextureService(this.contentService, this.contentsManager);
            this.CurrentMapService = new CurrentMapService(this.gw2ApiManager, this.logger);

            var achievementService = new AchievementService(this.contentsManager, this.gw2ApiManager, this.logger, this.directoriesManager, () => this.PersistenceService, this.TextureService, () => this.BitAlignmentService);
            this.AchievementService = achievementService;

            // Constructed right after AchievementService, since it needs the wiki data (AchievementsById)
            // -- and threaded back into AchievementService via the lazy Func above (same shape as
            // PersistenceService's own forward reference) so HasFinishedAchievementBit/
            // ToggleManualCompleteStatus can reach it without a real constructor cycle.
            this.BitAlignmentService = new BitAlignmentService(this.AchievementService, this.gw2ApiManager, this.logger);
            this.AchievementBadges = BadgeSource.Create(this.gw2ApiManager, this.AchievementService, this.BitAlignmentService, this.logger);
            this.MarkerPackIndexService = new MarkerPackIndexService(this.directoriesManager, this.logger);
            this.WikiSubpageDataService = new WikiSubpageDataService(this.contentsManager, this.logger);
            var mapCatalogService = new MapCatalogService(this.gw2ApiManager, this.logger);
            var stepPlacesService = new StepPlacesService(this.AchievementService, mapCatalogService, this.logger);
            this.WikiLocationService = new WikiLocationService(this.AchievementService, this.WikiSubpageDataService, this.BitAlignmentService, this.CurrentMapService, stepPlacesService, this.logger);
            var dismissedPinService = new DismissedPinService(
                m => this.logger.Debug(m),
                m => this.logger.Info(m),
                // Until the progress is in, as if done: otherwise what was dropped would show until then.
                (achievementId, step) => !this.AchievementService.HasProgress || this.AchievementService.HasFinishedBitIndex(achievementId, step));
            this.DismissedPinService = dismissedPinService;
            this.GatheredPinService = new GatheredPinService(this.directoriesManager, this.logger);
            this.NearestObjectiveService = new NearestObjectiveService(this.MarkerPackIndexService, this.AchievementService, this.BitAlignmentService, this.WikiLocationService, this.CurrentMapService, this.DismissedPinService, this.GatheredPinService, stepPlacesService, mapCatalogService, this.logger);

            // Before ObjectiveHintService, which reads its story instances.
            this.StoryService = new StoryService(this.gw2ApiManager, this.directoriesManager, this.logger);
            this.ObjectiveHintService = new ObjectiveHintService(this.AchievementService, this.BitAlignmentService, this.NearestObjectiveService, this.WikiLocationService, this.WikiSubpageDataService, this.MarkerPackIndexService, this.CurrentMapService, mapCatalogService, this.StoryService);

            // Phase 31: constructed before HereService, which takes it as a dependency.
            var hereExclusionService = new HereExclusionService(this.logger);
            this.HereExclusionService = hereExclusionService;

            this.HereService = new HereService(this.AchievementService, this.CurrentMapService, this.gw2ApiManager, this.BitAlignmentService, this.MarkerPackIndexService, this.NearestObjectiveService, this.HereExclusionService, this.DismissedPinService, stepPlacesService, hereGuidanceFilter, this.logger, this.contentsManager);
            this.HereCap = hereCap;
            this.PathingBridge = new PathingBridge(this.logger);

            this.FormattedLabelHtmlService = new FormattedLabelHtmlService(this.contentsManager, this.ExternalImageService, this.PlayerActions);
            var achievementTrackerService = new AchievementTrackerService(this.logger);
            this.AchievementTrackerService = achievementTrackerService;

            // SessionSummaryService needs AchievementTrackerService (Phase 16, to sweep a stale tracked-
            // and-Done set at baseline), so it's constructed after it now rather than alongside HereService.
            this.SessionSummaryService = new SessionSummaryService(this.AchievementService, this.BitAlignmentService, this.AchievementTrackerService, this.logger);

            // Constructed after AchievementTrackerService (Phase 16) -- needs it, MarkerPackIndexService
            // and PathingBridge, all already available above.
            // Module pushes PackItems changes in with ModeChanged (and unsubscribes on unload).
            var huntService = new HuntService(this.PathingBridge, this.MarkerPackIndexService, this.AchievementTrackerService, this.CurrentMapService, () => packItems.Value, m => this.logger.Debug(m), m => this.logger.Info(m));
            this.HuntService = huntService;

            this.RoutePartsService = new RoutePartsService(this.PathingBridge, huntService, this.MarkerPackIndexService, this.AchievementTrackerService, () => this.RouteParts?.Value ?? Wisp.Models.RouteParts.PointsOnly, () => this.CurrentMapService.MapId, this.NearestObjectiveService.IsDoneOn, m => this.logger.Info(m));

            this.CharacterSwitchService = new CharacterSwitchService(this.AchievementTrackerService, huntService, this.RoutePartsService, () => this.TargetListPerCharacter?.Value ?? false, () => GameService.Gw2Mumble.PlayerCharacter.Name, m => this.logger.Info(m));

            var storyJournal = new StoryJournalSource(this.directoriesManager, this.logger);
            this.PathingHideService = new PathingHideService(this.PathingBridge, huntService, new PathingSnapshotStore(this.directoriesManager, this.logger), storyJournal.GetAsync, () => packItems.Value, ToMainThread, m => this.logger.Info(m));

            var profileStore = new PathingProfileStore(() => System.IO.Path.Combine(this.directoriesManager.GetFullDirectoryPath(ModuleConstants.DataDirectoryName), "profiles"), m => this.logger.Warn(m));
            this.PathingProfileService = new PathingProfileService(this.PathingBridge, huntService, this.PathingHideService, profileStore, () => packItems.Value, () => GameService.Gw2Mumble.PlayerCharacter.Name, ToMainThread, m => this.logger.Info(m));

            this.AchievementCardFactory = new AchievementCardFactory(this.AchievementTrackerService, this.AchievementService, this.TextureService, this.HuntService, this.NearestObjectiveService, this.CurrentMapService, this.ObjectiveHintService, this.RoutePartsService, this.CharacterSwitchService, this.AchievementBadges);
            this.InspectorWindowManager = new InspectorWindowManager(this.graphicsService, this.contentsManager, this.AchievementService, this.WikiSubpageDataService, this.BitAlignmentService, this.HuntService, this.NearestObjectiveService, this.DismissedPinService, this.CurrentMapService, this.FormattedLabelHtmlService, this.ExternalImageService, this.AchievementTrackerService, this.ObjectiveHintService, this.TextureService, () => this.PersistenceService, this.InspectorTextSize, this.InspectorOverlay, this.InspectorOverlayOpacity, this.InspectorBackground, this.InspectorHeightMode, this.InspectorHideInCombat, this.RoutePartsService, this.CharacterSwitchService, this.AchievementBadges, this.PlayerActions);
            this.AchievementItemOverviewFactory = new AchievementItemOverviewFactory(this.AchievementCardFactory, this.AchievementService, this.BitAlignmentService);
            var persistenceService = new PersistenceService(this.directoriesManager, achievementTrackerService, this.logger, achievementService, this.HuntService, this.HereExclusionService, this.DismissedPinService, this.StoryService, this.RoutePartsService, this.CharacterSwitchService);
            this.PersistenceService = persistenceService;

            await this.HereService.LoadAsync(cancellationToken);
            await this.AchievementBadges.LoadAsync(() => this.contentsManager.GetFileStream(AchievementBadges.FileName));
            await achievementService.LoadAsync(cancellationToken);
            await this.WikiSubpageDataService.LoadAsync(cancellationToken);

            // 0.25.0: here, on a pool thread, so the Target List's first refresh doesn't have to do it on the UI thread.
            var warm = System.Diagnostics.Stopwatch.StartNew();
            this.WikiLocationService.Warm();
            this.ObjectiveHintService.Warm();
            this.logger.Debug($"Startup timing: wiki places and parent achievements took {warm.ElapsedMilliseconds} ms");

            // Not awaited: Here works without the pack index and picks it up via Changed once this
            // finishes (Ready starts false). Started after the wiki data load rather than in parallel
            // with it so a slow pack parse doesn't compete with achievement data for the module's
            // startup I/O.
            _ = Task.Run(() => this.MarkerPackIndexService.LoadAsync(cancellationToken), cancellationToken);

            // Fetched up front so cards built later can already name other maps.
            _ = Task.Run(() => mapCatalogService.LoadAsync(cancellationToken), cancellationToken);

            // Before the data load so the saved pins and seen quest ids are in place for the first compute.
            this.StoryService.LoadState(this.PersistenceService);

            // Not awaited either: the Story tab shows "loading" until it lands, and instance hints appear once it has.
            _ = Task.Run(() => this.StoryService.LoadAsync(cancellationToken), cancellationToken);

            achievementTrackerService.Load(this.PersistenceService);

            // The maps that are done before the records, which are compared with what the routes need.
            this.RoutePartsService.Load(this.PersistenceService.Get().RouteParts, this.PersistenceService.Get().DoneMaps);
            huntService.Load(this.PersistenceService.Get().HuntEnabledNamespaces, this.PersistenceService.Get().PackItemsRevealed, this.RevertRoutesFromLastSession, this.PersistenceService.Get().HandShown, this.PersistenceService.Get().UntickedAsDone);
            this.CharacterSwitchService.Load(this.PersistenceService.Get().LiveCharacter, this.PersistenceService.Get().Characters, this.RevertRoutesFromLastSession, this.PersistenceService.Get().ForAll, this.PersistenceService.Get().TurnedOffOn);
            this.PathingProfileService.Load();
            hereExclusionService.Load(this.PersistenceService);
            dismissedPinService.Load(this.PersistenceService.Get().DismissedPins);
            persistenceService.MarkRestored();
        }

        // Completes on Blish's main thread, in its queued-update loop; an awaiting caller carries on there.
        private static Task ToMainThread()
        {
            var tcs = new TaskCompletionSource<bool>();
            GameService.Overlay.QueueMainThreadUpdate(_ => tcs.TrySetResult(true));
            return tcs.Task;
        }
    }
}
