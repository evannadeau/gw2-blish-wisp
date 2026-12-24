using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using Wisp.Interfaces;
using Wisp.Models.Persistence;

namespace Wisp.Services
{
    // 0.22.0: wisp/profiles/index.json, <profile>.json.gz and <profile>.<character>.json.gz. Compressed, because a profile has
    // some 33,000 categories. Everything is written next to its place and moved into it. Pure file IO, so the test project
    // links it.
    public class PathingProfileStore : IPathingProfileStore
    {
        private const string IndexName = "index.json";
        private const string Extension = ".json.gz";
        private const string Temp = ".tmp";

        private readonly Func<string> directory;
        private readonly Action<string> logWarn;

        public PathingProfileStore(Func<string> directory, Action<string> logWarn)
        {
            this.directory = directory;
            this.logWarn = logWarn ?? (_ => { });
        }

        public StoreRead LoadIndex(out PathingProfileIndex index)
        {
            var status = this.Read(IndexName, ParseIndex, out index);

            if (status == StoreRead.Found || status == StoreRead.Failed)
            {
                return status;
            }

            try
            {
                index = this.Rebuild();
            }
            catch (Exception ex)
            {
                this.logWarn($"Pathing profiles: couldn't look through the saved profiles ({ex.Message}).");
                return StoreRead.Failed;
            }

            if (index is null)
            {
                return StoreRead.Missing;
            }

            this.logWarn($"Pathing profiles: {IndexName} was {(status == StoreRead.Missing ? "missing" : "unreadable")}; put together again from {index.Profiles.Count} saved profile(s).");
            return StoreRead.Unreadable;
        }

        public bool SaveIndex(PathingProfileIndex index) => this.Write(IndexName, () => JsonSerializer.SerializeToUtf8Bytes(index));

        public StoreRead Load(string profile, string character, out PathingChoices choices) => this.Read(FileName(profile, character), ParseChoices, out choices);

        public bool Save(string profile, string character, PathingChoices choices)
            => this.Write(FileName(profile, character), () =>
            {
                var file = new ChoicesFile
                {
                    version = 1,
                    name = choices.Name,
                    on = choices.States.Where(kv => kv.Value).Select(kv => kv.Key).ToList(),
                    off = choices.States.Where(kv => !kv.Value).Select(kv => kv.Key).ToList(),
                    wasOn = choices.Hidden?.WasOn.ToList(),
                    wasOff = choices.Hidden?.WasOff.ToList(),
                };

                using (var memory = new MemoryStream())
                {
                    using (var zip = new GZipStream(memory, CompressionLevel.Fastest))
                    {
                        var json = JsonSerializer.SerializeToUtf8Bytes(file);
                        zip.Write(json, 0, json.Length);
                    }

                    return memory.ToArray();
                }
            });

