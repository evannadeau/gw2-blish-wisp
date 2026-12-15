using Blish_HUD;
using Blish_HUD.Modules.Managers;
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

        // Bump when StoryData's shape changes so an old cache is refetched rather than misread.
        private const int CacheSchemaVersion = 1;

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
            var snapshot = StoryProgressCalculator.Compute(this.data, ids, name, race);

            // A quest id the cache doesn't know means a game release newer than the cache: refetch the
            // public data once this session, then recompute.
            if (snapshot.UnknownQuestIdCount > 0 && !this.dataFetchedThisSession)
            {
                this.logger.Info($"Story: {snapshot.UnknownQuestIdCount} of the character's quest ids are missing from the cached /v2/quests; refetching story data.");
                await this.LoadDataAsync(forceRefresh: true, this.disposeCts.Token);
                snapshot = StoryProgressCalculator.Compute(this.data, ids, name, race);
            }

            // The character may have changed while this was computing; a stale snapshot is dropped.
            if (name != this.CharacterName)
            {
                return;
            }

            this.Snapshot = snapshot;
            this.LogSummary(snapshot, race);
            this.RaiseChanged();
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

            this.logger.Info(
                $"Story: computed for race '{race ?? "unknown"}': {snapshot.QuestIdCount} quest ids, {snapshot.UnknownQuestIdCount} unknown, " +
                $"{stories.Count(s => s.HasProgress)} of {stories.Count} visible stories with progress. " +
                $"Top: {string.Join("; ", top)}. Current guess: {(guess is null ? "none" : $"{guess.Name} (id {guess.Id})")}.");
        }

        private async Task LoadDataAsync(bool forceRefresh, CancellationToken cancellationToken)
        {
            await this.dataLock.WaitAsync(cancellationToken);
            try
            {
                var folder = this.directoriesManager.GetFullDirectoryPath(ModuleConstants.DataDirectoryName);
                _ = Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, CacheFileName);

                var cached = this.data ?? this.ReadCache(path);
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
                        this.dataFetchedThisSession = true;
                        this.WriteCache(path, fetched);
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
                }).ToList(),
            };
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

        private void WriteCache(string path, StoryData value)
        {
            try
            {
                // Temp file then replace, so a crash mid-write can't leave a half-written cache behind.
                var temp = path + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(value));
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                File.Move(temp, path);
                this.logger.Info($"Story: wrote {CacheFileName} ({new FileInfo(path).Length / 1024} KB).");
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, $"Story: couldn't write {CacheFileName}; the data will be refetched next start.");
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
                    this.dataFailed = false;
                    await this.LoadDataAsync(forceRefresh: false, token);
                }
                catch (OperationCanceledException)
                {
                    // Module disabled while waiting.
                }
                catch (Exception ex)
                {
                    this.logger.Warn(ex, "Story: the story data retry failed; not retrying again this session.");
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
                : $"Story: API permission 'characters' (with 'account') not granted ({context}); the Story tab asks the user to tick Characters under Manage Modules > Wisp.");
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
