using Blish_HUD;
using Blish_HUD.Modules.Managers;
using Flurl.Http;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.Services
{
    // 0.13.0 (docs/NO-SPOILERS-DESIGN.md): the achievement ids in the API's Story Journal group, for Hide story items.
    // Published by the wisp-data repo as story_journal_achievements.json (a JSON array of ids) and cached under the data
    // folder for a week. Fetched the first time the button is pressed. If it can't be had (no network, file not
    // published yet), Get returns null and Hide story items falls back to story folders only, and says so.
    public class StoryJournalSource
    {
        private const string Url = "https://raw.githubusercontent.com/evannadeau/gw2-blish-wisp-data/main/data/story_journal_achievements.json";
        private const string FileName = "story_journal_achievements.json";
        private const int TimeoutSeconds = 10;
        private static readonly TimeSpan CacheMaxAge = TimeSpan.FromDays(7);

        private readonly DirectoriesManager directoriesManager;
        private readonly Logger logger;
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        private HashSet<int> loaded;

        public StoryJournalSource(DirectoriesManager directoriesManager, Logger logger)
        {
            this.directoriesManager = directoriesManager;
            this.logger = logger;
        }

        public async Task<ICollection<int>> GetAsync()
        {
            await this.gate.WaitAsync().ConfigureAwait(false);

            try
            {
                if (this.loaded != null)
                {
                    return this.loaded;
                }

                var path = Path.Combine(this.directoriesManager.GetFullDirectoryPath(ModuleConstants.DataDirectoryName), FileName);

                if (File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < CacheMaxAge)
                {
                    this.loaded = TryParse(this.ReadOrNull(path));
                    if (this.loaded != null)
                    {
                        return this.loaded;
                    }
                }

                try
                {
                    var json = await Url.WithTimeout(TimeoutSeconds).GetStringAsync().ConfigureAwait(false);
                    var ids = TryParse(json);
                    if (ids != null)
                    {
                        File.WriteAllText(path, json);
                        this.logger.Info($"Pathing hide: GET {FileName} -> {ids.Count} Story Journal achievements.");
                        this.loaded = ids;
                        return ids;
                    }

                    this.logger.Warn($"Pathing hide: {FileName} downloaded with no ids.");
                }
                catch (Exception ex)
                {
                    this.logger.Warn(ex, $"Pathing hide: fetching {FileName} failed; using a cached copy if there is one, else story folders only.");
                }

                // A stale copy beats none. Not cached in memory, so the next press tries the download again.
                return TryParse(this.ReadOrNull(path));
            }
            finally
            {
                _ = this.gate.Release();
            }
        }

        private string ReadOrNull(string path)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllText(path) : null;
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, $"Pathing hide: {FileName} is unreadable.");
                return null;
            }
        }

        // A JSON array of ids; null when it isn't one or holds none.
        private static HashSet<int> TryParse(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            try
            {
                var ids = new HashSet<int>();
                using (var document = JsonDocument.Parse(json))
                {
                    if (document.RootElement.ValueKind != JsonValueKind.Array)
                    {
                        return null;
                    }

                    foreach (var element in document.RootElement.EnumerateArray())
                    {
                        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt32(out var id))
                        {
                            _ = ids.Add(id);
                        }
                    }
                }

                return ids.Count > 0 ? ids : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }
}
