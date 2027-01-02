using Blish_HUD;
using Blish_HUD.Modules.Managers;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.WikiData.Achievement;
using Flurl.Http;
using Gw2Sharp.WebApi.V2.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.Services
{
    public class AchievementService : IAchievementService, IDisposable
    {
        // Served from our own public data repo (evannadeau/gw2-blish-wisp-data), 2026-12-15 --
        // byte-identical to the files cached installs already hold, so they re-verify without redownloading.
        private const string DataVersionUrl = "https://raw.githubusercontent.com/evannadeau/gw2-blish-wisp-data/main/data/version.json";
        private const string AchievementDataUrl = "https://raw.githubusercontent.com/evannadeau/gw2-blish-wisp-data/main/data/achievement_data.json";
        private const string AchievementTablesUrl = "https://raw.githubusercontent.com/evannadeau/gw2-blish-wisp-data/main/data/achievement_tables.json";
        private const string VersionFileName = "version.json";
        private const string AchievementDataFileName = "achievement_data.json";
        private const string AchievementTablesFileName = "achievement_tables.json";

        private readonly ContentsManager contentsManager;
        private readonly Gw2ApiManager gw2ApiManager;
        private readonly Logger logger;
        private readonly DirectoriesManager directoriesManager;
        private readonly Func<IPersistenceService> getPersistenceService;
        private readonly ITextureService textureService;
        private readonly Func<IBitAlignmentService> getBitAlignmentService;
        private Task trackAchievementProgressTask;
        private bool permissionsWarningLogged;
        private bool loadRetryScheduled;
        // Set when the last player-achievements fetch threw, cleared when one succeeds.
        private volatile bool playerAchievementsLoadFailed;
        private volatile bool subtokenReceived;

        // 0.27.0: set after the progress itself, under progressSync. Whoever sees Account here sees the account's progress.
        private volatile ProgressSource progressSource;
        private readonly object progressSync = new object();
        private readonly SavedProgressStore savedProgress;

        // The saved progress this session began with, and how much of it had reset when it was last shown.
        private volatile SavedProgress startedFrom;
        private int savedResetCount;

        // 1.1.0: whose progress it is, under progressSync, and what Wisp last had of the accounts that were here before.
        private readonly ProgressOwner owner = new ProgressOwner();
        private readonly Dictionary<string, IReadOnlyDictionary<int, AccountAchievement>> progressBefore = new Dictionary<string, IReadOnlyDictionary<int, AccountAchievement>>();
        private volatile Func<int, bool> oldNews = _ => false;
        private volatile bool savedStateRead;

        // The API's latest answer, for the save.
        private static readonly TimeSpan SaveDelay = TimeSpan.FromSeconds(3);
        private readonly object saveSync = new object();
        private Answer lastAnswer;
        private int saveTicket;
        private CancellationTokenSource trackAchievementProgressCancellationTokenSource;
        private readonly CancellationTokenSource apiAchievementsCancellationTokenSource = new CancellationTokenSource();

        public Dictionary<int, List<int>> ManualCompletedAchievements { get; set; } = new Dictionary<int, List<int>>();

        // Phase 56 (review item 23): held while ManualCompletedAchievements or one of its lists is
        // edited (a manual tick on the main thread, the poll on the pool) and while PersistenceService
        // snapshots it for a save. A separate object because the dictionary itself is replaced on load.
        public object ManualCompletedSync { get; } = new object();

        public IEnumerable<AccountAchievement> PlayerAchievements { get; private set; }

        public IReadOnlyDictionary<int, AccountAchievement> PlayerAchievementsById { get; private set; } = new Dictionary<int, AccountAchievement>();

        public bool HasProgress => this.PlayerAchievements != null;

        public AchievementApiStatus ApiStatus => ProgressRule.Status(
            this.progressSource,
            this.subtokenReceived,
            () => this.gw2ApiManager.HasPermissions(new[] { TokenPermission.Account, TokenPermission.Progression }),
            this.playerAchievementsLoadFailed);

        public event Action ApiStatusChanged;

        public void MarkSubtokenReceived()
        {
            if (this.subtokenReceived)
            {
                return;
            }

            this.subtokenReceived = true;
            this.ApiStatusChanged?.Invoke();
        }

        public int AccountSwitches
        {
            get
            {
                lock (this.progressSync)
                {
                    return this.owner.Switches;
                }
            }
        }

        public bool IsOldNews(int achievementId) => this.oldNews(achievementId);

        public Task OnNewKeyAsync()
        {
            lock (this.progressSync)
            {
                _ = this.owner.NewKey();
            }

            return this.LoadForKeyAsync(this.apiAchievementsCancellationTokenSource.Token);
        }

        public IReadOnlyList<AchievementTableEntry> Achievements { get; private set; }

        public IReadOnlyDictionary<int, AchievementTableEntry> AchievementsById { get; private set; } = new Dictionary<int, AchievementTableEntry>();

        // Lazy: achievement_tables.json is 20.7 MB. Its readers (InspectorWindow's wiki Notes column and
        // Map-column fallback image, Phase 47) are click-driven, so deserializing it eagerly at startup
        // paid for a parse most sessions never
        // use. Set once the download/freshness check has run, same as the other two files.
        private Lazy<Task<IReadOnlyList<CollectionAchievementTable>>> achievementDetailsLazy =
            new Lazy<Task<IReadOnlyList<CollectionAchievementTable>>>(() => Task.FromResult((IReadOnlyList<CollectionAchievementTable>)Array.Empty<CollectionAchievementTable>()));

        public Task<IReadOnlyList<CollectionAchievementTable>> GetAchievementDetailsAsync() => this.achievementDetailsLazy.Value;

        private Func<Task<IReadOnlyList<CollectionAchievementTable>>> readAchievementTables = () => throw new InvalidOperationException("The wiki data isn't loaded yet.");

        public Task<IReadOnlyList<CollectionAchievementTable>> ReadAchievementTablesAsync()
            => this.achievementDetailsLazy.IsValueCreated ? this.achievementDetailsLazy.Value : this.readAchievementTables();

        // The cached file's own last-write time -- a real, auto-updating freshness signal for the wiki
        // Notes column (Phase 47) rather than a hand-typed date that goes stale the next time the data
        // refreshes. UTC because DateTime.MinValue (before LoadAsync has run) needs no timezone thought.
        public DateTime AchievementTablesSnapshotDate { get; private set; }

        public IEnumerable<AchievementGroup> AchievementGroups { get; private set; }

        public IEnumerable<AchievementCategory> AchievementCategories { get; private set; }

        // /v2/achievements/groups names the expansion groups after the product; matched normalized
        // (letters and digits only, lower case) against the account's access list.
        private static readonly HashSet<string> ExpansionGroupKeys = new HashSet<string>(
            new[] { "Heart of Thorns", "Path of Fire", "End of Dragons", "Secrets of the Obscure", "Janthir Wilds", "Visions of Eternity" }
                .Select(ExpansionOwnership.Normalize));

        private IReadOnlyDictionary<int, string> expansionByAchievement = new Dictionary<int, string>();

        // Null until /v2/account answers; the names as the API writes them.
        public IReadOnlyCollection<string> AccountAccess { get; private set; }

        public event Action PlayerAchievementsLoaded;

        public event Action ApiAchievementsLoaded;

        public event Action ApiAchievementsLoadFailed;

        public bool ApiAchievementsFailed { get; private set; }

        public AchievementService(ContentsManager contentsManager, Gw2ApiManager gw2ApiManager, Logger logger, DirectoriesManager directoriesManager, Func<IPersistenceService> getPersistenceService, ITextureService textureService, Func<IBitAlignmentService> getBitAlignmentService)
        {
            this.contentsManager = contentsManager;
            this.gw2ApiManager = gw2ApiManager;
            this.logger = logger;
            this.directoriesManager = directoriesManager;
            this.getPersistenceService = getPersistenceService;
            this.textureService = textureService;
            this.getBitAlignmentService = getBitAlignmentService;
            this.savedProgress = new SavedProgressStore(() => directoriesManager.GetFullDirectoryPath(ModuleConstants.DataDirectoryName), m => logger.Info(m), m => logger.Warn(m));
        }

        // 1.0.0: a step was ticked or unticked by hand, or lost its tick because the API has it now.
        public event Action ManualStepsChanged;

        // The bit parameter is a wiki row index (matches the entries the Inspector iterates),
        // not a raw API bit -- translate through BitAlignmentService before storing, same as
        // HasFinishedAchievementBit below, so ManualCompletedAchievements keeps storing true bit indices.
        public void ToggleManualCompleteStatus(int achievementId, int bit)
        {
            bit = this.getBitAlignmentService().MapRowToBit(achievementId, bit);

            if (bit < 0)
            {
                return;
            }

            if (this.PlayerAchievementsById.TryGetValue(achievementId, out var achievement))
            {
                if (achievement.Done)
                {
                    return;
                }

                if (achievement.Bits?.Contains(bit) ?? false)
                {
                    return;
                }
            }

            lock (this.ManualCompletedSync)
            {
                if (!this.ManualCompletedAchievements.TryGetValue(achievementId, out var achievementBits))
                {
                    achievementBits = new List<int>();
                    this.ManualCompletedAchievements[achievementId] = achievementBits;
                }

                if (achievementBits.Contains(bit))
                {
                    _ = achievementBits.Remove(bit);
                }
                else
                {
                    achievementBits.Add(bit);
                }
            }

            this.ManualStepsChanged?.Invoke();
            this.PlayerAchievementsLoaded?.Invoke();
        }

        private static string ByteArrayToString(byte[] ba)
        {
            StringBuilder hex = new StringBuilder(ba.Length * 2);
            foreach (byte b in ba)
                hex.AppendFormat("{0:x2}", b);
            return hex.ToString();
        }

        private bool CheckMd5(string md5ToCheck, string filePath)
        {
            using (var md5 = MD5.Create())
            using (var fileStream = FileSwap.OpenToRead(filePath))
            {
                return md5ToCheck.Equals(ByteArrayToString(md5.ComputeHash(fileStream)), StringComparison.OrdinalIgnoreCase);
            }
        }

        // Phase 56 (review item 7): download to a temp name and only replace the cached file once the
        // md5 matches -- a dropped transfer used to overwrite the very copy the "continuing with the
        // cached copy" fallback then relied on, and the unconditional deserialize below threw on it.
        private async Task<bool> DownloadFile(string url, string folder, string fileName, string md5)
        {
            var tempName = fileName + ".tmp";
            var tempPath = Path.Combine(folder, tempName);
            var finalPath = Path.Combine(folder, fileName);

            for (var attempt = 1; attempt <= 3; attempt++)
            {
                _ = await url.DownloadFileAsync(folder, tempName);

                if (System.IO.File.Exists(tempPath) && this.CheckMd5(md5, tempPath))
                {
                    FileSwap.Into(tempPath, finalPath);
                    return true;
                }
            }

            TryDeleteQuietly(tempPath);
            this.logger.Warn($"Couldn't download {url}: three attempts, none matched the published md5.");
            return false;
        }

        private static string ReadDataVersion(string dataFolder)
        {
            try
            {
                var metadata = JsonSerializer.Deserialize<AchievementDataMetadata>(System.IO.File.ReadAllText(Path.Combine(dataFolder, VersionFileName)));
                return metadata is null ? "unknown" : metadata.Version.ToString();
            }
            catch (Exception)
            {
                // Log-only; the load above has already succeeded without it.
                return "unknown";
            }
        }

        private static void TryDeleteQuietly(string path)
        {
            try
            {
                if (System.IO.File.Exists(path))
                {
                    System.IO.File.Delete(path);
                }
            }
            catch (Exception)
            {
                // Best effort; a stray .tmp is harmless.
            }
        }

        // Phase 56 (review item 25): a first run with no cached data and no network used to leave the
        // module half-loaded for the whole session with nothing but a log line. One retry on the same
        // five-minute cadence the API paths already use.
        private void ScheduleLoadRetry(CancellationToken cancellationToken)
        {
            if (this.loadRetryScheduled)
            {
                return;
            }

            this.loadRetryScheduled = true;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(TimeSpan.FromMinutes(5), cancellationToken);
                    this.logger.Info("Retrying the achievement data download.");
                    await this.LoadAsync(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    // Module disabled while waiting.
                }
                catch (Exception ex)
                {
                    this.logger.Warn(ex, "The achievement data download retry failed; not retrying again this session.");
                }
            }, cancellationToken);
        }

        public async Task LoadAsync(CancellationToken cancellationToken = default)
        {
            var overallStopwatch = Stopwatch.StartNew();
            this.logger.Debug("Reading saved achievement information");
            var serializerOptions = new JsonSerializerOptions()
            {
                Converters = { new RewardConverter(), new AchievementTableEntryDescriptionConverter(), new CollectionAchievementTableEntryConverter() },
            };

            var dataFolder = this.directoriesManager.GetFullDirectoryPath(ModuleConstants.DataDirectoryName);
            _ = Directory.CreateDirectory(dataFolder);

            var hasCachedFiles =
                System.IO.File.Exists(Path.Combine(dataFolder, VersionFileName)) &&
                System.IO.File.Exists(Path.Combine(dataFolder, AchievementDataFileName)) &&
                System.IO.File.Exists(Path.Combine(dataFolder, AchievementTablesFileName));

            var downloadData = !hasCachedFiles;

            if (hasCachedFiles)
            {
                AchievementDataMetadata githubMetadata = null;
                var stageStopwatch = Stopwatch.StartNew();

                try
                {
                    githubMetadata = await DataVersionUrl.GetJsonAsync<AchievementDataMetadata>();
                    this.logger.Debug($"Startup timing: remote version.json GET took {stageStopwatch.ElapsedMilliseconds} ms");
                }
                catch (Exception ex)
                {
                    this.logger.Warn(ex, "Couldn't reach the wiki data server to check for updates; using the cached copy.");
                }

                // Phase 56 (review item 26): the local read/parse used to share the remote GET's catch, so
                // a corrupt version.json read as "server unreachable" and pinned the stale cache forever.
                // Its own failure means "re-download", not "keep".
                if (githubMetadata != null)
                {
                    try
                    {
                        using (var metadata = FileSwap.OpenToRead(Path.Combine(dataFolder, VersionFileName)))
                        {
                            var localMetadata = await JsonSerializer.DeserializeAsync<AchievementDataMetadata>(metadata, serializerOptions, cancellationToken);

                            if (localMetadata is null)
                            {
                                throw new InvalidDataException("version.json deserialized to null.");
                            }

                            if (localMetadata.Version != -1) // Debug skip
                            {
                                if (localMetadata.Version != githubMetadata.Version)
                                {
                                    downloadData = true;
                                }
                                else
                                {
                                    stageStopwatch.Restart();
                                    var achievementDataFresh = this.CheckMd5(githubMetadata.AchievementDataMd5, Path.Combine(dataFolder, AchievementDataFileName));
                                    this.logger.Debug($"Startup timing: achievement_data.json md5 check took {stageStopwatch.ElapsedMilliseconds} ms");

                                    stageStopwatch.Restart();
                                    var achievementTablesFresh = this.CheckMd5(githubMetadata.AchievementTablesMd5, Path.Combine(dataFolder, AchievementTablesFileName));
                                    this.logger.Debug($"Startup timing: achievement_tables.json md5 check took {stageStopwatch.ElapsedMilliseconds} ms");

                                    if (!achievementDataFresh || !achievementTablesFresh)
                                    {
                                        downloadData = true;
                                    }
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        this.logger.Warn(ex, "The cached version.json is unreadable; re-downloading the wiki data.");
                        downloadData = true;
                    }
                }
            }

            if (downloadData)
            {
                this.logger.Info($"Downloading AchievementData from {AchievementDataUrl} (and tables from {AchievementTablesUrl})");

                try
                {
                    // Phase 56 (review item 7): version.json is fetched to a temp name and only promoted
                    // once both data files have downloaded and verified, so the three cached files can
                    // never disagree with each other after a partial run.
                    var versionTempName = VersionFileName + ".tmp";
                    var versionTempPath = Path.Combine(dataFolder, versionTempName);
                    AchievementDataMetadata localMetadata;

                    _ = await DataVersionUrl.DownloadFileAsync(dataFolder, versionTempName);

                    using (var metadata = FileSwap.OpenToRead(versionTempPath))
                    {
                        localMetadata = await JsonSerializer.DeserializeAsync<AchievementDataMetadata>(metadata, serializerOptions, cancellationToken);
                    }

                    var stageStopwatch = Stopwatch.StartNew();
                    var achievementDataOk = await this.DownloadFile(AchievementDataUrl, dataFolder, AchievementDataFileName, localMetadata.AchievementDataMd5);
                    this.logger.Debug($"Startup timing: achievement_data.json download took {stageStopwatch.ElapsedMilliseconds} ms");

                    var achievementTablesOk = achievementDataOk;
                    if (achievementDataOk)
                    {
                        stageStopwatch.Restart();
                        achievementTablesOk = await this.DownloadFile(AchievementTablesUrl, dataFolder, AchievementTablesFileName, localMetadata.AchievementTablesMd5);
                        this.logger.Debug($"Startup timing: achievement_tables.json download took {stageStopwatch.ElapsedMilliseconds} ms");
                    }

                    if (achievementDataOk && achievementTablesOk)
                    {
                        FileSwap.Into(versionTempPath, Path.Combine(dataFolder, VersionFileName));
                    }
                    else
                    {
                        TryDeleteQuietly(versionTempPath);

                        if (!hasCachedFiles)
                        {
                            // Stays Error (2.0.4, unlike the catch below): DownloadFile only returns false
                            // when the download worked three times and never matched version.json's md5.
                            // That points at our published files, not the user's network.
                            this.logger.Error("Failed to download achievement data and no cached copy exists; the module cannot load achievement information. Retrying in 5 minutes.");
                            this.ScheduleLoadRetry(cancellationToken);
                            return;
                        }

                        this.logger.Warn("Failed to download fresh achievement data; continuing with the cached copy.");
                    }
                }
                catch (Exception ex)
                {
                    // Phase 56 (review items 12 and 25): tell the user through Blish's own dialog when the
                    // data folder can't be written or the server can't be reached on a first run -- a log
                    // line alone left the module silently half-loaded.
                    if (ex is UnauthorizedAccessException)
                    {
                        Blish_HUD.Debug.Contingency.NotifyFileSaveAccessDenied(dataFolder, "cache Wisp's achievement data");
                    }
                    else if (!hasCachedFiles)
                    {
                        Blish_HUD.Debug.Contingency.NotifyHttpAccessDenied("download Wisp's achievement data from raw.githubusercontent.com");
                    }

                    if (!hasCachedFiles)
                    {
                        // 2.0.4: network and file-access failures are the user's environment, already shown
                        // to them through Contingency above, so Warn keeps them out of Sentry. Anything
                        // else thrown here (a bad version.json, a bug of ours) stays Error so we hear of it. A
                        // cancel is the module unloading mid-download.
                        const string noDataMessage = "Failed to download achievement data and no cached copy exists; the module cannot load achievement information. Retrying in 5 minutes.";
                        if (ex is FlurlHttpException || ex is UnauthorizedAccessException || ex is IOException || ex is OperationCanceledException)
                        {
                            this.logger.Warn(ex, noDataMessage);
                        }
                        else
                        {
                            this.logger.Error(ex, noDataMessage);
                        }

                        this.ScheduleLoadRetry(cancellationToken);
                        return;
                    }

                    this.logger.Warn(ex, "Failed to download fresh achievement data; continuing with the cached copy.");
                }
            }

            try
            {
                var stageStopwatch = Stopwatch.StartNew();
                using (var achievements = FileSwap.OpenToRead(Path.Combine(dataFolder, AchievementDataFileName)))
                {
                    this.Achievements = (await JsonSerializer.DeserializeAsync<List<AchievementTableEntry>>(achievements, serializerOptions, cancellationToken)).AsReadOnly();
                }
                this.logger.Debug($"Startup timing: achievement_data.json deserialize took {stageStopwatch.ElapsedMilliseconds} ms");

                // The wiki data has occasional duplicate ids; last-one-wins rather than throwing like
                // ToDictionary would.
                var achievementsById = new Dictionary<int, AchievementTableEntry>();
                foreach (var achievement in this.Achievements)
                {
                    achievementsById[achievement.Id] = achievement;
                }

                // Phase 46: deserialized on first access instead of here. The download and md5 checks
                // above already ran (or the cached copy is known-good), so all this defers is the parse.
                var achievementTablesPath = Path.Combine(dataFolder, AchievementTablesFileName);
                this.AchievementTablesSnapshotDate = System.IO.File.GetLastWriteTimeUtc(achievementTablesPath);
                this.readAchievementTables = async () =>
                {
                    var lazyStopwatch = Stopwatch.StartNew();

                    // Shared: the Inspector and StepPlacesService can read it at the same time.
                    using (var achievementDetails = FileSwap.OpenToRead(achievementTablesPath))
                    {
                        var result = (await JsonSerializer.DeserializeAsync<List<CollectionAchievementTable>>(achievementDetails, serializerOptions)).AsReadOnly();
                        this.logger.Debug($"Startup timing: achievement_tables.json deserialize took {lazyStopwatch.ElapsedMilliseconds} ms (deferred)");
                        return (IReadOnlyList<CollectionAchievementTable>)result;
                    }
                };
                this.achievementDetailsLazy = new Lazy<Task<IReadOnlyList<CollectionAchievementTable>>>(this.readAchievementTables);

                // After the tables: StepPlacesService starts reading them once the achievements are in.
                this.AchievementsById = achievementsById;
            }
            catch (Exception ex)
            {
                this.logger.Error(ex, "Exception occured on deserializing cached achievement data!");
                throw;
            }

            // The one startup line kept at Info (Phase 56, review item 27); the per-stage timings above and
            // below are Debug.
            // 2.0.4: the data version is the first question on any data-shaped bug report, and nothing
            // else in the log answers it. Read from the promoted version.json, i.e. the copy in use.
            this.logger.Info($"Startup timing: achievement data ready in {overallStopwatch.ElapsedMilliseconds} ms ({(downloadData ? "downloaded" : "cached")}); {this.Achievements.Count} achievements; data version {ReadDataVersion(dataFolder)}.");

            this.ManualCompletedAchievements = this.getPersistenceService().Get().ManualCompletedAchievements;

            // 0.27.0: Blish can take half a minute to hand over the API key. Until then the guide works from the last session's progress.
            this.getBitAlignmentService().RecordsFetched -= this.BitAlignment_RecordsFetched; // a retried load comes by here again
            this.getBitAlignmentService().RecordsFetched += this.BitAlignment_RecordsFetched;
            this.UseSavedProgress(cancellationToken);
            this.savedStateRead = true;

            var apiStopwatch = Stopwatch.StartNew();
            _ = Task.Run(async () =>
            {
                await this.InitializeApiAchievements(this.apiAchievementsCancellationTokenSource.Token);
                this.logger.Debug($"Startup timing: AchievementCategories/AchievementGroups took {apiStopwatch.ElapsedMilliseconds} ms");
            });

            // Don't block module load (and the corner icon/tab appearing) on this account API round-trip;
            // every consumer already handles PlayerAchievements being null (or saved) and reacts to
            // PlayerAchievementsLoaded once it completes.
            var accountStopwatch = Stopwatch.StartNew();
            _ = this.LoadForKeyAsync(cancellationToken).ContinueWith(_ =>
                this.logger.Debug($"Startup timing: Account.Achievements took {accountStopwatch.ElapsedMilliseconds} ms"), cancellationToken);
        }

        private async Task InitializeApiAchievements(CancellationToken cancellationToken = default)
        {
            this.logger.Debug("Getting achievement data from api");
            this.ApiAchievementsFailed = false;

            try
            {
                this.AchievementGroups = await this.gw2ApiManager.Gw2ApiClient.V2.Achievements.Groups.AllAsync(cancellationToken);
                this.AchievementCategories = await this.gw2ApiManager.Gw2ApiClient.V2.Achievements.Categories.AllAsync(cancellationToken);

                foreach (var category in this.AchievementCategories)
                {
                    //Store texture
                    _ = this.textureService.GetTexture(category.Icon);
                }

                this.logger.Debug("Finished getting achievement data from api");

                this.BuildExpansionMap();

                // Phase 60: before the event, so every view's first refresh already sees them.
                await this.AddApiOnlyAchievementsAsync(cancellationToken);

                this.ApiAchievementsLoaded?.Invoke();
            }
            catch (OperationCanceledException)
            {
                // Module was disabled while waiting on the API or the retry delay below.
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, "Failed getting api achievements. Retrying in 5 minutes");
                this.ApiAchievementsFailed = true;
                this.ApiAchievementsLoadFailed?.Invoke();

                try
                {
                    await Task.Delay(TimeSpan.FromMinutes(5), cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                _ = Task.Run(async () => await this.InitializeApiAchievements(cancellationToken), cancellationToken);
            }
        }

        // Phase 60 (the interim fix ahead of 2.1's regenerated data): the wiki snapshot is from April 2026,
        // so every achievement added since -- two Visions of Eternity maps, story chapters, a fractal --
        // is missing from it, and the All tab, Here and the Target List all key off it. Build an entry
        // from the API for each categorised id the wiki data lacks. It has no wiki extras (notes,
        // coordinates, images), so it gets guidance tier None like any unplaced achievement, but it shows
        // and can be tracked. Rows are in API bit order, so bit alignment resolves to identity.
        // Best effort: a failure logs and leaves the wiki data as it was.
        private async Task AddApiOnlyAchievementsAsync(CancellationToken cancellationToken)
        {
            const int batchSize = 200;

            try
            {
                var known = this.AchievementsById;
                var missingIds = this.AchievementCategories
                    .SelectMany(c => c.Achievements)
                    .Where(id => !known.ContainsKey(id))
                    .Distinct()
                    .ToList();

                if (missingIds.Count == 0)
                {
                    return;
                }

                var apiAchievements = new List<Achievement>();
                for (var i = 0; i < missingIds.Count; i += batchSize)
                {
                    apiAchievements.AddRange(await this.gw2ApiManager.Gw2ApiClient.V2.Achievements.ManyAsync(missingIds.Skip(i).Take(batchSize), cancellationToken));
                }

                var bits = apiAchievements.Where(a => a.Bits != null).SelectMany(a => a.Bits).ToList();
                var itemNames = await this.FetchNamesAsync(bits.OfType<AchievementItemBit>().Select(b => b.Id), ids => this.gw2ApiManager.Gw2ApiClient.V2.Items.ManyAsync(ids, cancellationToken), x => x.Id, x => x.Name);
                var skinNames = await this.FetchNamesAsync(bits.OfType<AchievementSkinBit>().Select(b => b.Id), ids => this.gw2ApiManager.Gw2ApiClient.V2.Skins.ManyAsync(ids, cancellationToken), x => x.Id, x => x.Name);
                var miniNames = await this.FetchNamesAsync(bits.OfType<AchievementMinipetBit>().Select(b => b.Id), ids => this.gw2ApiManager.Gw2ApiClient.V2.Minis.ManyAsync(ids, cancellationToken), x => x.Id, x => x.Name);

                var added = apiAchievements.Select(a => BuildApiOnlyEntry(a, itemNames, skinNames, miniNames)).ToList();

                // Swap in new collections rather than mutating: readers hold the old ones mid-iteration.
                var achievements = this.Achievements.Concat(added).ToList();
                var achievementsById = new Dictionary<int, AchievementTableEntry>(known.Count + added.Count);
                foreach (var achievement in achievements)
                {
                    achievementsById[achievement.Id] = achievement;
                }

                this.Achievements = achievements.AsReadOnly();
                this.AchievementsById = achievementsById;

                this.logger.Debug($"Added {added.Count} achievement(s) from the API that the wiki data doesn't have.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, "Failed to add achievements missing from the wiki data; showing the wiki data only.");
            }
        }

        private async Task<IReadOnlyDictionary<int, string>> FetchNamesAsync<T>(IEnumerable<int> ids, Func<IEnumerable<int>, Task<IReadOnlyList<T>>> fetch, Func<T, int> getId, Func<T, string> getName)
        {
            const int batchSize = 200;
            var idList = ids.Distinct().ToList();
            var names = new Dictionary<int, string>();

            for (var i = 0; i < idList.Count; i += batchSize)
            {
                try
                {
                    foreach (var fetched in await fetch(idList.Skip(i).Take(batchSize)))
                    {
                        names[getId(fetched)] = getName(fetched);
                    }
                }
                catch (Exception ex) when (!(ex is OperationCanceledException))
                {
                    // A missing name falls back to a generic label below; not worth failing the entry for.
                    this.logger.Warn(ex, "Failed to fetch names for API-only achievement objectives.");
                }
            }

            return names;
        }

        // API text is plain text with the game's own colour tags (<c=@flavor>...</c>, <br>); the Inspector
        // renders GameText/GameHint as wiki HTML. Drop the colour tags, keep line breaks, escape the rest.
        private static string ToLabelHtml(string apiText)
        {
            if (string.IsNullOrWhiteSpace(apiText))
            {
                return null;
            }

            var text = System.Text.RegularExpressions.Regex.Replace(apiText, @"</?c(=[^>]*)?>", string.Empty, System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var lines = System.Text.RegularExpressions.Regex.Split(text, @"<br\s*/?>|\r?\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return string.Join("<br>", lines.Select(line => System.Net.WebUtility.HtmlEncode(line.Trim()))).Trim();
        }

        private static AchievementTableEntry BuildApiOnlyEntry(Achievement api, IReadOnlyDictionary<int, string> itemNames, IReadOnlyDictionary<int, string> skinNames, IReadOnlyDictionary<int, string> miniNames)
        {
            var name = (api.Name ?? string.Empty).Trim();
            var apiBits = api.Bits ?? (IReadOnlyList<AchievementBit>)Array.Empty<AchievementBit>();

            string NameOf(IReadOnlyDictionary<int, string> names, int id, string kind)
                => names.TryGetValue(id, out var found) && !string.IsNullOrWhiteSpace(found) ? found : $"{kind} {id}";

            AchievementTableEntryDescription description;
            if (apiBits.Any(b => !(b is AchievementTextBit)))
            {
                // Item bits carry their item id so BitAlignmentMatcher pairs them by id, as it does wiki rows.
                description = new CollectionDescription
                {
                    EntryList = apiBits.Select(b =>
                    {
                        switch (b)
                        {
                            case AchievementItemBit item:
                                return new CollectionDescriptionEntry { DisplayName = NameOf(itemNames, item.Id, "Item"), Id = item.Id };
                            case AchievementSkinBit skin:
                                return new CollectionDescriptionEntry { DisplayName = NameOf(skinNames, skin.Id, "Skin") };
                            case AchievementMinipetBit mini:
                                return new CollectionDescriptionEntry { DisplayName = NameOf(miniNames, mini.Id, "Miniature") };
                            case AchievementTextBit text:
                                return new CollectionDescriptionEntry { DisplayName = text.Text ?? string.Empty };
                            default:
                                return new CollectionDescriptionEntry();
                        }
                    }).ToList(),
                };
            }
            else if (apiBits.Count > 0)
            {
                description = new ObjectivesDescription
                {
                    EntryList = apiBits.Select(b => new TableDescriptionEntry { DisplayName = ((AchievementTextBit)b).Text ?? string.Empty }).ToList(),
                };
            }
            else
            {
                description = new StringDescription();
            }

            // Same split as the wiki data: its GameText is the API's requirement, its GameHint the flavour
            // description. The requirement leaves a double space where the game prints the count; the
            // last tier's count is what the wiki shows there ("Complete 36 map achievements").
            var requirement = api.Requirement ?? string.Empty;
            var lastTierCount = api.Tiers?.LastOrDefault()?.Count;
            var countSlot = requirement.IndexOf("  ", StringComparison.Ordinal);
            if (lastTierCount.HasValue && countSlot >= 0)
            {
                requirement = requirement.Substring(0, countSlot) + " " + lastTierCount.Value + " " + requirement.Substring(countSlot + 2);
            }

            description.GameText = ToLabelHtml(requirement);
            description.GameHint = ToLabelHtml(api.Description);

            return new AchievementTableEntry
            {
                Id = api.Id,
                Name = name,
                // No wiki page is known for it; the wiki's search goes straight to an exact title match.
                Link = "/index.php?title=Special:Search&go=Go&search=" + Uri.EscapeDataString(name),
                Description = description,
            };
        }

        // The API is the authority when it says Done. But Blish's account cache lags by minutes, which is
        // the entire reason right-click ticking exists -- so an achievement whose every bit is accounted
        // for (API bits plus manual ticks) counts as finished now rather than whenever the poll catches
        // up. Without this, ticking the last step left the card on screen, the achievement in the Track
        // window, and no "Done:" toast, until the API agreed (load-test, 2026-09-10).
        private void BuildExpansionMap()
        {
            var categoriesById = this.AchievementCategories.ToDictionary(c => c.Id);
            var map = new Dictionary<int, string>();

            foreach (var group in this.AchievementGroups.Where(g => ExpansionGroupKeys.Contains(ExpansionOwnership.Normalize(g.Name))))
            {
                foreach (var categoryId in group.Categories ?? Enumerable.Empty<int>())
                {
                    if (!categoriesById.TryGetValue(categoryId, out var category))
                    {
                        continue;
                    }

                    foreach (var achievementId in category.Achievements ?? Enumerable.Empty<int>())
                    {
                        if (!map.ContainsKey(achievementId))
                        {
                            map[achievementId] = group.Name;
                        }
                    }
                }
            }

            this.expansionByAchievement = map;
        }

        public IReadOnlyCollection<string> AccountNames { get; private set; } = Array.Empty<string>();

        // Whose key this is, and what that account owns. False when a newer key has come since: the answer can be the other account's.
        private async Task<bool> AskWhoseAsync(int key, bool keyKnown, CancellationToken cancellationToken)
        {
            Account account;

            try
            {
                account = await this.gw2ApiManager.Gw2ApiClient.V2.Account.GetAsync(cancellationToken);
            }
            catch (Exception ex) when (!(ex is OperationCanceledException))
            {
                bool goOn;

                lock (this.progressSync)
                {
                    this.owner.AskingFailed(key);
                    goOn = keyKnown || this.owner.MayDoWithout;
                }

                if (!goOn)
                {
                    throw;
                }

                // Best effort then: ownership stays as it was.
                this.logger.Warn(ex, "Couldn't get the account from the API; going on with what Wisp knows of it.");
                return true;
            }

            WhoseProgress whose;

            lock (this.progressSync)
            {
                var previous = this.owner.Account;
                whose = this.owner.Answered(key, AccountKey.Of(account.Id));

                if (whose == WhoseProgress.OldKey)
                {
                    return false;
                }

                if (whose == WhoseProgress.Another)
                {
                    this.KeepForLater(previous);
                    this.PlayerAchievements = null;
                    this.PlayerAchievementsById = new Dictionary<int, AccountAchievement>();
                    this.progressSource = ProgressSource.None;
                    this.playerAchievementsLoadFailed = false;
                    this.startedFrom = null;
                    this.AccountAccess = null;
                    Volatile.Write(ref this.lastAnswer, null);
                }

                if (account.Name != null && !this.AccountNames.Contains(account.Name))
                {
                    this.AccountNames = this.AccountNames.Concat(new[] { account.Name }).ToList();
                }

                if (account.Access != null)
                {
                    // RawValue, plus UnknownList, so a product newer than Gw2Sharp's enum still counts.
                    this.AccountAccess = account.Access
                        .Concat(account.Access.UnknownList ?? Enumerable.Empty<ApiEnum<GameAccess>>())
                        .Select(a => a.RawValue)
                        .Where(name => !string.IsNullOrWhiteSpace(name))
                        .Distinct()
                        .ToList();
                }
            }

            if (whose == WhoseProgress.Another)
            {
                this.logger.Info("The API key is another account's than the progress Wisp had, or that can't be told. That progress isn't shown any more; asking for this account's.");
                this.RaisePlayerAchievementsLoaded(cancellationToken);
            }

            return true;
        }

        // Caller holds progressSync. account: null when nobody knows whose the progress is.
        private void KeepForLater(string account)
        {
            if (account != null && this.progressSource != ProgressSource.None)
            {
                this.progressBefore[account] = this.PlayerAchievementsById;
            }
        }

        public string MissingExpansionFor(int achievementId)
            => this.expansionByAchievement.TryGetValue(achievementId, out var expansion) && !ExpansionOwnership.Owns(this.AccountAccess, expansion) ? expansion : null;

        private static readonly TimeSpan TargetRequestDelay = TimeSpan.FromMilliseconds(300);

        public int TargetCountFor(int achievementId)
            => this.getBitAlignmentService().TryGetCachedAchievement(achievementId, out var apiAchievement)
                ? apiAchievement.Tiers?.LastOrDefault()?.Count ?? 0
                : 0;

        public bool IsLocked(int achievementId, out string lockedText)
        {
            lockedText = null;

            // No account data yet (loading, no key, no progression permission, failed load): Unlocked would
            // read as null for everything, so nothing can be called locked.
            if (this.PlayerAchievements == null)
            {
                return false;
            }

            if (!this.getBitAlignmentService().TryGetCachedAchievement(achievementId, out var apiAchievement))
            {
                return false;
            }

            this.PlayerAchievementsById.TryGetValue(achievementId, out var record);

            var requiresUnlock = apiAchievement.Flags?.Any(f => f.Value == AchievementFlag.RequiresUnlock) ?? false;

            if (!AchievementLock.IsLocked(requiresUnlock, record?.Unlocked, this.HasFinishedAchievement(achievementId)))
            {
                return false;
            }

            lockedText = string.IsNullOrWhiteSpace(apiAchievement.LockedText) ? null : apiAchievement.LockedText.Trim();
            return true;
        }

        public event Action TargetCountsLoaded;

        private readonly object targetRequestLock = new object();
        private readonly HashSet<int> pendingTargetRequests = new HashSet<int>();
        private bool targetFlushScheduled;

        public void RequestTargetCounts(IEnumerable<int> achievementIds)
        {
            var bitAlignment = this.getBitAlignmentService();

            lock (this.targetRequestLock)
            {
                foreach (var id in achievementIds)
                {
                    if (!bitAlignment.TryGetCachedAchievement(id, out _))
                    {
                        this.pendingTargetRequests.Add(id);
                    }
                }

                if (this.pendingTargetRequests.Count == 0 || this.targetFlushScheduled)
                {
                    return;
                }

                this.targetFlushScheduled = true;
            }

            // A short wait gathers a whole page of cards into one request instead of one each.
            _ = Task.Run(async () =>
            {
                List<int> batch;

                try
                {
                    await Task.Delay(TargetRequestDelay, this.apiAchievementsCancellationTokenSource.Token);
                }
                catch (Exception)
                {
                    // Disposed while waiting.
                    return;
                }
                finally
                {
                    lock (this.targetRequestLock)
                    {
                        batch = this.pendingTargetRequests.ToList();
                        this.pendingTargetRequests.Clear();
                        this.targetFlushScheduled = false;
                    }
                }

                try
                {
                    var fetched = await bitAlignment.GetAchievementsAsync(batch, this.apiAchievementsCancellationTokenSource.Token);

                    if (fetched.Count > 0)
                    {
                        this.TargetCountsLoaded?.Invoke();
                    }
                }
                catch (Exception ex)
                {
                    if (!(ex is OperationCanceledException))
                    {
                        this.logger.Warn(ex, "Couldn't fetch target counts.");
                    }
                }
            });
        }

        public bool IsDoneInGame(int achievementId) => this.PlayerAchievementsById.TryGetValue(achievementId, out var achievement) && achievement.Done;

        public bool HasFinishedAchievement(int achievementId)
        {
            if (this.PlayerAchievementsById.TryGetValue(achievementId, out var achievement) && achievement.Done)
            {
                return true;
            }

            return this.IsCompleteFromBits(achievementId, achievement);
        }

        private bool IsCompleteFromBits(int achievementId, AccountAchievement achievement)
        {
            if (!this.ManualCompletedAchievements.TryGetValue(achievementId, out var manualBits) || manualBits.Count == 0)
            {
                return false;
            }

            // The total bit count only comes from the API's achievement record; with no record we can't
            // know how many steps there are, so we can't claim it's finished.
            if (!this.getBitAlignmentService().TryGetCachedAchievement(achievementId, out var apiAchievement) ||
                apiAchievement.Bits is null ||
                apiAchievement.Bits.Count == 0)
            {
                return false;
            }

            for (var bit = 0; bit < apiAchievement.Bits.Count; bit++)
            {
                var doneOnAccount = achievement?.Bits?.Contains(bit) ?? false;

                if (!doneOnAccount && !manualBits.Contains(bit))
                {
                    return false;
                }
            }

            return true;
        }

        // positionIndex arrives as a wiki row index; BitAlignmentService (Phase 23) translates it to the
        // API's actual bit index (or leaves it unchanged if no alignment has been computed for this id
        // yet, or -1 if alignment ran but this row couldn't be resolved). Replaces the old hand-written
        // specialSnowflakeCompletedHandling table, which only covered ten ids.
        public bool HasFinishedAchievementBit(int achievementId, int positionIndex)
        {
            var bitIndex = this.getBitAlignmentService().MapRowToBit(achievementId, positionIndex);

            if (bitIndex < 0)
            {
                return false;
            }

            if (this.ManualCompletedAchievements.TryGetValue(achievementId, out var manualAchievement))
            {
                if (manualAchievement.Contains(bitIndex))
                {
                    return true;
                }
            }

            return this.PlayerAchievementsById.TryGetValue(achievementId, out var achievement) && (achievement.Bits?.Contains(bitIndex) ?? false);
        }

        // Phase 17: bit is already an API bit index (a marker-pack objective's achievementBit), so unlike
        // HasFinishedAchievementBit above there's no MapRowToBit translation -- same lookup otherwise.
        public bool HasFinishedBitIndex(int achievementId, int bit)
        {
            if (bit < 0)
            {
                return false;
            }

            if (this.ManualCompletedAchievements.TryGetValue(achievementId, out var manualAchievement) && manualAchievement.Contains(bit))
            {
                return true;
            }

            return this.PlayerAchievementsById.TryGetValue(achievementId, out var achievement) && (achievement.Bits?.Contains(bit) ?? false);
        }

        // For a key that just came: again after 10, 30 and 60 seconds if a request fails. After that it's the five-minute check's.
        private async Task LoadForKeyAsync(CancellationToken cancellationToken)
        {
            const int quickRetries = 3;

            try
            {
                for (var failures = 0; !await this.TryLoadPlayerAchievementsAsync(false, cancellationToken) && failures < quickRetries; )
                {
                    await Task.Delay(RetryWaits.After(++failures), cancellationToken);
                }
            }
            catch (OperationCanceledException)
            {
                // Module disabled while waiting.
            }
        }

        public Task LoadPlayerAchievements(bool forceRefresh = false, CancellationToken cancellationToken = default)
            => this.TryLoadPlayerAchievementsAsync(forceRefresh, cancellationToken);

        // False when a request failed.
        private async Task<bool> TryLoadPlayerAchievementsAsync(bool forceRefresh, CancellationToken cancellationToken)
        {
            int key;
            bool keyKnown;

            lock (this.progressSync)
            {
                key = this.owner.Key;
                keyKnown = this.owner.KeyKnown;
            }

            // Too early: the answer has to be compared with the saved progress and the hand ticks. LoadAsync asks once it has them.
            if (!this.savedStateRead || !ProgressRule.MustFetch(this.progressSource, forceRefresh, keyKnown))
            {
                return true;
            }

            var permitted = this.gw2ApiManager.HasPermissions(new[] { TokenPermission.Account, TokenPermission.Progression });

            if (!permitted)
            {
                if (!this.permissionsWarningLogged)
                {
                    // Phase 56 (review item 15): this means the whole hunter has no account progress to
                    // work with, so it is a Warn -- but it also fires transiently at startup before Blish's
                    // subtoken lands, so once per session and worded for both cases.
                    this.permissionsWarningLogged = true;
                    this.logger.Warn("API key permissions 'account' and 'progression' not granted (yet): achievement progress is unavailable until they are. Normal for a moment at startup, before the subtoken arrives; a problem if it persists.");
                }

                // Another account's key can lack what the first one's had. Whose it is still says what not to show.
                if (keyKnown || !this.gw2ApiManager.HasPermission(TokenPermission.Account))
                {
                    return true;
                }
            }

            this.logger.Debug("Refreshing Player Achievements");
            var succeeded = true;

            try
            {
                if (forceRefresh || !keyKnown || this.AccountAccess == null)
                {
                    if (!await this.AskWhoseAsync(key, keyKnown, cancellationToken))
                    {
                        return true;
                    }
                }

                // Blish only renewed the key.
                if (permitted && ProgressRule.MustFetch(this.progressSource, forceRefresh, keyKnown: true))
                {
                    await this.FetchPlayerAchievementsAsync(key, cancellationToken);
                }
            }
            catch (Exception ex)
            {
                lock (this.progressSync)
                {
                    if (key != this.owner.Key)
                    {
                        // No wonder: the key changed on the way. The new one asks for itself.
                        this.logger.Debug(ex, "A refresh of player achievements failed while a new API key came in.");
                        return true;
                    }
                }

                succeeded = false;
                this.logger.Warn(ex, "Exception occured during refresh of player achievements. Skipping this time.");

                if (!this.playerAchievementsLoadFailed)
                {
                    this.playerAchievementsLoadFailed = true;
                    this.ApiStatusChanged?.Invoke();
                }
            }

            this.TrackAchievementProgress();
            return succeeded;
        }

        private async Task FetchPlayerAchievementsAsync(int key, CancellationToken cancellationToken)
        {
            var askedUtc = DateTime.UtcNow;
            var response = await this.gw2ApiManager.Gw2ApiClient.V2.Account.Achievements.GetAsync(cancellationToken);
            var byId = DeduplicateAccountAchievements(response);
            IReadOnlyDictionary<int, AccountAchievement> before;
            bool careful;
            bool replacesSaved;

            // All assigned together, and only once deduplication has succeeded, so a failed
            // refresh leaves the previous snapshot in place rather than half of a new one.
            lock (this.progressSync)
            {
                if (key != this.owner.Key)
                {
                    this.logger.Debug("Dropped an answer about achievements: a new API key came in since it was asked for.");
                    return;
                }

                var previous = this.owner.Account;
                var canBeAnothers = !this.owner.KeyKnown && this.owner.TakeUnknown(key);

                if (canBeAnothers)
                {
                    this.KeepForLater(previous);
                    this.AccountAccess = null;
                    this.startedFrom = null;
                    before = null;
                }
                else if (this.progressSource != ProgressSource.None)
                {
                    before = this.PlayerAchievementsById;
                }
                else
                {
                    _ = this.progressBefore.TryGetValue(this.owner.Account ?? string.Empty, out before);
                }

                if (canBeAnothers || this.progressSource != ProgressSource.Account)
                {
                    this.oldNews = this.owner.OldNews(before is null ? (Func<int, bool>)null : id => before.TryGetValue(id, out var had) && had.Done);
                }

                careful = this.owner.Careful;
                replacesSaved = this.progressSource == ProgressSource.Saved;
                this.PlayerAchievements = byId.Values.ToList();
                this.PlayerAchievementsById = byId;
                this.playerAchievementsLoadFailed = false;
                Volatile.Write(ref this.lastAnswer, this.owner.MaySave ? new Answer(byId, askedUtc, this.owner.Account, this.owner.SeveralAccounts) : null);
                this.progressSource = ProgressSource.Account;
            }

            if (replacesSaved)
            {
                this.logger.Info($"The account's own progress is in ({byId.Count} achievements) and replaces the saved progress.");
            }

            bool ticksDropped;

            lock (this.ManualCompletedSync)
            {
                var ticked = this.ManualCompletedAchievements.Keys.ToList();
                ticksDropped = HandTicks.Drop(
                    this.ManualCompletedAchievements,
                    ticked.Where(byId.ContainsKey).Select(id => (id, byId[id].Done, (IReadOnlyCollection<int>)byId[id].Bits)),
                    before is null ? null : ticked.Where(before.ContainsKey).ToDictionary(id => id, id => (before[id].Done, (IReadOnlyCollection<int>)before[id].Bits)),
                    careful);
            }

            if (ticksDropped)
            {
                // So that it's saved within seconds, like a tick. With several accounts one that came back after a crash wouldn't be dropped
                // again: the saved progress has its step by then.
                this.ManualStepsChanged?.Invoke();
            }

            this.RaisePlayerAchievementsLoaded(cancellationToken);
            _ = Task.Run(this.SaveProgress);
        }

        private void RaisePlayerAchievementsLoaded(CancellationToken cancellationToken)
        {
            _ = Task.Run(() =>
            {
                try
                {
                    this.PlayerAchievementsLoaded?.Invoke();
                }
                catch (Exception ex)
                {
                    this.logger.Error(ex, "Exception occured in a PlayerAchievementsLoaded subscriber.");
                }
            }, cancellationToken);
        }

        // On a pool thread, as all of LoadAsync. The account's own progress can be in already, and stays then.
        private void UseSavedProgress(CancellationToken cancellationToken)
        {
            if (this.progressSource != ProgressSource.None)
            {
                return;
            }

            var saved = this.savedProgress.Load();
            if (saved is null)
            {
                return;
            }

            lock (this.progressSync)
            {
                this.startedFrom = saved;
                this.owner.FromFile(saved.Account, saved.SeveralAccounts);
            }

            if (this.ShowSaved(saved))
            {
                this.logger.Info($"Using the progress saved {Math.Max(0, (DateTime.UtcNow - saved.SavedUtc).TotalHours):F1} hours ago ({saved.Achievements.Count} achievements) until the account's own is in.");
                this.RaisePlayerAchievementsLoaded(cancellationToken);
            }
        }

        // False when the account's own progress is in, when it turned out to be another account's, or when nothing more has reset than what is shown already.
        private bool ShowSaved(SavedProgress saved)
        {
            var bitAlignment = this.getBitAlignmentService();

            lock (this.progressSync)
            {
                if (this.progressSource == ProgressSource.Account || saved is null || saved != this.startedFrom)
                {
                    return false;
                }

                var reset = saved.ResetBy(DateTime.UtcNow, bitAlignment.ResetName);
                if (this.progressSource == ProgressSource.Saved && reset.Count <= this.savedResetCount)
                {
                    return false;
                }

                var byId = saved.Without(reset).ToDictionary(a => a.Id, a => new AccountAchievement
                {
                    Id = a.Id,
                    Bits = a.Bits,
                    Current = a.Current,
                    Max = a.Max,
                    Done = a.Done,
                    Repeated = a.Repeated,
                    Unlocked = a.Unlocked,
                });

                this.savedResetCount = reset.Count;
                this.PlayerAchievementsById = byId;
                this.PlayerAchievements = byId.Values.ToList();
                this.progressSource = ProgressSource.Saved;
                return true;
            }
        }

        // The records say what resets. With saved progress shown, a daily or weekly it has as done may turn out to have reset: put right
        // before the caller that asked for the records reads on. With the account's own, it's worth saving; a burst of fetches saves once.
        private void BitAlignment_RecordsFetched()
        {
            try
            {
                if (this.progressSource == ProgressSource.Saved)
                {
                    if (this.ShowSaved(this.startedFrom))
                    {
                        this.RaisePlayerAchievementsLoaded(this.apiAchievementsCancellationTokenSource.Token);
                    }
                }
                else if (this.progressSource == ProgressSource.Account)
                {
                    this.SaveProgressSoon();
                }
            }
            catch (Exception ex)
            {
                // Also when the module is unloading. The fetch itself went well.
                this.logger.Debug(ex, "Couldn't use the new achievement records for the saved progress.");
            }
        }

        private void SaveProgressSoon()
        {
            var ticket = Interlocked.Increment(ref this.saveTicket);
            var token = this.apiAchievementsCancellationTokenSource.Token;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(SaveDelay, token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                if (ticket == Volatile.Read(ref this.saveTicket))
                {
                    this.SaveProgress();
                }
            }, token);
        }

        private void SaveProgress()
        {
            try
            {
                // Read under the lock, so an older answer never lands after a newer one.
                lock (this.saveSync)
                {
                    var answer = Volatile.Read(ref this.lastAnswer);

                    if (answer is null)
                    {
                        // Another account's progress is on its way, or nobody knows whose this is.
                        return;
                    }

                    var byId = answer.ById;
                    var saved = this.savedProgress.Save(
                        answer.AskedUtc,
                        byId.Values.Select(a => new SavedAchievement
                        {
                            Id = a.Id,
                            Bits = a.Bits?.ToList(),
                            Current = a.Current,
                            Max = a.Max,
                            Done = a.Done,
                            Repeated = a.Repeated,
                            Unlocked = a.Unlocked,
                        }),
                        this.getBitAlignmentService().ResetName,
                        answer.Account,
                        answer.SeveralAccounts);

                    if (saved)
                    {
                        this.logger.Debug($"Saved the account's progress ({byId.Count} achievements).");
                    }
                }
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, "Couldn't save the account's progress.");
            }
        }

        // account/achievements can list the same id twice (seen for the Raid Mentor: Decima and
        // Ura achievements, 8462 and 8469). ToDictionary threw on that, so every refresh failed and no
        // progress ever showed. Keep one entry per id: Done beats not done, then higher Current, then the
        // later entry -- the reporter's in-game Hero Panel matched the second of the two.
        internal static Dictionary<int, AccountAchievement> DeduplicateAccountAchievements(IEnumerable<AccountAchievement> achievements)
        {
            var byId = new Dictionary<int, AccountAchievement>();

            foreach (var achievement in achievements ?? Enumerable.Empty<AccountAchievement>())
            {
                if (achievement is null)
                {
                    continue;
                }

                if (byId.TryGetValue(achievement.Id, out var existing)
                    && (existing.Done && !achievement.Done
                        || existing.Done == achievement.Done && existing.Current > achievement.Current))
                {
                    continue;
                }

                byId[achievement.Id] = achievement;
            }

            return byId;
        }

        private void TrackAchievementProgress()
        {
            lock (this.progressSync)
            {
                if (this.trackAchievementProgressTask != null)
                {
                    return;
                }

                this.trackAchievementProgressCancellationTokenSource = new CancellationTokenSource();
                this.trackAchievementProgressTask = Task.Run(this.TrackAchievementProgressMethod);
            }
        }

        private async Task TrackAchievementProgressMethod()
        {
            try
            {
                while (true)
                {
                    this.trackAchievementProgressCancellationTokenSource.Token.ThrowIfCancellationRequested();
                    await Task.Delay(TimeSpan.FromMinutes(5), this.trackAchievementProgressCancellationTokenSource.Token);
                    await this.LoadPlayerAchievements(true, this.trackAchievementProgressCancellationTokenSource.Token);
                }
            }
            catch (OperationCanceledException)
            { /* NOOP */ }
        }

        public void Dispose()
        {
            // Null when TrackAchievementProgress() was never started (e.g. permissions not granted).
            this.trackAchievementProgressCancellationTokenSource?.Cancel();
            this.trackAchievementProgressCancellationTokenSource?.Dispose();
            this.apiAchievementsCancellationTokenSource.Cancel();
            this.apiAchievementsCancellationTokenSource.Dispose();
        }

        private sealed class Answer
        {
            public Answer(Dictionary<int, AccountAchievement> byId, DateTime askedUtc, string account, bool severalAccounts)
            {
                this.ById = byId;
                this.AskedUtc = askedUtc;
                this.Account = account;
                this.SeveralAccounts = severalAccounts;
            }

            public Dictionary<int, AccountAchievement> ById { get; }

            public DateTime AskedUtc { get; }

            public string Account { get; }

            public bool SeveralAccounts { get; }
        }
    }
}