        public bool Delete(string profile, string character)
        {
            try
            {
                var path = Path.Combine(this.directory(), FileName(profile, character));
                foreach (var file in new[] { path + Temp, path })
                {
                    if (File.Exists(file))
                    {
                        File.Delete(file);
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                this.logWarn($"Pathing profiles: couldn't delete a file ({ex.Message}).");
                return false;
            }
        }

        private static string FileName(string profile, string character) => character is null ? profile + Extension : $"{profile}.{character}{Extension}";

        private StoreRead Read<T>(string name, Func<byte[], T> parse, out T value)
            where T : class
        {
            value = null;
            string path;
            byte[] bytes;

            try
            {
                path = Path.Combine(this.directory(), name);

                // Wisp stopped between taking the old one away and moving the new one in.
                if (!File.Exists(path) && File.Exists(path + Temp))
                {
                    File.Move(path + Temp, path);
                }

                if (!File.Exists(path))
                {
                    return StoreRead.Missing;
                }

                bytes = File.ReadAllBytes(path);
            }
            catch (Exception ex)
            {
                this.logWarn($"Pathing profiles: couldn't read {name} ({ex.Message}).");
                return StoreRead.Failed;
            }

            try
            {
                value = parse(bytes);
                return StoreRead.Found;
            }
            catch (Exception ex)
            {
                try
                {
                    var bak = SnapshotFileGuard.MoveAside(path);
                    this.logWarn($"Pathing profiles: {name} is unreadable ({ex.Message}); kept as {Path.GetFileName(bak)}.");
                    return StoreRead.Unreadable;
                }
                catch (Exception moveEx)
                {
                    this.logWarn($"Pathing profiles: {name} is unreadable and couldn't be moved aside ({moveEx.Message}).");
                    return StoreRead.Failed;
                }
            }
        }

        private bool Write(string name, Func<byte[]> content)
        {
            try
            {
                var folder = this.directory();
                _ = Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, name);
                File.WriteAllBytes(path + Temp, content());

                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                File.Move(path + Temp, path);
                return true;
            }
            catch (Exception ex)
            {
                this.logWarn($"Pathing profiles: couldn't write {name} ({ex.Message}).");
                return false;
            }
        }

        private static PathingProfileIndex ParseIndex(byte[] bytes)
        {
            var index = JsonSerializer.Deserialize<PathingProfileIndex>(bytes);
            index.Profiles = index.Profiles.Where(p => !string.IsNullOrEmpty(p?.Id) && !string.IsNullOrEmpty(p.Name)).ToList();
            index.Characters = (index.Characters ?? new Dictionary<string, PathingProfileCharacter>()).Where(kv => !string.IsNullOrEmpty(kv.Value?.Id)).ToDictionary(kv => kv.Key, kv => kv.Value);
            return index.Find(index.Live) is null ? throw new InvalidDataException("the profile that was on isn't in it") : index;
        }

        private static PathingChoices ParseChoices(byte[] bytes)
        {
            using (var zip = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress))
            using (var json = new MemoryStream())
            {
                zip.CopyTo(json);
                var file = JsonSerializer.Deserialize<ChoicesFile>(json.ToArray());
                var choices = new PathingChoices { Name = file.name };

                foreach (var ns in file.on)
                {
                    choices.States[ns] = true;
                }

                foreach (var ns in file.off)
                {
                    choices.States[ns] = false;
                }

                if (file.wasOn != null || file.wasOff != null)
                {
                    choices.Hidden = new PathingSnapshot();
                    choices.Hidden.WasOn.UnionWith(file.wasOn ?? new List<string>());
                    choices.Hidden.WasOff.UnionWith(file.wasOff ?? new List<string>());
                }

                return choices;
            }
        }

        // Null when there are no profiles. Which one was on isn't known, so what's on now becomes a new one.
        private PathingProfileIndex Rebuild()
        {
            var folder = this.directory();
            if (!Directory.Exists(folder))
            {
                return null;
            }

            var index = new PathingProfileIndex();

            foreach (var path in Directory.GetFiles(folder, "*" + Extension).OrderBy(p => p, StringComparer.Ordinal))
            {
                var parts = Path.GetFileName(path).Substring(0, Path.GetFileName(path).Length - Extension.Length).Split('.');

                if (parts.Length > 2 || this.Load(parts[0], parts.Length == 2 ? parts[1] : null, out var choices) != StoreRead.Found)
                {
                    continue;
                }

                if (parts.Length == 1)
                {
                    index.Profiles.Add(new PathingProfileEntry { Id = parts[0], Name = PathingChoices.UniqueName(choices.Name, index.Profiles.Select(p => p.Name)) });
                }
                else if (!string.IsNullOrWhiteSpace(choices.Name))
                {
                    index.Characters[choices.Name] = new PathingProfileCharacter { Id = parts[1] };
                }
            }

            if (index.Profiles.Count == 0)
            {
                return null;
            }

            index.Live = PathingProfileIndex.NewId();
            index.Profiles.Add(new PathingProfileEntry { Id = index.Live, Name = PathingChoices.UniqueName("On now", index.Profiles.Select(p => p.Name)) });
            return index;
        }

        // Lower-case names are the file's shape.
#pragma warning disable IDE1006
        private sealed class ChoicesFile
        {
            public int version { get; set; }

            public string name { get; set; }

            public List<string> on { get; set; }

            public List<string> off { get; set; }

            public List<string> wasOn { get; set; }

            public List<string> wasOff { get; set; }
        }
#pragma warning restore IDE1006
    }
}
