using Blish_HUD;
using Blish_HUD.Modules.Managers;
using Flurl.Http;
using Gw2Sharp.WebApi.V2.Models;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Models.Persistence;
using File = System.IO.File;

namespace Wisp.Services
{
    // Story tab (0.2.0). Three public endpoints (stories, seasons, quests) cached to disk, plus one
    // authenticated call per character (/v2/characters/{name}/quests) cached in memory. That is 3 requests
    // on a cold start, none on a warm one, and 1 per character looked at -- small against the 300 req/min
    // Blish shares across modules.
    public class StoryService : IStoryService
    {
        private const string CacheFileName = "story_data.json";

        // 0.3.1: the wiki's quest play order, published by the wisp-data repo and cached as its own file
        // (same week-long freshness as story_data.json). Optional: without it quests sort by level.
        private const string QuestOrderUrl = "https://raw.githubusercontent.com/evannadeau/gw2-blish-wisp-data/main/data/quest_order.json";
        private const string QuestOrderFileName = "quest_order.json";

        // 0.3.3: the wiki's quest graph (previous/next quests), same repo, same freshness. Optional: without
        // it branching stories show the plain ordered list.
        private const string QuestPathsUrl = "https://raw.githubusercontent.com/evannadeau/gw2-blish-wisp-data/main/data/quest_paths.json";
        private const string QuestPathsFileName = "quest_paths.json";

        // 0.3.4: quest ids the game doesn't offer (Zhaitan chapter 8, say), same repo, same freshness.
        // Hidden from the tree, counts and guess unless the character has one on record. Optional:
        // without it everything shows.
        private const string QuestUnavailableUrl = "https://raw.githubusercontent.com/evannadeau/gw2-blish-wisp-data/main/data/quest_unavailable.json";
        private const string QuestUnavailableFileName = "quest_unavailable.json";

        // 0.4.0: story id -> related achievement ids, matched by name from the API's achievement
        // categories (the API has no id link). Same repo, same freshness. Optional: without it no story
        // shows related achievements.
        private const string StoryAchievementsUrl = "https://raw.githubusercontent.com/evannadeau/gw2-blish-wisp-data/main/data/story_achievements.json";
        private const string StoryAchievementsFileName = "story_achievements.json";

        // 0.7.2: achievement id -> [category order, category id, row on the wiki's category page]. Same
        // repo, same freshness. Optional: without it "Wiki order" shows the default order.
        private const string WikiOrderUrl = "https://raw.githubusercontent.com/evannadeau/gw2-blish-wisp-data/main/data/wiki_order.json";
        private const string WikiOrderFileName = "wiki_order.json";

        private const string StoryInstancesUrl = "https://raw.githubusercontent.com/evannadeau/gw2-blish-wisp-data/main/data/story_instances.json";
        private const string StoryInstancesFileName = "story_instances.json";
        private const string StoryInstanceItemsUrl = "https://raw.githubusercontent.com/evannadeau/gw2-blish-wisp-data/main/data/story_instance_items.json";
        private const string StoryInstanceItemsFileName = "story_instance_items.json";

        // 0.3.3: the last quest id list fetched per character, so a restart shows the Story tab at once.
        private const string CharacterQuestsFileName = "character_quests.json";

        // The fetch runs under dataLock before the first compute: a hung GitHub call must not hold the
        // Story tab for Flurl's 100 s default.
        private const int QuestOrderTimeoutSeconds = 10;

        // Bump when StoryData's shape changes so an old cache is refetched rather than misread.
        // 2 (0.3.0): quests carry level and goals.
        private const int CacheSchemaVersion = 2;

        // Stories only change with a game release; a week keeps restarts free without going stale for long.
        private static readonly TimeSpan CacheMaxAge = TimeSpan.FromDays(7);

        // How long a character's quest list is reused when the tab reopens.
        private static readonly TimeSpan CharacterCacheMaxAge = TimeSpan.FromMinutes(5);

        private static readonly TokenPermission[] RequiredPermissions = { TokenPermission.Account, TokenPermission.Characters };

        private readonly Gw2ApiManager gw2ApiManager;
        private readonly DirectoriesManager directoriesManager;
        private readonly Logger logger;
        private readonly SemaphoreSlim dataLock = new SemaphoreSlim(1, 1);
        private readonly SemaphoreSlim characterLock = new SemaphoreSlim(1, 1);
        private readonly ConcurrentDictionary<string, (IReadOnlyList<int> Ids, DateTime FetchedUtc)> characterCache = new ConcurrentDictionary<string, (IReadOnlyList<int>, DateTime)>(StringComparer.Ordinal);
        private readonly CancellationTokenSource disposeCts = new CancellationTokenSource();
        private readonly EventHandler<ValueEventArgs<string>> nameChangedHandler;

        private StoryData data;
        private volatile bool dataFailed;
        private bool dataFetchedThisSession;
        private bool retryScheduled;
        private volatile bool subtokenReceived;
        private volatile bool subtokenWaitExpired;
        private volatile bool demand;
        private volatile bool characterLoading;
        private volatile bool characterFailed;
        private volatile bool refreshing;
        private readonly object refreshLock = new object();
        private Task refreshTask = Task.CompletedTask;
        private bool? lastLoggedPermission;
        private volatile IReadOnlyDictionary<int, QuestOrder> questOrder;
        private volatile IReadOnlyDictionary<int, QuestLinks> questPaths;
        private volatile ISet<int> questUnavailable;
        private volatile IReadOnlyDictionary<int, IReadOnlyList<int>> storyAchievements = new Dictionary<int, IReadOnlyList<int>>();
        private bool storyAchievementsLoaded;
        private volatile IReadOnlyDictionary<int, int> wikiRanks = new Dictionary<int, int>();
        private bool wikiOrderLoaded;
        private volatile IReadOnlyDictionary<int, StoryInstance> storyInstances = new Dictionary<int, StoryInstance>();
        private bool storyInstancesLoaded;
        private volatile IReadOnlyDictionary<int, IReadOnlyList<StoryItem>> instanceItems = new Dictionary<int, IReadOnlyList<StoryItem>>();
        private bool instanceItemsLoaded;

        // 0.3.3: character_quests.json in memory (null until first read), guarded by diskLock. snapshotLock
        // keeps a disk-copy snapshot from landing on top of a fresh one.
        private readonly object diskLock = new object();
        private readonly object snapshotLock = new object();
        private Dictionary<string, CharacterQuestsCacheEntry> diskQuests;
        private readonly ConcurrentDictionary<int, string> lastLoggedPaths = new ConcurrentDictionary<int, string>();

        // 0.3.2: /v2/account's access list (GuildWars2, HeartOfThorns, ...), fetched once per subtoken.
        // Null until fetched, or after a failure: every season then counts as owned.
        private volatile IReadOnlyCollection<string> accountAccess;
        private volatile bool accessChecked;
        private string lastLoggedOwnership;

        // 0.3.1: characters whose creation date was checked this session, and the account whose
        // character list was last checked for deleted names. Both guarded by stateLock.
        private readonly HashSet<string> createdChecked = new HashSet<string>(StringComparer.Ordinal);
        private string rosterCheckedFor;

        // 1.1.0: goes up with every key Blish hands over, and whose the newest is (AccountKey; null until the API says). An answer asked
        // for with an older one is dropped: it can be another account's. Both guarded by stateLock.
        private int key;
        private string account;

        // 0.3.0: per-character pin, detected move and last-seen quest ids. Reached from the compute path
        // (thread pool), the Story tab (main thread) and PersistenceService.Save (autosave thread).
        private readonly object stateLock = new object();
        private readonly Dictionary<string, StoryCharacterState> characterStates = new Dictionary<string, StoryCharacterState>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> lastLoggedSelection = new Dictionary<string, string>(StringComparer.Ordinal);

        public StoryService(Gw2ApiManager gw2ApiManager, DirectoriesManager directoriesManager, Logger logger)
        {
            this.gw2ApiManager = gw2ApiManager;
            this.directoriesManager = directoriesManager;
            this.logger = logger;

            // Blish-wide static: unsubscribed in Dispose so a disabled module isn't kept alive.
            this.nameChangedHandler = (s, e) => this.OnCharacterChanged(e.Value);
            GameService.Gw2Mumble.PlayerCharacter.NameChanged += this.nameChangedHandler;
            this.CharacterName = NormalizeName(GameService.Gw2Mumble.PlayerCharacter.Name);
        }

