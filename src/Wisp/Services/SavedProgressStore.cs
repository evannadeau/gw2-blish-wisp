using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wisp.Services
{
    // 0.27.0: wisp/account_progress.json. Shape: {"version":1,"savedUtc":"...","achievements":[{"id":1,"bits":[0],"current":1,"max":5,
    // "done":true}],"resets":{"1":"daily"},"account":"9f3c...","severalAccounts":true}, without what is empty, 0 or false. The account is
    // an AccountKey (1.1.0), which older versions pass over: not its name or id. It can always be fetched again, so a file that
    // can't be used is just ignored, and the next save replaces it. Pure file IO, so the test project links it.
    public sealed class SavedProgressStore
    {
        public const string FileName = "account_progress.json";
        public const int Version = 1;

        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        };

        private readonly Func<string> directory;
        private readonly Action<string> logInfo;
        private readonly Action<string> logWarn;

        // Two answers can come in at once.
        private readonly object sync = new object();
        private bool looked;
        private bool writeFailureLogged;

        // What the file holds; null when there is none that can be used.
        private SavedProgress last;

        public SavedProgressStore(Func<string> directory, Action<string> logInfo, Action<string> logWarn)
        {
            this.directory = directory;
            this.logInfo = logInfo;
            this.logWarn = logWarn;
        }

        // Null, with one log line, when there is nothing to use.
        public SavedProgress Load()
        {
            lock (this.sync)
            {
                this.Look();
                return this.last;
            }
        }

        // resetName: AchievementResets.ResetName. account, severalAccounts: see SavedProgress. False when nothing changed or the write failed.
        public bool Save(DateTime savedUtc, IEnumerable<SavedAchievement> achievements, Func<int, string> resetName, string account = null, bool severalAccounts = false)
        {
            lock (this.sync)
            {
                this.Look();

                var ordered = achievements.OrderBy(a => a.Id).ToList();
                var next = new SavedProgress(savedUtc, ordered, this.KnownResets(ordered, resetName), account, severalAccounts);

                if (!IsNews(this.last, next))
                {
                    return false;
                }

                try
                {
                    var folder = this.directory();
                    _ = Directory.CreateDirectory(folder);
                    var path = Path.Combine(folder, FileName);
                    var temp = path + ".tmp";
                    File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new ProgressFile { Version = Version, SavedUtc = next.SavedUtc, Achievements = next.Achievements.ToList(), Resets = next.Resets.ToDictionary(kv => kv.Key, kv => kv.Value), Account = next.Account, SeveralAccounts = next.SeveralAccounts }, Options));

                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }

                    File.Move(temp, path);
                    this.last = next;
                    return true;
                }
                catch (Exception ex)
                {
                    // Tried again at every answer; said once.
                    if (!this.writeFailureLogged)
                    {
                        this.writeFailureLogged = true;
                        this.logWarn($"Saved progress: couldn't write {FileName} ({ex.Message}).");
                    }

                    return false;
                }
            }
        }

        // Also when nothing differs but a daily or weekly has reset since the last save: done again today looks the same as done
        // yesterday, and only the time of the save tells them apart.
        private static bool IsNews(SavedProgress last, SavedProgress next)
            => last is null
                || last.Account != next.Account
                || last.SeveralAccounts != next.SeveralAccounts
                || JsonSerializer.Serialize(last.Achievements, Options) != JsonSerializer.Serialize(next.Achievements, Options)
                || next.Resets.Count != last.Resets.Count
                || next.Resets.Any(kv => last.Resets[kv.Key] != kv.Value || GameReset.Passed(kv.Value, last.SavedUtc, next.SavedUtc));

        // An achievement's API record isn't fetched in every session, but once a daily, always a daily. So this only grows.
        private IReadOnlyDictionary<int, string> KnownResets(IEnumerable<SavedAchievement> achievements, Func<int, string> resetName)
        {
            var known = new Dictionary<int, string>();

            foreach (var kv in this.last?.Resets ?? known)
            {
                known[kv.Key] = kv.Value;
            }

            foreach (var id in achievements.Select(a => a.Id))
            {
                known[id] = resetName(id) ?? (known.TryGetValue(id, out var before) ? before : null);
            }

            return known.Where(kv => kv.Value != null).OrderBy(kv => kv.Key).ToDictionary(kv => kv.Key, kv => kv.Value);
        }

        private void Look()
        {
            if (this.looked)
            {
                return;
            }

            this.looked = true;

            try
            {
                var path = Path.Combine(this.directory(), FileName);
                if (!File.Exists(path))
                {
                    this.logInfo("Saved progress: none yet; waiting for the game's API.");
                    return;
                }

                var bytes = File.ReadAllBytes(path);

                // On its own first: a newer file can have another shape.
                var version = JsonSerializer.Deserialize<VersionOnly>(bytes, Options)?.Version ?? 0;
                if (version > Version)
                {
                    this.logWarn($"Saved progress: {FileName} is from a newer Wisp (format {version}); ignored.");
                    return;
                }

                var file = JsonSerializer.Deserialize<ProgressFile>(bytes, Options);
                if (version < 1 || file.SavedUtc == default || file.Achievements is null)
                {
                    throw new InvalidDataException("something is missing in it");
                }

                // One per id, as the API's answer is made (AchievementService.DeduplicateAccountAchievements).
                this.last = new SavedProgress(
                    file.SavedUtc.ToUniversalTime(),
                    file.Achievements.Where(a => a != null).GroupBy(a => a.Id).Select(g => g.Last()),
                    file.Resets ?? new Dictionary<int, string>(),
                    file.Account,
                    file.SeveralAccounts);
            }
            catch (Exception ex)
            {
                this.logWarn($"Saved progress: {FileName} can't be read ({ex.Message}); ignored.");
            }
        }

        private sealed class VersionOnly
        {
            public int Version { get; set; }
        }

        private sealed class ProgressFile
        {
            public int Version { get; set; }

            public DateTime SavedUtc { get; set; }

            public List<SavedAchievement> Achievements { get; set; }

            public Dictionary<int, string> Resets { get; set; }

            public string Account { get; set; }

            public bool SeveralAccounts { get; set; }
        }
    }
}
