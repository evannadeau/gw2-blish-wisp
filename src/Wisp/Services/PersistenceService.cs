using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Modules.Managers;
using Wisp.Interfaces;
using Wisp.Models.Persistence;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.Services
{
    public class PersistenceService : IPersistenceService
    {
        private const string SAVE_FILE_NAME = "persistanceStorage.json";
        private readonly DirectoriesManager directoriesManager;
        private readonly AchievementTrackerService achievementTrackerService;
        private readonly Logger logger;
        private readonly AchievementService achievementService;
        private readonly IHuntService huntService;
        private readonly IHereExclusionService hereExclusionService;
        private readonly IDismissedPinService dismissedPinService;
        private readonly IStoryService storyService;
        private readonly IRoutePartsService routePartsService;
        private readonly CharacterSwitchService characterSwitchService;
        private Storage storage;
        private DateTime? lastKnownFileWriteTimeUtc;
        private volatile bool restored;
        private volatile bool unreadable;
        private SaveFile<Storage> saveFile;

        // The save a few seconds after a change runs on another thread, and may still be at it when Wisp is turned off.
        private readonly object saveLock = new object();

        public PersistenceService(
            DirectoriesManager directoriesManager,
            AchievementTrackerService achievementTrackerService,
            Logger logger,
            AchievementService achievementService,
            IHuntService huntService,
            IHereExclusionService hereExclusionService,
            IDismissedPinService dismissedPinService,
            IStoryService storyService,
            IRoutePartsService routePartsService,
            CharacterSwitchService characterSwitchService)
        {
            this.directoriesManager = directoriesManager;
            this.achievementTrackerService = achievementTrackerService;
            this.logger = logger;
            this.achievementService = achievementService;
            this.huntService = huntService;
            this.hereExclusionService = hereExclusionService;
            this.dismissedPinService = dismissedPinService;
            this.storyService = storyService;
            this.routePartsService = routePartsService;
            this.characterSwitchService = characterSwitchService;
        }

        public void Dispose()
        {
        }

        // 0.21.0: every service has its saved state back. Until then a save (Wisp turned off or Blish closed while it was
        // still starting) would write empty lists over the player's.
        public void MarkRestored() => this.restored = true;

        private string GetSaveFilePath()
        {
            var safeFolder = this.directoriesManager.GetFullDirectoryPath(ModuleConstants.DataDirectoryName);
            return System.IO.Path.Combine(safeFolder, SAVE_FILE_NAME);
        }

        private SaveFile<Storage> File => this.saveFile ?? (this.saveFile = new SaveFile<Storage>(this.GetSaveFilePath(), (ex, message) => this.logger.Warn(ex, message)));

        public void Save(int achievementTrackWindowLocationX, int achievementTrackWindowLocationY, bool showTrackWindow, int trackWindowCompactWidth, int trackWindowCompactHeight, int overviewWindowWidth = -1, int overviewWindowHeight = -1, PlacementFractions? placement = null)
        {
            lock (this.saveLock)
            {
                this.SaveNow(achievementTrackWindowLocationX, achievementTrackWindowLocationY, showTrackWindow, trackWindowCompactWidth, trackWindowCompactHeight, overviewWindowWidth, overviewWindowHeight, placement);
            }
        }

        private void SaveNow(int achievementTrackWindowLocationX, int achievementTrackWindowLocationY, bool showTrackWindow, int trackWindowCompactWidth, int trackWindowCompactHeight, int overviewWindowWidth, int overviewWindowHeight, PlacementFractions? placement)
        {
            if (!this.restored)
            {
                this.logger.Info($"Not saving {SAVE_FILE_NAME}: Wisp hadn't finished starting.");
                return;
            }

            if (this.unreadable)
            {
                this.logger.Warn($"Not saving {SAVE_FILE_NAME}: it couldn't be read at startup.");
                return;
            }

            var file = this.GetSaveFilePath();

            if (System.IO.File.Exists(file) && this.lastKnownFileWriteTimeUtc.HasValue &&
                System.IO.File.GetLastWriteTimeUtc(file) > this.lastKnownFileWriteTimeUtc.Value)
            {
                this.logger.Info($"{SAVE_FILE_NAME} changed on disk since our last save (likely an external edit) -- merging before writing.");

                try
                {
                    this.TakeOverFromDisk();
                }
                catch (Exception ex)
                {
                    this.logger.Error(ex, $"Couldn't merge {SAVE_FILE_NAME}.");
                }
            }

            try
            {
                var storage = new Storage();

                // Phase 56 (review item 23): a deep copy under the same lock the two AchievementService
                // mutators take -- this runs on the autosave/debounce thread while a tick or the poll
                // can be editing the live dictionary, and a collision threw the whole save away.
                lock (this.achievementService.ManualCompletedSync)
                {
                    storage.ManualCompletedAchievements = this.achievementService.ManualCompletedAchievements
                        .ToDictionary(kv => kv.Key, kv => new List<int>(kv.Value));
                }

                // 0.21.0: under the switch's lock, so the lists and the names they're under belong together.
                lock (this.characterSwitchService.SyncRoot)
                {
                    // Snapshot before enumerating -- Save() can run on the autosave background thread while
                    // the main thread is concurrently mutating these same collections (tracking/untracking
                    // achievements).
                    storage.TrackedAchievements.AddRange(this.achievementTrackerService.ActiveAchievements.ToList());

                    storage.HuntEnabledNamespaces = this.huntService.HuntEnabledNamespaces.ToDictionary(kv => kv.Key, kv => new List<string>(kv.Value));
                    storage.PackItemsRevealed = this.huntService.PackItemsRevealed.ToDictionary(kv => kv.Key, kv => new List<string>(kv.Value));

                    // After the records: a route hidden or shown in between then loads as just that (HuntService.Load).
                    storage.HandShown = this.huntService.RevealedIds.ToList();

                    // After the records too: a category unticked in between is then in both, and HuntService sorts that out.
                    storage.UntickedAsDone = this.huntService.UntickedAsDone.ToDictionary(kv => kv.Key, kv => kv.Value);
                    storage.DoneMaps = this.routePartsService.DoneMaps.ToDictionary(kv => kv.Key, kv => kv.Value);

                    storage.RouteParts = this.routePartsService.Choices.ToDictionary(kv => kv.Key, kv => kv.Value);

                    storage.LiveCharacter = this.characterSwitchService.LiveCharacter;
                    storage.Characters = this.characterSwitchService.Snapshot();
                    storage.TurnedOffOn = this.characterSwitchService.TurnedOffOn;

                    // An item untracked in between is in neither.
                    storage.ForAll = this.characterSwitchService.ForAll.Where(storage.TrackedAchievements.Contains).ToList();
                }

                // Phase 31: contributed from the service, not carried over from the previous Storage --
                // this method rebuilds Storage from scratch every time.
                storage.HiddenAchievements = this.hereExclusionService.HiddenAchievementIds.ToList();
                storage.SnoozedAchievements = this.hereExclusionService.SnoozedUntilUtc.ToDictionary(kv => kv.Key, kv => kv.Value);

                storage.DismissedPins = this.dismissedPinService.Snapshot();

                // 0.3.0: the Story tab's per-character pin and last-seen quest ids.
                storage.StoryCharacters = this.storyService?.SnapshotState() ?? this.Get().StoryCharacters ?? new Dictionary<string, Models.Persistence.StoryCharacterState>();

                storage.TrackWindowLocationX = achievementTrackWindowLocationX;
                storage.TrackWindowLocationY = achievementTrackWindowLocationY;
                storage.ShowTrackWindow = showTrackWindow;
                storage.TrackWindowCompactWidth = trackWindowCompactWidth;
                storage.TrackWindowCompactHeight = trackWindowCompactHeight;

                // 0.12.3: screen-relative placement. A caller that has none (null) keeps what is already stored
                // rather than wiping it. Only this small file is written, never the achievement data.
                var previous = this.Get();
                var fractions = placement.HasValue && placement.Value.IsValid
                    ? placement.Value
                    : new PlacementFractions(previous.TrackWindowLocationXFraction, previous.TrackWindowLocationYFraction, previous.TrackWindowWidthFraction, previous.TrackWindowHeightFraction);
                storage.TrackWindowLocationXFraction = fractions.X;
                storage.TrackWindowLocationYFraction = fractions.Y;
                storage.TrackWindowWidthFraction = fractions.W;
                storage.TrackWindowHeightFraction = fractions.H;

                storage.NotesSeen = previous.NotesSeen;
                storage.AllCharactersFolded = previous.AllCharactersFolded;
                storage.TargetListMaxRows = previous.TargetListMaxRows;

                // 0.12.4: the Inspector's and the Wisp window's placements are kept by SetWindowPlacement; carry them over.
                storage.InspectorXFraction = previous.InspectorXFraction;
                storage.InspectorYFraction = previous.InspectorYFraction;
                storage.InspectorWidthFraction = previous.InspectorWidthFraction;
                storage.InspectorHeightFraction = previous.InspectorHeightFraction;
                storage.OverviewXFraction = previous.OverviewXFraction;
                storage.OverviewYFraction = previous.OverviewYFraction;
                storage.OverviewWidthFraction = previous.OverviewWidthFraction;
                storage.OverviewHeightFraction = previous.OverviewHeightFraction;

                // Phase 42: this method rebuilds Storage from scratch every call, but not every caller
                // knows the Wisp window's current size -- AchievementTrackWindow.PersistWindowState()
                // (the Target List's own "Save now") calls this too, with the sentinel default, and would
                // otherwise wipe the Wisp size back to -1 every time. Preserve the last-known value
                // instead of overwriting it with a caller's "I don't know" default.
                storage.OverviewWindowWidth = overviewWindowWidth > 0 ? overviewWindowWidth : this.Get().OverviewWindowWidth;
                storage.OverviewWindowHeight = overviewWindowHeight > 0 ? overviewWindowHeight : this.Get().OverviewWindowHeight;

                this.File.Write(storage);
                this.storage = storage;
                this.NoteWriteTime();
            }
            catch (UnauthorizedAccessException ex)
            {
                // Phase 56 (review item 12): Controlled Folder Access on a OneDrive-redirected Documents
                // folder is the usual cause -- every track/untrack, hide/snooze and window position was
                // being lost with only a log line to show for it. Blish's dialog de-duplicates by path, so
                // the 5-minute autosave doesn't nag. Warn, not Error (2.0.4): the user's environment, not
                // ours to fix, and the dialog already tells them.
                this.logger.Warn(ex, $"Access denied writing {SAVE_FILE_NAME}; nothing tracked this session will survive a restart.");
                Blish_HUD.Debug.Contingency.NotifyFileSaveAccessDenied(file, "save your tracked achievements");
            }
            catch (Exception ex)
            {
                this.logger.Error(ex, "Exception occured on saving persistent information");
            }
        }

        // 0.12.4: remember a window's placement in memory; the next Save() writes it. Only the Inspector and the
        // Wisp window use this; the Target List's own placement goes through Save's placement argument.
        public void SetWindowPlacement(string windowId, PlacementFractions f)
        {
            if (!f.IsValid)
            {
                return;
            }

            var current = this.Get();

            if (windowId == WindowIds.Inspector)
            {
                current.InspectorXFraction = f.X;
                current.InspectorYFraction = f.Y;
                current.InspectorWidthFraction = f.W;
                current.InspectorHeightFraction = f.H;
            }
            else if (windowId == WindowIds.Overview)
            {
                current.OverviewXFraction = f.X;
                current.OverviewYFraction = f.Y;
                current.OverviewWidthFraction = f.W;
                current.OverviewHeightFraction = f.H;
            }
        }

        private static void CopyWindowPlacements(Storage from, Storage to)
        {
            to.InspectorXFraction = from.InspectorXFraction;
            to.InspectorYFraction = from.InspectorYFraction;
            to.InspectorWidthFraction = from.InspectorWidthFraction;
            to.InspectorHeightFraction = from.InspectorHeightFraction;
            to.OverviewXFraction = from.OverviewXFraction;
            to.OverviewYFraction = from.OverviewYFraction;
            to.OverviewWidthFraction = from.OverviewWidthFraction;
            to.OverviewHeightFraction = from.OverviewHeightFraction;
        }

        public Storage Get()
        {
            try
            {
                if (this.storage is null)
                {
                    lock (this.saveLock)
                    {
                        this.storage = this.storage ?? this.ReadStorageFromDisk();
                    }
                }

                return this.storage;
            }
            catch (Exception ex)
            {
                this.logger.Error(ex, "Exception occured on reading persistent information");
                return new Storage();
            }
        }

        // Another program or a second Blish saved since we did. What's newly tracked there is taken over, and nothing tracked here is
        // dropped for not being there.
        private void TakeOverFromDisk()
        {
            var (state, theirs) = this.File.Read();

            if (state != SaveFileState.Read)
            {
                this.logger.Warn($"{SAVE_FILE_NAME} changed on disk, but couldn't be read ({state}); saving what this session has.");
                return;
            }

            // Window placements, a fold, a dragged maximum and a dismissed note not yet written must survive.
            if (this.storage != null)
            {
                CopyWindowPlacements(this.storage, theirs);
                theirs.NotesSeen = this.storage.NotesSeen;
                theirs.AllCharactersFolded = this.storage.AllCharactersFolded;
                theirs.TargetListMaxRows = this.storage.TargetListMaxRows;
            }

            this.storage = theirs;

            var known = new List<int>();
            foreach (var achievementId in theirs.TrackedAchievements)
            {
                if (this.achievementService.Achievements != null && !this.achievementService.Achievements.Any(x => x.Id == achievementId))
                {
                    this.logger.Warn($"{SAVE_FILE_NAME}: rejecting tracked id {achievementId} -- not found in wiki achievement data.");
                    continue;
                }

                known.Add(achievementId);
            }

            this.characterSwitchService.Merge(theirs.LiveCharacter, known, theirs.ForAll);
            this.logger.Info($"Merged {known.Count} tracked achievement(s) from {SAVE_FILE_NAME}.");
        }

        private Storage ReadStorageFromDisk()
        {
            var (state, saved) = this.File.Read();
            this.NoteWriteTime();

            switch (state)
            {
                case SaveFileState.New:
                    // A new install: nothing is news.
                    return new Storage { NotesSeen = WhatsNew.Latest };

                case SaveFileState.Unreadable:
                    // The lists are most likely fine in there, so nothing may be written over them.
                    this.unreadable = true;
                    Notify("Wisp: couldn't open your saved data, so nothing is saved this time. Restart Blish to try again.");
                    return new Storage { NotesSeen = WhatsNew.Latest };

                case SaveFileState.ReadBackup:
                    Notify("Wisp: your saved data was damaged, so the save before it was used.");
                    return saved;

                case SaveFileState.Damaged:
                    Notify($"Wisp: saved data was unreadable and was reset. A backup was kept as {SAVE_FILE_NAME}.bad");
                    return new Storage();

                default:
                    return saved;
            }
        }

        private void NoteWriteTime()
        {
            var file = this.GetSaveFilePath();
            this.lastKnownFileWriteTimeUtc = System.IO.File.Exists(file) ? System.IO.File.GetLastWriteTimeUtc(file) : (DateTime?)null;
        }

        // This can run on another thread.
        private static void Notify(string text)
            => GameService.Overlay.QueueMainThreadUpdate(gameTime =>
                ScreenNotification.ShowNotification(text, ScreenNotification.NotificationType.Warning, null, 8));
    }
}