        public string CharacterName { get; private set; }

        public StoryProgressSnapshot Snapshot { get; private set; }

        public event Action Changed;

        public bool IsRefreshing => this.refreshing;

        public IReadOnlyDictionary<int, IReadOnlyList<int>> StoryAchievements => this.storyAchievements;

        public IReadOnlyDictionary<int, int> WikiRanks => this.wikiRanks;

        public IReadOnlyDictionary<int, StoryInstance> Instances => this.storyInstances;

        public IReadOnlyDictionary<int, IReadOnlyList<StoryItem>> InstanceItems => this.instanceItems;

        public event Action StateChanged;

        public IDictionary<string, bool> SessionExpandState { get; } = new Dictionary<string, bool>(StringComparer.Ordinal);

        public StorySelection Selection
        {
            get
            {
                var snapshot = this.Snapshot;
                if (snapshot is null)
                {
                    return new StorySelection { Source = StorySelectionSource.None };
                }

                var state = this.GetState(snapshot.CharacterName);
                return StoryProgressCalculator.Resolve(snapshot, state?.PinnedStoryId, state?.DetectedStoryId, state?.DetectedReason);
            }
        }

        public StoryStatus Status
        {
            get
            {
                if (this.data is null)
                {
                    return this.dataFailed ? StoryStatus.DataUnavailable : StoryStatus.LoadingData;
                }

                // 0.3.3: a disk-copy snapshot shows while Blish's subtoken is still on its way.
                if (!this.subtokenReceived && !this.subtokenWaitExpired && this.Snapshot != null && this.Snapshot.CharacterName == this.CharacterName)
                {
                    return StoryStatus.Ok;
                }

                if (!this.subtokenReceived)
                {
                    return this.subtokenWaitExpired ? StoryStatus.NoApiKey : StoryStatus.WaitingForApi;
                }

                if (!this.HasPermission())
                {
                    return StoryStatus.NoPermission;
                }

                if (string.IsNullOrEmpty(this.CharacterName))
                {
                    return StoryStatus.NoCharacter;
                }

                if (this.Snapshot != null && this.Snapshot.CharacterName == this.CharacterName)
                {
                    return StoryStatus.Ok;
                }

                return this.characterFailed && !this.characterLoading ? StoryStatus.CharacterFetchFailed : StoryStatus.LoadingCharacter;
            }
        }

        public async Task LoadAsync(CancellationToken cancellationToken = default)
        {
            await this.LoadDataAsync(forceRefresh: false, cancellationToken);
        }

        public void OnSubtokenUpdated()
        {
            this.subtokenReceived = true;

            // A new subtoken may be a different account: ask again on the next compute.
            lock (this.stateLock)
            {
                this.key++;
                this.account = null;
                this.accessChecked = false;
            }

            this.LogPermissionState("subtoken updated");
            this.RaiseChanged();

            if (this.demand)
            {
                _ = this.RequestCharacterProgressAsync(force: true);
            }
        }

        public void OnSubtokenWaitExpired()
        {
            if (this.subtokenReceived)
            {
                return;
            }

            this.subtokenWaitExpired = true;
            this.logger.Info("Story: no API subtoken after the wait; the Story tab will say no API key reached Wisp.");
            this.RaiseChanged();
        }

        // 0.8.3: the Refresh button. A click while one is running joins it rather than stacking another.
        public Task RefreshAsync()
        {
            lock (this.refreshLock)
            {
                if (!this.refreshing)
                {
                    this.refreshing = true;
                    this.refreshTask = Task.Run(this.RunRefreshAsync);
                }

                return this.refreshTask;
            }
        }

        private async Task RunRefreshAsync()
        {
            try
            {
                this.RaiseChanged();
                this.logger.Info("Story: Refresh: downloading the data files again, then this character's quests.");

                if (this.data is null)
                {
                    // Nothing loaded yet (or the first load failed): the whole load, not just the files.
                    await this.LoadDataAsync(forceRefresh: true, this.disposeCts.Token);
                }
                else
                {
                    await this.dataLock.WaitAsync(this.disposeCts.Token);
                    try
                    {
                        await this.LoadDataFilesAsync(forceRefresh: true, this.disposeCts.Token);
                    }
                    finally
                    {
                        _ = this.dataLock.Release();
                    }

                    // Before the quest fetch, so the new files show even if that fails or can't run.
                    await this.RecomputeSnapshotAsync();
                }

                await this.RequestCharacterProgressAsync(force: true);
            }
            catch (OperationCanceledException)
            {
                // Module disabled mid-refresh.
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, "Story: Refresh failed; keeping what's shown.");
            }
            finally
            {
                this.refreshing = false;
                this.RaiseChanged();
            }
        }

        // The shown character's snapshot again, from the quest ids already held, under the current data files.
        private async Task RecomputeSnapshotAsync()
        {
            await this.characterLock.WaitAsync(this.disposeCts.Token);
            try
            {
                var name = this.CharacterName;
                if (name is null || this.Snapshot?.CharacterName != name)
                {
                    return;
                }

                var ids = this.characterCache.TryGetValue(name, out var memory) ? memory.Ids : this.ReadDiskQuests(name)?.Ids;
                if (ids is null)
                {
                    return;
                }

                var race = GameService.Gw2Mumble.IsAvailable ? GameService.Gw2Mumble.PlayerCharacter.Race.ToString() : null;
                var snapshot = StoryProgressCalculator.Compute(this.data, ids, name, race, this.questOrder, this.UnownedSeasonIds(), this.questPaths, this.questUnavailable);

                lock (this.snapshotLock)
                {
                    if (name != this.CharacterName)
                    {
                        return;
                    }

                    this.Snapshot = snapshot;
                }

                this.RaiseChanged();
            }
            finally
            {
                _ = this.characterLock.Release();
            }
        }

