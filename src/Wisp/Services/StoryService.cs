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
        private bool? lastLoggedPermission;
        private volatile IReadOnlyDictionary<int, QuestOrder> questOrder;

        // 0.3.2: /v2/account's access list (GuildWars2, HeartOfThorns, ...), fetched once per subtoken.
        // Null until fetched, or after a failure: every season then counts as owned.
        private volatile IReadOnlyCollection<string> accountAccess;
        private volatile bool accessChecked;
        private string lastLoggedOwnership;

        // 0.3.1: characters whose creation date was checked this session, and whether the account's
        // character list has been checked for deleted names. Both guarded by stateLock.
        private readonly HashSet<string> createdChecked = new HashSet<string>(StringComparer.Ordinal);
        private bool rosterChecked;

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
            this.accessChecked = false;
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
                    await this.CheckCharactersAsync(name);
                    await this.CheckAccessAsync();
                    await this.ComputeAsync(name, cached.Ids);
                    return;
                }

                await this.characterLock.WaitAsync(this.disposeCts.Token);
                try
                {
                    this.characterLoading = true;
                    this.characterFailed = false;
                    this.RaiseChanged();

                    var stopwatch = Stopwatch.StartNew();
                    var response = await this.gw2ApiManager.Gw2ApiClient.V2.Characters[name].Quests.GetAsync(this.disposeCts.Token);
                    var ids = response?.ToList() ?? new List<int>();
                    this.logger.Info($"Story: GET /v2/characters/{{name}}/quests -> {ids.Count} quest ids in {stopwatch.ElapsedMilliseconds} ms.");

                    this.characterCache[name] = (ids, DateTime.UtcNow);
                    this.characterLoading = false;
                    await this.CheckCharactersAsync(name);
                    await this.CheckAccessAsync();
                    await this.ComputeAsync(name, ids);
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
                this.logger.Warn(ex, "Story: fetching the character's quests failed; the Story tab will retry when reopened.");
                this.RaiseChanged();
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

            // Only fetch once someone has opened the Story tab this session: on demand, not on every login.
            if (this.demand && name != null)
            {
                _ = Task.Run(() => this.RequestCharacterProgressAsync());
            }
        }

        private async Task ComputeAsync(string name, IReadOnlyList<int> ids)
        {
            var race = GameService.Gw2Mumble.IsAvailable ? GameService.Gw2Mumble.PlayerCharacter.Race.ToString() : null;
            var snapshot = StoryProgressCalculator.Compute(this.data, ids, name, race, this.questOrder, this.UnownedSeasonIds());

            // A quest id the cache doesn't know means a game release newer than the cache: refetch the
            // public data once this session, then recompute.
            if (snapshot.UnknownQuestIdCount > 0 && !this.dataFetchedThisSession)
            {
                this.logger.Info($"Story: {snapshot.UnknownQuestIdCount} of the character's quest ids are missing from the cached /v2/quests; refetching story data.");
                await this.LoadDataAsync(forceRefresh: true, this.disposeCts.Token);
                snapshot = StoryProgressCalculator.Compute(this.data, ids, name, race, this.questOrder, this.UnownedSeasonIds());
            }

            // The character may have changed while this was computing; a stale snapshot is dropped.
            if (name != this.CharacterName)
            {
                return;
            }

            this.Snapshot = snapshot;
            this.LogSummary(snapshot, race);
            this.TrackNewQuests(name, snapshot, ids);
            this.LogSelectionIfChanged(name, "refresh");
            this.RaiseChanged();
        }

        // 0.3.0: compares this refresh's quest ids with the last one saved for the character. New ids move
        // the auto guess to their story; the first refresh for a character only records the set.
        private void TrackNewQuests(string name, StoryProgressSnapshot snapshot, IReadOnlyList<int> ids)
        {
            bool changed;
            int newCount;
            (int StoryId, string Reason)? move;
            bool pinned;

            lock (this.stateLock)
            {
                var state = this.GetOrCreateStateLocked(name);
                var previous = state.SeenQuestIds;
                newCount = previous is null ? 0 : ids.Count(id => !previous.Contains(id));
                move = StoryProgressCalculator.DetectMove(snapshot, previous, ids);
                pinned = state.PinnedStoryId.HasValue;

                changed = previous is null || previous.Count != ids.Count || newCount > 0;
                state.SeenQuestIds = ids.ToList();

                if (move.HasValue)
                {
                    state.DetectedStoryId = move.Value.StoryId;
                    state.DetectedReason = move.Value.Reason;
                    changed = true;
                }
            }

            if (newCount > 0)
            {
                this.logger.Info(move.HasValue
                    ? $"Story: {newCount} new quest id(s) since the last refresh. {move.Value.Reason}{(pinned ? " The user's pin still wins." : string.Empty)}"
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
                    await this.LoadQuestOrderAsync(forceRefresh, cancellationToken);
                }
            }
            finally
            {
                _ = this.dataLock.Release();
            }

            this.RaiseChanged();

            if (this.data != null && this.demand && !forceRefresh)
            {
                _ = Task.Run(() => this.RequestCharacterProgressAsync());
            }
        }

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

            var path = this.GetCachePath(QuestOrderFileName);
            Dictionary<int, QuestOrder> loaded = null;
            string source = null;

            try
            {
                var fresh = path != null && File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < CacheMaxAge;
                if (fresh && !forceRefresh)
                {
                    loaded = ParseQuestOrder(File.ReadAllText(path));
                    source = "cache";
                }
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, $"Story: {QuestOrderFileName} is unreadable; refetching.");
            }

            if (loaded is null)
            {
                try
                {
                    var stopwatch = Stopwatch.StartNew();
                    var json = await QuestOrderUrl.WithTimeout(QuestOrderTimeoutSeconds).GetStringAsync(cancellationToken);
                    loaded = ParseQuestOrder(json);
                    if (loaded.Count == 0)
                    {
                        // A valid but empty file is a publishing slip, not data: keep the cached copy.
                        loaded = null;
                        throw new InvalidDataException($"{QuestOrderFileName} downloaded with no usable entries.");
                    }

                    source = "download";
                    this.logger.Info($"Story: GET {QuestOrderFileName} -> {loaded.Count} entries in {stopwatch.ElapsedMilliseconds} ms.");
                    if (path != null)
                    {
                        this.WriteText(path, json, QuestOrderFileName);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    this.logger.Warn(ex, "Story: fetching the quest play order failed; using a cached copy if there is one, else quests sort by level.");
                    try
                    {
                        if (path != null && File.Exists(path))
                        {
                            loaded = ParseQuestOrder(File.ReadAllText(path));
                            source = "stale cache";
                        }
                    }
                    catch (Exception readEx)
                    {
                        this.logger.Warn(readEx, $"Story: {QuestOrderFileName} is unreadable too.");
                    }
                }
            }

            if (loaded is null)
            {
                return;
            }

            this.questOrder = loaded;
            var questCount = this.data?.Quests?.Count ?? 0;
            var ordered = this.data?.Quests?.Count(q => loaded.ContainsKey(q.Id)) ?? 0;
            this.logger.Info($"Story: quest play order from {source}: {ordered} of {questCount} quests got a wiki order; the rest sort by level.");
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

        // 0.3.2: which expansions the account owns, once per subtoken. Never throws (bar a cancel on
        // dispose): a failure or a missing permission leaves accountAccess null, so nothing is flagged.
        private async Task CheckAccessAsync()
        {
            if (this.accessChecked)
            {
                return;
            }

            this.accessChecked = true;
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

                this.accountAccess = access;
            }
            catch (OperationCanceledException) when (this.disposeCts.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                this.accountAccess = null;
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
        // per session, drop saved state for names no longer on the account. Failures only log.
        private async Task CheckCharactersAsync(string name)
        {
            var v2 = this.gw2ApiManager.Gw2ApiClient.V2;

            bool checkRoster;
            lock (this.stateLock)
            {
                // Set only after a successful call, so one failure doesn't turn pruning off for the session.
                checkRoster = !this.rosterChecked;
            }

            if (checkRoster)
            {
                try
                {
                    var names = await v2.Characters.IdsAsync(this.disposeCts.Token);
                    if (names?.Count > 0)
                    {
                        // The character being played is never pruned, even if the roster spells it differently.
                        var current = new HashSet<string>(names, StringComparer.Ordinal) { name };
                        if (this.CharacterName != null)
                        {
                            _ = current.Add(this.CharacterName);
                        }

                        List<string> pruned;
                        lock (this.stateLock)
                        {
                            this.rosterChecked = true;
                            pruned = this.characterStates.Keys.Where(k => !current.Contains(k)).ToList();
                            foreach (var key in pruned)
                            {
                                _ = this.characterStates.Remove(key);
                                _ = this.lastLoggedSelection.Remove(key);
                            }
                        }

                        if (pruned.Count > 0)
                        {
                            this.logger.Info($"Story: pruned saved story state for {pruned.Count} character(s) no longer on the account: {string.Join(", ", pruned)}.");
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
                var core = await v2.Characters[name].Core.GetAsync(this.disposeCts.Token);
                var created = core.Created.UtcDateTime;

                DateTime? previous;
                lock (this.stateLock)
                {
                    _ = this.createdChecked.Add(name);
                    var state = this.GetOrCreateStateLocked(name);
                    previous = state.CreatedUtc;
                    if (previous.HasValue && previous.Value != created)
                    {
                        this.characterStates[name] = new StoryCharacterState { CreatedUtc = created };
                        _ = this.lastLoggedSelection.Remove(name);
                    }
                    else
                    {
                        state.CreatedUtc = created;
                    }
                }

                if (previous.HasValue && previous.Value != created)
                {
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
                this.logger.Warn(ex, "Story: GET /v2/characters/{name}/core failed; the creation-date check is skipped this time.");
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
