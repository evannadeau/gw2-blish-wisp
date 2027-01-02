// 0.29.0 (docs/DIAGNOSTICS-DESIGN.md): the diagnostics package's file work, off the main thread. Pure file IO, so the test project
// links it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Wisp.Services
{
    public static class DiagnosticsFiles
    {
        public const string FolderName = "diagnostics";
        public const int Keep = 5;

        // Blish starts a new log file at 1 MB; this is for a Blish that doesn't.
        public const int MaxLogBytes = 8 * 1024 * 1024;

        private const string Prefix = "wisp-diagnostics-";

        // The whole name, so a copy the player renamed isn't one of ours.
        private static readonly Regex OwnName = new Regex(@"^wisp-diagnostics-[0-9]{4}-[0-9]{2}-[0-9]{2}-[0-9]{6}\.txt\z", RegexOptions.CultureInvariant);

        // The files with character names in them.
        public static readonly string[] NameFiles = { "persistanceStorage.json", "character_quests.json", Path.Combine("profiles", "index.json") };

        // Blish has it open and keeps writing, and may move it aside.
        public static string ReadShared(string path, int maxBytes = MaxLogBytes)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                var skipped = stream.Length > maxBytes;
                if (skipped)
                {
                    _ = stream.Seek(-maxBytes, SeekOrigin.End);
                }

                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    var text = reader.ReadToEnd();

                    // From the first whole line on.
                    return skipped ? text.Substring(text.IndexOf('\n') + 1) : text;
                }
            }
        }

        // The files of one session as one text. A file that's gone or locked is skipped; null when none could be read.
        public static string ReadSession(string folder, IEnumerable<string> names)
        {
            StringBuilder all = null;

            foreach (var name in names)
            {
                try
                {
                    var text = ReadShared(Path.Combine(folder, name));
                    all = all ?? new StringBuilder();
                    _ = all.Append(text);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                }
            }

            return all?.ToString();
        }

        // The character names in Wisp's saved data. unreadable gets the files that are there but can't be used; a damaged one still gives
        // the names that are left in it.
        public static List<string> CharacterNames(string dataFolder, ICollection<string> unreadable)
        {
            var names = new List<string>();

            foreach (var file in NameFiles)
            {
                var path = Path.Combine(dataFolder, file);
                string text = null;
                try
                {
                    if (File.Exists(path))
                    {
                        text = ReadShared(path, int.MaxValue);
                        names.AddRange(CharacterNamesIn(text, byName: file == "character_quests.json"));
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is InvalidOperationException)
                {
                    unreadable.Add(file);
                    names.AddRange(NamesInDamaged(text));
                }
            }

            return names;
        }

        // byName: the file itself is a list by character name.
        public static List<string> CharacterNamesIn(string json, bool byName)
        {
            var names = new List<string>();

            using (var document = JsonDocument.Parse(json))
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return names;
                }

                foreach (var property in document.RootElement.EnumerateObject())
                {
                    if (byName)
                    {
                        names.Add(property.Name);
                    }
                    else if (property.Value.ValueKind == JsonValueKind.Object && (Is(property, "Characters") || Is(property, "StoryCharacters")))
                    {
                        names.AddRange(property.Value.EnumerateObject().Select(p => p.Name));
                    }
                    else if (property.Value.ValueKind == JsonValueKind.String && (Is(property, "LiveCharacter") || Is(property, "TurnedOffOn")))
                    {
                        names.Add(property.Value.GetString());
                    }
                }
            }

            return names;
        }

        // Whatever a name can be in one of these files: "Name": { and "LiveCharacter": "Name". A few words that are no names come along.
        private static readonly Regex DamagedName = new Regex(@"""((?:[^""\\\r\n]|\\.){2,200})""\s{0,20}:\s{0,20}\{|""(?:LiveCharacter|TurnedOffOn)""\s{0,20}:\s{0,20}""((?:[^""\\\r\n]|\\.){2,200})""", RegexOptions.CultureInvariant);

        private static readonly string[] NotNames = 
        {
            "Characters", "StoryCharacters", "ManualCompletedAchievements", "SnoozedAchievements", "HuntEnabledNamespaces", "PackItemsRevealed", "RouteParts", "DoneMaps", "UntickedAsDone", "DismissedPins",
        };

        public static List<string> NamesInDamaged(string json)
        {
            var names = new List<string>();

            foreach (Match match in DamagedName.Matches(json ?? string.Empty))
            {
                var written = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
                try
                {
                    // For \u00eb and the like.
                    using (var document = JsonDocument.Parse("\"" + written + "\""))
                    {
                        names.Add(document.RootElement.GetString());
                    }
                }
                catch (JsonException)
                {
                    names.Add(written);
                }
            }

            return names.Where(n => n.Any(char.IsLetter) && !NotNames.Contains(n)).ToList();
        }

        private static bool Is(JsonProperty property, string name) => string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase);

        public static List<DiagnosticsDataFile> List(string dataFolder)
        {
            var root = Path.GetFullPath(dataFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var own = root + FolderName + Path.DirectorySeparatorChar;

            return new DirectoryInfo(root).EnumerateFiles("*", SearchOption.AllDirectories)
                .Where(f => !f.FullName.StartsWith(own, StringComparison.OrdinalIgnoreCase))
                .Select(f => new DiagnosticsDataFile { Name = f.FullName.Substring(root.Length), Bytes = f.Length, ChangedUtc = f.LastWriteTimeUtc })
                .ToList();
        }

        // Returns the new file's path. The oldest ones over Keep go; nothing else in the folder does. write: for the tests.
        public static string Save(string dataFolder, DateTime now, string text, Action<string, string> write = null)
        {
            var folder = Path.Combine(dataFolder, FolderName);
            _ = Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, Prefix + now.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture) + ".txt");

            // Under another name first, so a disk that fills up doesn't leave half a file that looks like a whole one.
            var temp = Path.Combine(folder, "saving.tmp");
            try
            {
                // With the mark at the start that older Notepads need for accents.
                (write ?? ((p, t) => File.WriteAllText(p, t, new UTF8Encoding(true))))(temp, text);
                File.Delete(path);
                File.Move(temp, path);
            }
            catch
            {
                TryDelete(temp);
                throw;
            }

            foreach (var old in Directory.GetFiles(folder, Prefix + "*.txt").Where(f => OwnName.IsMatch(Path.GetFileName(f))).OrderByDescending(f => f, StringComparer.Ordinal).Skip(Keep))
            {
                TryDelete(old);
            }

            return path;
        }

        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Open somewhere; next time.
            }
        }
    }
}