        public async Task RequestCharacterProgressAsync(bool force = false)
        {
            this.demand = true;
            var name = this.CharacterName;

            try
            {
                if (this.data is null)
                {
                    // LoadAsync is already running from startup; nothing to compute against yet. Its end
                    // calls back in here once data lands.
                    this.logger.Info("Story: character progress requested before story data loaded; will compute once it has.");
                    return;
                }

                // 0.3.3: something on screen now; the API refresh below replaces it.
                this.ShowFromDisk(name);

                if (!this.subtokenReceived || !this.HasPermission())
                {
                    this.LogPermissionState("progress requested");
                    this.RaiseChanged();
                    return;
                }

                if (string.IsNullOrEmpty(name))
                {
                    this.logger.Info("Story: no character name from Mumble (character select or GW2 not running); nothing to fetch.");
                    this.RaiseChanged();
                    return;
                }

                if (!force && this.characterCache.TryGetValue(name, out var cached) && DateTime.UtcNow - cached.FetchedUtc < CharacterCacheMaxAge)
                {
                    this.logger.Info($"Story: cache hit for character quests ({cached.Ids.Count} ids, fetched {(int)(DateTime.UtcNow - cached.FetchedUtc).TotalSeconds} s ago).");
                    await this.CheckAccessAsync();
                    await this.CheckCharactersAsync(name);
                    await this.ComputeAsync(name, cached.Ids, null);
                    return;
                }

                await this.characterLock.WaitAsync(this.disposeCts.Token);
                try
                {
                    this.characterLoading = true;
                    this.characterFailed = false;
                    this.RaiseChanged();

                    // 0.3.6: Refresh, a character change and the first fetch this session go to the network;
                    // Blish's shared Gw2Sharp cache can hold a stale list for minutes after a quest is done.
                    var fresh = force || !this.characterCache.ContainsKey(name);
                    var ids = await this.FetchCharacterQuestsAsync(name, fresh);

                    var fetchedUtc = DateTime.UtcNow;
                    this.characterCache[name] = (ids, fetchedUtc);
                    this.characterLoading = false;
                    await this.CheckAccessAsync();
                    await this.CheckCharactersAsync(name);

                    // Read after the checks: a remade character's old disk copy is gone by then.
                    var diskPrevious = this.ReadDiskQuests(name)?.Ids;
                    this.SaveDiskQuests(name, ids, fetchedUtc);
                    await this.ComputeAsync(name, ids, diskPrevious);
                }
                finally
                {
                    this.characterLoading = false;
                    _ = this.characterLock.Release();
                }
            }
            catch (OperationCanceledException)
            {
                // Module disabled mid-fetch.
            }
            catch (Exception ex)
            {
                this.characterFailed = true;
                this.logger.Warn(ex, $"Story: fetching the character's quests failed ({ex.Message}); {(this.Snapshot?.CharacterName == name ? "keeping what's shown" : "nothing to show")}, the Story tab will retry when reopened.");
                this.RaiseChanged();
            }
        }

        // 0.3.6: one quest-list fetch. fresh = straight to the network with the module's subtoken, past
        // Gw2Sharp's cache (keyed on endpoint path + locale + token hash, so a query string can't bust it;
        // lives until the response's Expires). Otherwise through Gw2Sharp, cache allowed, but a cached
        // answer older than a fetch already held (this session or the disk copy) loses to it.
        private async Task<IReadOnlyList<int>> FetchCharacterQuestsAsync(string name, bool fresh)
        {
            var stopwatch = Stopwatch.StartNew();
            if (fresh)
            {
                var token = this.GetAccessToken();
                if (!string.IsNullOrEmpty(token))
                {
                    try
                    {
                        var url = $"https://api.guildwars2.com/v2/characters/{Uri.EscapeDataString(name)}/quests";
                        var json = await url
                            .WithOAuthBearerToken(token)
                            .WithHeader("Cache-Control", "no-cache")
                            .WithHeader("User-Agent", "Wisp (Blish HUD module)")
                            .WithTimeout(QuestOrderTimeoutSeconds)
                            .GetStringAsync(this.disposeCts.Token);
                        var fetched = JsonSerializer.Deserialize<List<int>>(json) ?? new List<int>();
                        this.logger.Info($"Story: GET /v2/characters/{{name}}/quests -> {fetched.Count} quest ids in {stopwatch.ElapsedMilliseconds} ms from the network (cache bypassed).");
                        return fetched;
                    }
                    catch (Exception ex) when (!this.disposeCts.IsCancellationRequested && (ex is FlurlHttpException || ex is JsonException))
                    {
                        // Status code and type only: the message carries no token, but keep it that way.
                        var status = (ex as FlurlHttpException)?.Call?.HttpStatus;
                        this.logger.Warn($"Story: direct quest request failed ({ex.GetType().Name}{(status.HasValue ? $", HTTP {(int)status.Value}" : string.Empty)}) after {stopwatch.ElapsedMilliseconds} ms; asking through Gw2Sharp, which may answer from its cache.");
                        stopwatch.Restart();
                    }
                }
                else
                {
                    this.logger.Info("Story: no subtoken readable for a direct request; asking through Gw2Sharp, which may answer from its cache.");
                }
            }

            var response = await this.gw2ApiManager.Gw2ApiClient.V2.Characters[name].Quests.GetAsync(this.disposeCts.Token);
            var ids = response?.ToList() ?? new List<int>();
            var info = response?.HttpResponseInfo;
            var fromCache = info?.CacheState == Gw2Sharp.WebApi.Http.CacheState.FromCache;
            this.logger.Info($"Story: GET /v2/characters/{{name}}/quests -> {ids.Count} quest ids in {stopwatch.ElapsedMilliseconds} ms from {(fromCache ? "Gw2Sharp's cache" : info is null ? "Gw2Sharp (source unknown)" : "the network")}{(info is null ? string.Empty : $", API date {info.Date.UtcDateTime:HH:mm:ss} UTC")}.");

            if (fromCache && info != null)
            {
                var answeredUtc = info.Date.UtcDateTime;
                var memoryUtc = this.characterCache.TryGetValue(name, out var memory) ? memory.FetchedUtc : DateTime.MinValue;
                var disk = this.ReadDiskQuests(name);
                var diskUtc = disk?.FetchedUtc ?? DateTime.MinValue;
                if (memoryUtc > answeredUtc && memoryUtc >= diskUtc)
                {
                    this.logger.Info($"Story: that cached answer predates this session's fetch from {memoryUtc:HH:mm:ss} UTC; keeping that fetch's {memory.Ids.Count} ids.");
                    return memory.Ids;
                }

                if (diskUtc > answeredUtc && disk?.Ids != null)
                {
                    this.logger.Info($"Story: that cached answer predates the disk copy from {diskUtc:HH:mm:ss} UTC; keeping its {disk.Ids.Count} ids.");
                    return disk.Ids;
                }
            }

            return ids;
        }

        // The module's subtoken, read from Blish's connection (Gw2ApiManager keeps it private). Never logged.
        private string GetAccessToken()
        {
            try
            {
                var field = typeof(Gw2ApiManager).GetField("_connection", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var connection = field?.GetValue(this.gw2ApiManager) as Blish_HUD.Gw2WebApi.ManagedConnection;
                return connection?.Connection?.AccessToken;
            }
            catch (Exception ex)
            {
                this.logger.Warn($"Story: reading the subtoken for a direct request failed ({ex.GetType().Name}).");
                return null;
            }
        }

        public void PinStory(int? storyId)
        {
            var snapshot = this.Snapshot;
            var name = snapshot?.CharacterName;
            if (name is null || name != this.CharacterName)
            {
                return;
            }

            int? previous;
            lock (this.stateLock)
            {
                var state = this.GetOrCreateStateLocked(name);
                previous = state.PinnedStoryId;
                if (previous == storyId)
                {
                    return;
                }

                state.PinnedStoryId = storyId;
            }

            var story = snapshot.Seasons.SelectMany(s => s.Stories).FirstOrDefault(s => s.Id == storyId);
            this.logger.Info(storyId.HasValue
                ? $"Story: pin set to '{story?.Name ?? "?"}' (id {storyId}) for this character{(previous.HasValue ? $", replacing id {previous}" : string.Empty)}."
                : $"Story: pin cleared (was id {previous}); back to the auto guess.");

            this.LogSelectionIfChanged(name, "pin changed");
            this.RaiseStateChanged();
            this.RaiseChanged();
        }

        public IReadOnlyCollection<string> AccountCharacters { get; private set; } = Array.Empty<string>();

        public Dictionary<string, StoryCharacterState> SnapshotState()
        {
            lock (this.stateLock)
            {
                return this.characterStates.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.Ordinal);
            }
        }

        public void LoadState(IPersistenceService persistenceService)
        {
            var stored = persistenceService.Get()?.StoryCharacters ?? new Dictionary<string, StoryCharacterState>();

            lock (this.stateLock)
            {
                foreach (var entry in stored)
                {
                    if (!string.IsNullOrEmpty(entry.Key) && entry.Value != null)
                    {
                        this.characterStates[entry.Key] = entry.Value.Clone();
                    }
                }

                this.logger.Info($"Story: loaded saved story state for {this.characterStates.Count} character(s), {this.characterStates.Values.Count(s => s.PinnedStoryId.HasValue)} with a pin.");
            }
        }

        public void Dispose()
        {
            GameService.Gw2Mumble.PlayerCharacter.NameChanged -= this.nameChangedHandler;
            this.disposeCts.Cancel();
            this.disposeCts.Dispose();
        }

        private void OnCharacterChanged(string newName)
        {
            var name = NormalizeName(newName);
            if (name == this.CharacterName)
            {
                return;
            }

            this.logger.Info($"Story: character changed ('{this.CharacterName ?? "(none)"}' -> '{name ?? "(none)"}').");
            this.CharacterName = name;

            // A failure belongs to the character it happened on; the new one hasn't been tried yet.
            this.characterFailed = false;
            this.RaiseChanged();

            // 0.3.3: the disk copy costs no request, so it shows whether or not the tab has been opened.
            if (name != null)
            {
                _ = Task.Run(() => this.ShowFromDisk(name));
            }

            // Only fetch once someone has opened the Story tab this session: on demand, not on every login.
            if (this.demand && name != null)
            {
                // 0.3.6: force, so the first fetch after a switch skips both caches.
                _ = Task.Run(() => this.RequestCharacterProgressAsync(force: true));
            }
        }

        // previousFallback: the disk copy's ids, used as "last seen" only when the saved state has none.
        private async Task ComputeAsync(string name, IReadOnlyList<int> ids, IReadOnlyList<int> previousFallback)
        {
            var race = GameService.Gw2Mumble.IsAvailable ? GameService.Gw2Mumble.PlayerCharacter.Race.ToString() : null;
            var snapshot = StoryProgressCalculator.Compute(this.data, ids, name, race, this.questOrder, this.UnownedSeasonIds(), this.questPaths, this.questUnavailable);

            // A quest id the cache doesn't know means a game release newer than the cache: refetch the
            // public data once this session, then recompute.
            if (snapshot.UnknownQuestIdCount > 0 && !this.dataFetchedThisSession)
            {
                this.logger.Info($"Story: {snapshot.UnknownQuestIdCount} of the character's quest ids are missing from the cached /v2/quests; refetching story data.");
                await this.LoadDataAsync(forceRefresh: true, this.disposeCts.Token);
                snapshot = StoryProgressCalculator.Compute(this.data, ids, name, race, this.questOrder, this.UnownedSeasonIds(), this.questPaths, this.questUnavailable);
            }

            lock (this.snapshotLock)
            {
                // The character may have changed while this was computing; a stale snapshot is dropped.
                if (name != this.CharacterName)
                {
                    return;
                }

                this.Snapshot = snapshot;
            }

            this.LogSummary(snapshot, race);
            this.LogPaths(snapshot);
            this.TrackNewQuests(name, snapshot, ids, previousFallback);
            this.LogSelectionIfChanged(name, "refresh");
            this.RaiseChanged();
        }

        // 0.3.0: compares this refresh's quest ids with the last one saved for the character. New ids move
        // the auto guess to their story and, since 0.12.23, clear the "I'm here" pin; the first refresh for a
        // character only records the set.
        private void TrackNewQuests(string name, StoryProgressSnapshot snapshot, IReadOnlyList<int> ids, IReadOnlyList<int> previousFallback)
        {
            bool changed;
            int newCount;
            (int StoryId, string Reason)? move;
            int? clearedPin = null;

            lock (this.stateLock)
            {
                var state = this.GetOrCreateStateLocked(name);
                // 0.3.3: the disk copy stands in only when nothing was saved; fresh minus it is then the
                // ordinary new-ids case. The disk copy itself never goes through here.
                var previous = state.SeenQuestIds ?? previousFallback?.ToList();
                newCount = previous is null ? 0 : ids.Count(id => !previous.Contains(id));
                move = StoryProgressCalculator.DetectMove(snapshot, previous, ids);

                changed = previous is null || previous.Count != ids.Count || newCount > 0;
                state.SeenQuestIds = ids.ToList();

                if (move.HasValue)
                {
                    state.DetectedStoryId = move.Value.StoryId;
                    state.DetectedReason = move.Value.Reason;
                    changed = true;

                    // 0.12.23: a new quest clears the "I'm here" pin, so the detected move takes effect. A pin set
                    // after this stays until the next new quest.
                    if (StoryPinRule.NewQuestClearsPin(state.PinnedStoryId, previous, ids, newQuestMovesStory: true))
                    {
                        clearedPin = state.PinnedStoryId;
                        state.PinnedStoryId = null;
                        state.DetectedReason = StoryPinRule.ClearedReason(move.Value.Reason);
                    }
                }
            }

            if (newCount > 0)
            {
                this.logger.Info(move.HasValue
                    ? $"Story: {newCount} new quest id(s) since the last refresh. {move.Value.Reason}{(clearedPin.HasValue ? $" Pin cleared by the new quest (was id {clearedPin})." : string.Empty)}"
                    : $"Story: {newCount} new quest id(s) since the last refresh, none in a story this tab shows; auto guess unchanged.");
            }

            if (changed)
            {
                this.RaiseStateChanged();
            }
        }

        // Logs the story in effect (and why) whenever it differs from the last one logged for the character.
        private void LogSelectionIfChanged(string name, string context)
        {
            var selection = this.Selection;
            var key = $"{selection.Source}:{selection.StoryId}";

            lock (this.stateLock)
            {
                if (this.lastLoggedSelection.TryGetValue(name, out var last) && last == key)
                {
                    return;
                }

                this.lastLoggedSelection[name] = key;
            }

            this.logger.Info($"Story: story in effect is now id {selection.StoryId?.ToString() ?? "none"} ({selection.Source}, {context}): {selection.Reason}");
        }

        private StoryCharacterState GetState(string name)
        {
            if (name is null)
            {
                return null;
            }

            lock (this.stateLock)
            {
                return this.characterStates.TryGetValue(name, out var state) ? state.Clone() : null;
            }
        }

        private StoryCharacterState GetOrCreateStateLocked(string name)
        {
            if (!this.characterStates.TryGetValue(name, out var state))
            {
                state = new StoryCharacterState();
                this.characterStates[name] = state;
            }

            return state;
        }

        private void LogSummary(StoryProgressSnapshot snapshot, string race)
        {
            var stories = snapshot.Seasons.SelectMany(s => s.Stories).ToList();
            var top = stories
                .Where(s => s.HasProgress)
                .OrderByDescending(s => s.QuestsWithProgress)
                .Take(3)
                .Select(s => $"{s.Name} {s.QuestsWithProgress}/{s.TotalQuests}");
            var guess = stories.FirstOrDefault(s => s.Id == snapshot.GuessedStoryId);
            var branching = stories.Where(s => s.IsBranching && s.HasProgress).Select(s => $"{s.Name} {s.QuestsWithProgress} on record");

            this.logger.Info(
                $"Story: computed for race '{race ?? "unknown"}': {snapshot.QuestIdCount} quest ids, {snapshot.UnknownQuestIdCount} unknown, " +
                $"{stories.Count(s => s.HasProgress)} of {stories.Count} visible stories with progress. " +
                $"Top: {string.Join("; ", top)}. Branching (no total shown): {string.Join("; ", branching)}. " +
                $"Heuristic guess: {(guess is null ? "none" : $"{guess.Name} (id {guess.Id})")}.");
        }

        private async Task LoadDataAsync(bool forceRefresh, CancellationToken cancellationToken)
        {
            await this.dataLock.WaitAsync(cancellationToken);
            try
            {
                var path = this.GetCachePath();
                var cached = this.data ?? (path is null ? null : this.ReadCache(path));
                var fresh = cached != null
                    && cached.SchemaVersion == CacheSchemaVersion
                    && DateTime.UtcNow - cached.FetchedUtc < CacheMaxAge;

                if (fresh && !forceRefresh)
                {
                    this.logger.Info($"Story: cache hit for story data ({cached.Seasons.Count} seasons, {cached.Stories.Count} stories, {cached.Quests.Count} quests, fetched {cached.FetchedUtc:yyyy-MM-dd HH:mm} UTC).");
                    this.data = cached;
                }
                else
                {
                    this.logger.Info(cached is null
                        ? "Story: no usable story data cache; fetching."
                        : forceRefresh ? "Story: refreshing story data on request." : $"Story: story data cache is stale or an old schema (fetched {cached.FetchedUtc:yyyy-MM-dd} UTC, schema {cached.SchemaVersion}); refetching.");

                    try
                    {
                        var fetched = await this.FetchDataAsync(cancellationToken);
                        this.data = fetched;
                        this.dataFailed = false;
                        this.dataFetchedThisSession = true;
                        if (path != null)
                        {
                            this.WriteCache(path, fetched);
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        // Marked fetched anyway so the unknown-quest-id path doesn't retry on every compute.
                        this.dataFetchedThisSession = true;

                        if (cached != null)
                        {
                            this.logger.Warn(ex, "Story: fetching story data failed; keeping the cached copy.");
                            this.data = cached;
                        }
                        else
                        {
                            this.logger.Warn(ex, "Story: fetching story data failed and there is no cached copy; retrying in 5 minutes.");
                            this.dataFailed = true;
                            this.ScheduleRetry();
                        }
                    }
                }

                if (this.data != null)
                {
                    await this.LoadDataFilesAsync(forceRefresh, cancellationToken);
                }
            }
            finally
            {
                _ = this.dataLock.Release();
            }

            this.RaiseChanged();

            if (this.data != null && !forceRefresh)
            {
                this.ShowFromDisk(this.CharacterName);
            }

            if (this.data != null && this.demand && !forceRefresh)
            {
                _ = Task.Run(() => this.RequestCharacterProgressAsync());
            }
        }

        // The wisp-data files, all at once: an unreachable server then costs one timeout, not six.
        // Call with dataLock held. Each keeps its own copy when its download fails.
        private Task LoadDataFilesAsync(bool forceRefresh, CancellationToken cancellationToken)
            => Task.WhenAll(
                this.LoadQuestOrderAsync(forceRefresh, cancellationToken),
                this.LoadQuestPathsAsync(forceRefresh, cancellationToken),
                this.LoadQuestUnavailableAsync(forceRefresh, cancellationToken),
                this.LoadStoryAchievementsAsync(forceRefresh, cancellationToken),
                this.LoadWikiOrderAsync(forceRefresh, cancellationToken),
                this.LoadStoryInstancesAsync(forceRefresh, cancellationToken),
                this.LoadInstanceItemsAsync(forceRefresh, cancellationToken));

        private async Task<StoryData> FetchDataAsync(CancellationToken cancellationToken)
        {
            var v2 = this.gw2ApiManager.Gw2ApiClient.V2;
            var stopwatch = Stopwatch.StartNew();

            var stories = await v2.Stories.AllAsync(cancellationToken);
            this.logger.Info($"Story: GET /v2/stories?ids=all -> {stories.Count} stories in {stopwatch.ElapsedMilliseconds} ms.");

            stopwatch.Restart();
            var seasons = await v2.Stories.Seasons.AllAsync(cancellationToken);
            this.logger.Info($"Story: GET /v2/stories/seasons?ids=all -> {seasons.Count} seasons in {stopwatch.ElapsedMilliseconds} ms.");

            stopwatch.Restart();
            var quests = await v2.Quests.AllAsync(cancellationToken);
            this.logger.Info($"Story: GET /v2/quests?ids=all -> {quests.Count} quests in {stopwatch.ElapsedMilliseconds} ms.");

            return new StoryData
            {
                SchemaVersion = CacheSchemaVersion,
                FetchedUtc = DateTime.UtcNow,
                Seasons = seasons.Select(s => new StorySeasonInfo
                {
                    Id = NormalizeSeasonId(s.Id.ToString()),
                    Name = s.Name,
                    Order = s.Order,
                    Stories = s.Stories?.ToList() ?? new List<int>(),
                }).ToList(),
                Stories = stories.Select(s => new StoryInfo
                {
                    Id = s.Id,
                    SeasonId = NormalizeSeasonId(s.Season.ToString()),
                    Name = s.Name,
                    Order = s.Order,
                    Level = s.Level,
                    Races = s.Races?.Select(r => r.ToString()).ToList() ?? new List<string>(),
                }).ToList(),
                Quests = quests.Select(q => new QuestInfo
                {
                    Id = q.Id,
                    StoryId = q.Story,
                    Name = q.Name,
                    Level = q.Level,
                    Goals = q.Goals?.Select(g => new QuestGoalInfo { Active = g.Active, Complete = g.Complete }).ToList() ?? new List<QuestGoalInfo>(),
                }).ToList(),
            };
        }

        // 0.3.1: never throws (bar a cancel). A failed fetch keeps the cached file, or failing that the
        // in-memory copy, or none: quests then sort by level as before.
        private async Task LoadQuestOrderAsync(bool forceRefresh, CancellationToken cancellationToken)
        {
            if (this.questOrder != null && !forceRefresh)
            {
                return;
            }

            var (loaded, source) = await this.LoadDataFileAsync(QuestOrderUrl, QuestOrderFileName, ParseQuestOrder, "the quest play order", "quests sort by level", forceRefresh, cancellationToken);
            if (loaded is null)
            {
                return;
            }

            this.questOrder = loaded;
            var questCount = this.data?.Quests?.Count ?? 0;
            var ordered = this.data?.Quests?.Count(q => loaded.ContainsKey(q.Id)) ?? 0;
            this.logger.Info($"Story: quest play order from {source}: {ordered} of {questCount} quests got a wiki order; the rest sort by level.");
        }

        // 0.3.3: same rules as the play order. Without it, branching stories show the plain ordered list.
        private async Task LoadQuestPathsAsync(bool forceRefresh, CancellationToken cancellationToken)
        {
            if (this.questPaths != null && !forceRefresh)
            {
                return;
            }

            var (loaded, source) = await this.LoadDataFileAsync(QuestPathsUrl, QuestPathsFileName, ParseQuestPaths, "the quest paths", "branching stories show the plain list", forceRefresh, cancellationToken);
            if (loaded is null)
            {
                return;
            }

            this.questPaths = loaded;
            var questCount = this.data?.Quests?.Count ?? 0;
            var linked = this.data?.Quests?.Count(q => loaded.ContainsKey(q.Id)) ?? 0;
            this.logger.Info($"Story: quest paths from {source}: {linked} of {questCount} quests got links.");
        }

        // 0.3.4: same rules as the play order. Without it, every quest shows.
        private async Task LoadQuestUnavailableAsync(bool forceRefresh, CancellationToken cancellationToken)
        {
            if (this.questUnavailable != null && !forceRefresh)
            {
                return;
            }

            var (loaded, source) = await this.LoadDataFileAsync(QuestUnavailableUrl, QuestUnavailableFileName, ParseQuestUnavailable, "the unavailable quest list", "every quest shows", forceRefresh, cancellationToken);
            if (loaded is null)
            {
                return;
            }

            var ids = new HashSet<int>(loaded.Keys);
            this.questUnavailable = ids;
            var known = this.data?.Quests?.Count(q => ids.Contains(q.Id)) ?? 0;
            this.logger.Info($"Story: unavailable quests from {source}: {known} of {ids.Count} ids hid from the tree, counts and guess (a quest on record for the character still shows).");
        }

        // 0.4.0: same rules as the play order. Without it, no story shows related achievements.
        private async Task LoadStoryAchievementsAsync(bool forceRefresh, CancellationToken cancellationToken)
        {
            if (this.storyAchievementsLoaded && !forceRefresh)
            {
                return;
            }

            var (loaded, source) = await this.LoadDataFileAsync(StoryAchievementsUrl, StoryAchievementsFileName, ParseStoryAchievements, "the story achievement links", "no story shows related achievements", forceRefresh, cancellationToken);
            if (loaded is null)
            {
                return;
            }

            this.storyAchievementsLoaded = true;
            this.storyAchievements = loaded.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<int>)kv.Value);
            var storyCount = this.data?.Stories?.Count ?? 0;
            var linked = this.data?.Stories?.Count(s => loaded.ContainsKey(s.Id)) ?? 0;
            this.logger.Info($"Story: story achievement links from {source}: {linked} of {storyCount} stories have related achievements ({loaded.Values.Sum(v => v.Count)} links).");
        }

        // 0.7.2: same rules as the play order. Without it, "Wiki order" shows the default order.
        private async Task LoadWikiOrderAsync(bool forceRefresh, CancellationToken cancellationToken)
        {
            if (this.wikiOrderLoaded && !forceRefresh)
            {
                return;
            }

            var (loaded, source) = await this.LoadDataFileAsync(WikiOrderUrl, WikiOrderFileName, ParseWikiOrder, "the wiki achievement order", "\"Wiki order\" shows the default order", forceRefresh, cancellationToken);
            if (loaded is null)
            {
                return;
            }

            this.wikiOrderLoaded = true;
            this.wikiRanks = StoryOrdering.WikiRanks(loaded.Select(kv => (kv.Key, kv.Value.CategoryOrder, kv.Value.CategoryId, kv.Value.Row)));
            this.logger.Info($"Story: wiki achievement order from {source}: {loaded.Count} achievements.");
        }

        // 0.8.0: same rules as the play order. Without it, no achievement shows under a quest.
        private async Task LoadStoryInstancesAsync(bool forceRefresh, CancellationToken cancellationToken)
        {
            if (this.storyInstancesLoaded && !forceRefresh)
            {
                return;
            }

            var (loaded, source) = await this.LoadDataFileAsync(StoryInstancesUrl, StoryInstancesFileName, ParseStoryInstances, "the story instances", "no achievement shows under a quest", forceRefresh, cancellationToken);
            if (loaded is null)
            {
                return;
            }

            this.storyInstancesLoaded = true;
            this.storyInstances = loaded;
            this.logger.Info($"Story: story instances from {source}: {loaded.Count} achievements, {loaded.Values.Count(v => v.FinishOnly)} finish only.");
        }

        // story_instances.json: {"817": ["Scarlet's Playhouse", 0], ...}. Entries that aren't that shape are skipped.
        private static Dictionary<int, StoryInstance> ParseStoryInstances(string json)
        {
            var result = new Dictionary<int, StoryInstance>();
            using (var document = JsonDocument.Parse(json))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return result;
                }

                foreach (var property in document.RootElement.EnumerateObject())
                {
                    var value = property.Value;
                    if (int.TryParse(property.Name, out var id)
                        && value.ValueKind == JsonValueKind.Array
                        && value.GetArrayLength() == 2
                        && value[0].ValueKind == JsonValueKind.String
                        && value[1].ValueKind == JsonValueKind.Number && value[1].TryGetInt32(out var finishOnly))
                    {
                        result[id] = new StoryInstance(value[0].GetString(), finishOnly != 0);
                    }
                }
            }

            return result;
        }

        // 0.8.4: same rules as the play order. Without it, an achievement spread over instances stays outside them.
        private async Task LoadInstanceItemsAsync(bool forceRefresh, CancellationToken cancellationToken)
        {
            if (this.instanceItemsLoaded && !forceRefresh)
            {
                return;
            }

            var (loaded, source) = await this.LoadDataFileAsync(StoryInstanceItemsUrl, StoryInstanceItemsFileName, ParseInstanceItems, "the story instance items", "no achievement shows items under a quest", forceRefresh, cancellationToken);
            if (loaded is null)
            {
                return;
            }

            this.instanceItemsLoaded = true;
            this.instanceItems = loaded;
            this.logger.Info($"Story: story instance items from {source}: {loaded.Count} achievements.");
        }

        // story_instance_items.json: {"6760": [["The Tower of Nightmares", "Recording 1"], ...], ...}, one pair
        // per API bit in bit order. An entry with a pair of another shape is skipped.
        private static Dictionary<int, IReadOnlyList<StoryItem>> ParseInstanceItems(string json)
        {
            var result = new Dictionary<int, IReadOnlyList<StoryItem>>();
            using (var document = JsonDocument.Parse(json))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return result;
                }

                foreach (var property in document.RootElement.EnumerateObject())
                {
                    var value = property.Value;
                    if (int.TryParse(property.Name, out var id)
                        && value.ValueKind == JsonValueKind.Array
                        && value.EnumerateArray().All(pair => pair.ValueKind == JsonValueKind.Array
                            && pair.GetArrayLength() == 2
                            && pair[0].ValueKind == JsonValueKind.String
                            && pair[1].ValueKind == JsonValueKind.String))
                    {
                        result[id] = value.EnumerateArray().Select((pair, bit) => new StoryItem(bit, pair[0].GetString(), pair[1].GetString())).ToList();
                    }
                }
            }

            return result;
        }

        // wiki_order.json: {"4093": [-602, 203, 0], ...}. Entries that aren't that shape are skipped.
        private static Dictionary<int, (double CategoryOrder, int CategoryId, int Row)> ParseWikiOrder(string json)
        {
            var result = new Dictionary<int, (double CategoryOrder, int CategoryId, int Row)>();
            using (var document = JsonDocument.Parse(json))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return result;
                }

                foreach (var property in document.RootElement.EnumerateObject())
                {
                    var value = property.Value;
                    if (int.TryParse(property.Name, out var id)
                        && value.ValueKind == JsonValueKind.Array
                        && value.GetArrayLength() == 3
                        && value[0].ValueKind == JsonValueKind.Number
                        && value[1].ValueKind == JsonValueKind.Number && value[1].TryGetInt32(out var category)
                        && value[2].ValueKind == JsonValueKind.Number && value[2].TryGetInt32(out var row))
                    {
                        result[id] = (value[0].GetDouble(), category, row);
                    }
                }
            }

            return result;
        }

        // story_achievements.json: {"11": [2391, 2427, ...], ...}. Non-numeric entries are skipped.
        private static Dictionary<int, List<int>> ParseStoryAchievements(string json)
        {
            var result = new Dictionary<int, List<int>>();
            using (var document = JsonDocument.Parse(json))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return result;
                }

                foreach (var property in document.RootElement.EnumerateObject())
                {
                    if (!int.TryParse(property.Name, out var storyId) || property.Value.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    var ids = new List<int>();
                    foreach (var element in property.Value.EnumerateArray())
                    {
                        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var id) && !ids.Contains(id))
                        {
                            ids.Add(id);
                        }
                    }

                    if (ids.Count > 0)
                    {
                        result[storyId] = ids;
                    }
                }
            }

            return result;
        }

        // quest_unavailable.json: {"note": "...", "ids": [317, 318, ...]}. Kept as id -> true so it shares
        // LoadDataFileAsync with the other files.
        private static Dictionary<int, bool> ParseQuestUnavailable(string json)
        {
            var result = new Dictionary<int, bool>();
            using (var document = JsonDocument.Parse(json))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object
                    || !document.RootElement.TryGetProperty("ids", out var array)
                    || array.ValueKind != JsonValueKind.Array)
                {
                    return result;
                }

                foreach (var element in array.EnumerateArray())
                {
                    if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var id))
                    {
                        result[id] = true;
                    }
                }
            }

            return result;
        }

        // A public file from the wisp-data repo, cached under the data folder for CacheMaxAge. Never
        // throws (bar a cancel): a failed or empty download falls back to the cached file even if stale,
        // else returns null.
        private async Task<(Dictionary<int, T> Loaded, string Source)> LoadDataFileAsync<T>(string url, string fileName, Func<string, Dictionary<int, T>> parse, string what, string fallback, bool forceRefresh, CancellationToken cancellationToken)
        {
            var path = this.GetCachePath(fileName);

            try
            {
                var fresh = path != null && File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < CacheMaxAge;
                if (fresh && !forceRefresh)
                {
                    var cached = parse(File.ReadAllText(path));
                    if (cached.Count > 0)
                    {
                        return (cached, "cache");
                    }
                }
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, $"Story: {fileName} is unreadable; refetching.");
            }

            try
            {
                var stopwatch = Stopwatch.StartNew();
                var json = await url.WithTimeout(QuestOrderTimeoutSeconds).GetStringAsync(cancellationToken);
                var loaded = parse(json);
                if (loaded.Count == 0)
                {
                    // A valid but empty file is a publishing slip, not data: keep the cached copy.
                    throw new InvalidDataException($"{fileName} downloaded with no usable entries.");
                }

                this.logger.Info($"Story: GET {fileName} -> {loaded.Count} entries in {stopwatch.ElapsedMilliseconds} ms.");
                if (path != null)
                {
                    this.WriteText(path, json, fileName);
                }

                return (loaded, "download");
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, $"Story: fetching {what} failed; using a cached copy if there is one, else {fallback}.");
                try
                {
                    if (path != null && File.Exists(path))
                    {
                        var stale = parse(File.ReadAllText(path));
                        if (stale.Count > 0)
                        {
                            return (stale, "stale cache");
                        }
                    }
                }
                catch (Exception readEx)
                {
                    this.logger.Warn(readEx, $"Story: {fileName} is unreadable too.");
                }
            }

            return (null, null);
        }

        // quest_paths.json: {"15": {"p": [], "n": [17, 21, 25]}, ...}. Entries that aren't that shape are skipped.
        private static Dictionary<int, QuestLinks> ParseQuestPaths(string json)
        {
            List<int> Ids(JsonElement entry, string name)
            {
                var ids = new List<int>();
                if (entry.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array)
                {
                    foreach (var element in array.EnumerateArray())
                    {
                        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var id))
                        {
                            ids.Add(id);
                        }
                    }
                }

                return ids;
            }

            var result = new Dictionary<int, QuestLinks>();
            using (var document = JsonDocument.Parse(json))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return result;
                }

                foreach (var property in document.RootElement.EnumerateObject())
                {
                    if (!int.TryParse(property.Name, out var id) || property.Value.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    var links = new QuestLinks { Previous = Ids(property.Value, "p"), Next = Ids(property.Value, "n") };
                    if (links.Previous.Count > 0 || links.Next.Count > 0)
                    {
                        result[id] = links;
                    }
                }
            }

            return result;
        }

        // 0.3.3: one line per branching story, logged when it changes.
        private void LogPaths(StoryProgressSnapshot snapshot)
        {
            foreach (var story in snapshot.Seasons.SelectMany(s => s.Stories).Where(s => s.HasPathBranches))
            {
                var done = story.Quests.Count(q => q.Done);
                var line = story.NotTakenCount > 0
                    ? $"Story: paths for '{story.Name}' (id {story.Id}): {story.Quests.Count - story.NotTakenCount} on the path, {story.NotTakenCount} on branches not taken, {done} done."
                    : $"Story: paths for '{story.Name}' (id {story.Id}): {(done == 0 ? "no quest done yet" : $"{done} done, none on a decided branch")}; plain list of {story.Quests.Count}.";

                if (!this.lastLoggedPaths.TryGetValue(story.Id, out var last) || last != line)
                {
                    this.lastLoggedPaths[story.Id] = line;
                    this.logger.Info(line);
                }
            }
        }

        // 0.3.3: computes and shows the character's last known quest ids (this session's fetch, else the
        // disk copy) when nothing is shown for it yet. No request, no detect-move. Returns true if shown.
        private bool ShowFromDisk(string name)
        {
            try
            {
                if (this.data is null || name is null || this.Snapshot?.CharacterName == name)
                {
                    return false;
                }

                IReadOnlyList<int> ids;
                string from;
                if (this.characterCache.TryGetValue(name, out var memory))
                {
                    ids = memory.Ids;
                    from = $"this session's fetch from {memory.FetchedUtc:HH:mm} UTC";
                }
                else
                {
                    var entry = this.ReadDiskQuests(name);
                    if (entry is null)
                    {
                        return false;
                    }

                    ids = entry.Ids;
                    from = $"the disk copy from {entry.FetchedUtc:yyyy-MM-dd HH:mm} UTC";
                }

                var race = GameService.Gw2Mumble.IsAvailable ? GameService.Gw2Mumble.PlayerCharacter.Race.ToString() : null;
                var snapshot = StoryProgressCalculator.Compute(this.data, ids, name, race, this.questOrder, this.UnownedSeasonIds(), this.questPaths, this.questUnavailable);

                lock (this.snapshotLock)
                {
                    // A fresh snapshot may have landed meanwhile; it wins.
                    if (name != this.CharacterName || this.Snapshot?.CharacterName == name)
                    {
                        return false;
                    }

                    this.Snapshot = snapshot;
                }

                this.logger.Info($"Story: showing {ids.Count} quest ids from {from} until the API answers.");
                this.LogSummary(snapshot, race);
                this.LogPaths(snapshot);
                this.LogSelectionIfChanged(name, "saved copy");
                this.RaiseChanged();
                return true;
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, "Story: showing the saved quest list failed; waiting for the API.");
                return false;
            }
        }

        private CharacterQuestsCacheEntry ReadDiskQuests(string name)
        {
            lock (this.diskLock)
            {
                return this.DiskQuestsLocked().TryGetValue(name, out var entry) ? entry : null;
            }
        }

        private void SaveDiskQuests(string name, IReadOnlyList<int> ids, DateTime fetchedUtc)
        {
            string json;
            lock (this.diskLock)
            {
                this.DiskQuestsLocked()[name] = new CharacterQuestsCacheEntry { FetchedUtc = fetchedUtc, Ids = ids.ToList() };
                json = JsonSerializer.Serialize(this.diskQuests);
            }

            this.WriteDiskQuests(json);
        }

        private void RemoveDiskQuests(IEnumerable<string> names)
        {
            string json = null;
            lock (this.diskLock)
            {
                var all = this.DiskQuestsLocked();
                var removed = names.Count(n => all.Remove(n));
                if (removed > 0)
                {
                    json = JsonSerializer.Serialize(all);
                }
            }

            if (json != null)
            {
                this.WriteDiskQuests(json);
            }
        }

        private void WriteDiskQuests(string json)
        {
            var path = this.GetCachePath(CharacterQuestsFileName);
            if (path != null)
            {
                this.WriteText(path, json, CharacterQuestsFileName);
            }
        }

        private Dictionary<string, CharacterQuestsCacheEntry> DiskQuestsLocked()
        {
            if (this.diskQuests != null)
            {
                return this.diskQuests;
            }

            this.diskQuests = new Dictionary<string, CharacterQuestsCacheEntry>(StringComparer.Ordinal);
            var path = this.GetCachePath(CharacterQuestsFileName);
            try
            {
                if (path != null && File.Exists(path))
                {
                    var read = JsonSerializer.Deserialize<Dictionary<string, CharacterQuestsCacheEntry>>(File.ReadAllText(path));
                    foreach (var entry in read ?? new Dictionary<string, CharacterQuestsCacheEntry>())
                    {
                        if (!string.IsNullOrEmpty(entry.Key) && entry.Value?.Ids != null)
                        {
                            this.diskQuests[entry.Key] = entry.Value;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                this.logger.Warn($"Story: {CharacterQuestsFileName} is unreadable ({ex.Message}); starting without saved quest lists.");
            }

            return this.diskQuests;
        }

        private static Dictionary<int, QuestOrder> ParseQuestOrder(string json)
        {
            double? At(JsonElement array, int index)
            {
                if (array.GetArrayLength() <= index)
                {
                    return null;
                }

                var element = array[index];
                return element.ValueKind == JsonValueKind.Number ? element.GetDouble() : (double?)null;
            }

            var result = new Dictionary<int, QuestOrder>();
            using (var document = JsonDocument.Parse(json))
            {
                foreach (var property in document.RootElement.EnumerateObject())
                {
                    if (!int.TryParse(property.Name, out var id) || property.Value.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    var order = new QuestOrder { Chapter = At(property.Value, 0), SortKey = At(property.Value, 1), Step = At(property.Value, 2) };
                    if (order.Chapter.HasValue || order.SortKey.HasValue || order.Step.HasValue)
                    {
                        result[id] = order;
                    }
                }
            }

            return result;
        }

        // 0.3.2: which expansions the account owns, once per subtoken, and since 1.1.0 which account it is. Never throws (bar a cancel
        // on dispose): a failure or a missing permission leaves accountAccess null, so nothing is flagged, and the next compute asks again.
        private async Task CheckAccessAsync()
        {
            int key;
            lock (this.stateLock)
            {
                if (this.accessChecked)
                {
                    return;
                }

                this.accessChecked = true;
                key = this.key;
            }

            try
            {
                var account = await this.gw2ApiManager.Gw2ApiClient.V2.Account.GetAsync(this.disposeCts.Token);
                // Values newer than Gw2Sharp's GameAccess enum (JanthirWilds, VisionsOfEternity, ...) arrive
                // as unknowns: their raw string is the API's own value.
                var access = new List<string>();
                var flags = account?.Access;
                var entries = (flags?.List ?? (IEnumerable<ApiEnum<GameAccess>>)Array.Empty<ApiEnum<GameAccess>>())
                    .Concat(flags?.UnknownList ?? (IEnumerable<ApiEnum<GameAccess>>)Array.Empty<ApiEnum<GameAccess>>());
                foreach (var entry in entries)
                {
                    var value = entry.IsUnknown ? entry.RawValue
                        : entry.Value == GameAccess.Unknown || entry.Value == GameAccess.None ? null
                        : entry.Value.ToString();
                    if (!string.IsNullOrEmpty(value) && !access.Contains(value))
                    {
                        access.Add(value);
                    }
                }

                lock (this.stateLock)
                {
                    if (key == this.key)
                    {
                        this.accountAccess = access;
                        this.account = account is null ? null : AccountKey.Of(account.Id);
                    }
                }
            }
            catch (OperationCanceledException) when (this.disposeCts.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                lock (this.stateLock)
                {
                    if (key != this.key)
                    {
                        return;
                    }

                    this.accountAccess = null;
                    this.accessChecked = false;
                }

                this.logger.Warn(ex, "Story: GET /v2/account failed; every expansion shows as owned this time.");
            }
        }

        private HashSet<string> UnownedSeasonIds()
        {
            var access = this.accountAccess;
            var unowned = ExpansionOwnership.UnownedSeasonIds(this.data?.Seasons, access);

            var line = access is null || access.Count == 0
                ? "Story: no account access list; every expansion shows as owned."
                : $"Story: account access [{string.Join(", ", access)}]; seasons flagged not owned: " +
                  (unowned.Count == 0 ? "none." : string.Join(", ", this.data.Seasons.Where(s => s.Id != null && unowned.Contains(s.Id)).Select(s => s.Name)) + ".");

            // Once per change, not on every refresh.
            if (line != this.lastLoggedOwnership)
            {
                this.lastLoggedOwnership = line;
                this.logger.Info(line);
            }

            return unowned;
        }

        // 0.3.1: once per character per session, compare its creation date with the stored one (a new
        // date under the same name is a deleted-and-remade character, so its pin and detection go); once
        // per session and account, drop saved state for that account's characters it no longer has. Failures only log.
        private async Task CheckCharactersAsync(string name)
        {
            var v2 = this.gw2ApiManager.Gw2ApiClient.V2;

            bool checkRoster;
            int key;
            string account;
            lock (this.stateLock)
            {
                key = this.key;
                account = this.account;

                // Set only after a successful call, so one failure doesn't turn pruning off for the session. With the account not known, the
                // names are only for the problem report.
                checkRoster = account is null ? this.AccountCharacters.Count == 0 : this.rosterCheckedFor != account;
            }

            if (checkRoster)
            {
                try
                {
                    var names = await v2.Characters.IdsAsync(this.disposeCts.Token);
                    if (names?.Count > 0)
                    {
                        IReadOnlyList<string> pruned = Array.Empty<string>();
                        var changed = false;

                        lock (this.stateLock)
                        {
                            this.AccountCharacters = this.AccountCharacters.Union(names).ToList();

                            if (account != null && key == this.key)
                            {
                                this.rosterCheckedFor = account;
                                (pruned, changed) = StoryRoster.Settle(this.characterStates, names.ToList(), account, new[] { name, this.CharacterName });

                                foreach (var gone in pruned)
                                {
                                    _ = this.lastLoggedSelection.Remove(gone);
                                }
                            }
                        }

                        if (pruned.Count > 0)
                        {
                            this.RemoveDiskQuests(pruned);
                            this.logger.Info($"Story: pruned saved story state for {pruned.Count} character(s) no longer on the account: {string.Join(", ", pruned)}.");
                        }

                        if (changed)
                        {
                            this.RaiseStateChanged();
                        }
                    }
                }
                catch (OperationCanceledException) when (this.disposeCts.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    this.logger.Warn(ex, "Story: GET /v2/characters failed; saved state for deleted characters is kept for now.");
                }
            }

            lock (this.stateLock)
            {
                if (this.createdChecked.Contains(name))
                {
                    return;
                }
            }

            try
            {
                // 0.3.3: not .Core: Gw2Sharp 1.7.3's CharactersCore.Guild is a non-nullable Guid, so /core
                // throws a JsonException for any character not representing a guild ("guild": null).
                // The full character model has Guid? there and carries the same created date.
                var character = await v2.Characters[name].GetAsync(this.disposeCts.Token);
                var created = character.Created.UtcDateTime;

                DateTime? previous;
                lock (this.stateLock)
                {
                    _ = this.createdChecked.Add(name);
                    var state = this.GetOrCreateStateLocked(name);
                    previous = state.CreatedUtc;
                    if (previous.HasValue && previous.Value != created)
                    {
                        this.characterStates[name] = new StoryCharacterState { Account = this.account, CreatedUtc = created };
                        _ = this.lastLoggedSelection.Remove(name);
                    }
                    else
                    {
                        state.CreatedUtc = created;
                    }
                }

                if (previous.HasValue && previous.Value != created)
                {
                    this.RemoveDiskQuests(new[] { name });
                    this.logger.Info($"Story: this character was created {created:yyyy-MM-dd HH:mm} UTC, not {previous.Value:yyyy-MM-dd HH:mm} UTC as saved: a new character under the same name. Its pin and auto guess were reset.");
                }

                if (previous != created)
                {
                    this.RaiseStateChanged();
                }
            }
            catch (OperationCanceledException) when (this.disposeCts.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, $"Story: GET /v2/characters/{{name}} failed ({ex.GetType().Name}: {ex.Message}); the creation-date check is skipped this time.");
            }
        }

        // Null when the data folder can't be created (permissions, a OneDrive-redirected path): the story
        // data then lives in memory only and is refetched next start.
        private string GetCachePath(string fileName = CacheFileName)
        {
            try
            {
                var folder = this.directoriesManager.GetFullDirectoryPath(ModuleConstants.DataDirectoryName);
                _ = Directory.CreateDirectory(folder);
                return Path.Combine(folder, fileName);
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, $"Story: couldn't create the data folder; {fileName} won't be read or written this time.");
                return null;
            }
        }

        private StoryData ReadCache(string path)
        {
            if (!File.Exists(path))
            {
                return null;
            }

            try
            {
                var cached = JsonSerializer.Deserialize<StoryData>(File.ReadAllText(path));
                return cached?.Seasons?.Count > 0 && cached.Stories?.Count > 0 && cached.Quests?.Count > 0 ? cached : null;
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, $"Story: {CacheFileName} is unreadable; refetching.");
                return null;
            }
        }

        private void WriteCache(string path, StoryData value) => this.WriteText(path, JsonSerializer.Serialize(value), CacheFileName);

        private void WriteText(string path, string text, string fileName)
        {
            try
            {
                // Temp file then replace, so a crash mid-write can't leave a half-written cache behind.
                var temp = path + ".tmp";
                File.WriteAllText(temp, text);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                File.Move(temp, path);
                this.logger.Info($"Story: wrote {fileName} ({new FileInfo(path).Length / 1024} KB).");
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, $"Story: couldn't write {fileName}; the data will be refetched next start.");
            }
        }

        private void ScheduleRetry()
        {
            if (this.retryScheduled)
            {
                return;
            }

            this.retryScheduled = true;
            var token = this.disposeCts.Token;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(TimeSpan.FromMinutes(5), token);
                    this.logger.Info("Story: retrying the story data fetch.");

                    // Cleared before the attempt so a failed one schedules the next: the tab keeps saying
                    // "Retrying in 5 minutes", and that stays true. dataFailed stays set until a fetch
                    // succeeds, so the tab doesn't flip back to "Loading" in between.
                    this.retryScheduled = false;
                    await this.LoadDataAsync(forceRefresh: false, token);
                }
                catch (OperationCanceledException)
                {
                    // Module disabled while waiting.
                }
                catch (Exception ex)
                {
                    this.logger.Warn(ex, "Story: the story data retry threw; retrying in 5 minutes.");
                    this.retryScheduled = false;
                    if (this.data is null)
                    {
                        this.ScheduleRetry();
                    }
                }
            }, token);
        }

        private bool HasPermission() => this.gw2ApiManager.HasPermissions(RequiredPermissions);

        // Logged once per change of state, not on every refresh.
        private void LogPermissionState(string context)
        {
            var has = this.HasPermission();
            if (this.lastLoggedPermission == has)
            {
                return;
            }

            this.lastLoggedPermission = has;
            this.logger.Info(has
                ? $"Story: API permissions account + characters granted ({context})."
                : $"Story: API permission 'characters' (with 'account') not granted ({context}); the Story tab asks the user to turn Wisp off, tick Characters, turn Wisp back on (Manage Modules > Wisp).");
        }

        private void RaiseStateChanged()
        {
            try
            {
                this.StateChanged?.Invoke();
            }
            catch (Exception ex)
            {
                this.logger.Error(ex, "Story: exception in a StateChanged subscriber.");
            }
        }

        private void RaiseChanged()
        {
            try
            {
                this.Changed?.Invoke();
            }
            catch (Exception ex)
            {
                this.logger.Error(ex, "Story: exception in a Changed subscriber.");
            }
        }

        private static string NormalizeName(string name) => string.IsNullOrWhiteSpace(name) ? null : name;

        private static string NormalizeSeasonId(string id) => id?.Trim().ToUpperInvariant();
    }
}
