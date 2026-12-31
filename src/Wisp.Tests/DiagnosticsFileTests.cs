using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Wisp.Models.Persistence;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // Every name here is made up.
    public sealed class DiagnosticsFileTests : IDisposable
    {
        private readonly string folder = Path.Combine(Path.GetTempPath(), "wisp-diagnostics-" + Guid.NewGuid().ToString("N"));

        public DiagnosticsFileTests() => Directory.CreateDirectory(this.folder);

        public void Dispose() => Directory.Delete(this.folder, true);

        [Fact]
        public void ReadsALogWhileItIsWritten()
        {
            var path = Path.Combine(this.folder, "a.log");
            using (var writer = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read | FileShare.Delete))
            {
                writer.Write(Encoding.UTF8.GetBytes("one\nZoë\n"), 0, 9);
                writer.Flush();
                Assert.Equal("one\nZoë\n", DiagnosticsFiles.ReadShared(path));
                writer.WriteByte((byte)'x');
                writer.Flush();
                Assert.Equal("Zoë\nx", DiagnosticsFiles.ReadShared(path, 8));
            }

            Assert.Equal("one\nZoë\nx", DiagnosticsFiles.ReadSession(this.folder, new[] { "gone.log", "a.log" }));
            Assert.Null(DiagnosticsFiles.ReadSession(this.folder, new[] { "gone.log" }));
        }

        [Fact]
        public void FindsTheCharactersInEverySavedFile()
        {
            var storage = new Storage { LiveCharacter = "Aa One" };
            storage.StoryCharacters["Bb Two"] = new StoryCharacterState();
            storage.Characters["Zoë Three"] = new CharacterList();
            var index = new PathingProfileIndex { LiveCharacter = "Dd Four" };
            index.Characters["Ee Five"] = new PathingProfileCharacter { Id = "x" };
            Directory.CreateDirectory(Path.Combine(this.folder, "profiles"));
            File.WriteAllText(Path.Combine(this.folder, "persistanceStorage.json"), JsonSerializer.Serialize(storage));
            File.WriteAllText(Path.Combine(this.folder, "profiles", "index.json"), JsonSerializer.Serialize(index));
            File.WriteAllText(Path.Combine(this.folder, "character_quests.json"), "{\"Ff Six\":{\"Ids\":[1]}}");

            var unreadable = new List<string>();
            Assert.Equal(new[] { "Aa One", "Bb Two", "Dd Four", "Ee Five", "Ff Six", "Zoë Three" }, DiagnosticsFiles.CharacterNames(this.folder, unreadable).OrderBy(n => n, StringComparer.Ordinal));
            Assert.Empty(unreadable);

            File.WriteAllText(Path.Combine(this.folder, "character_quests.json"), "{\"Ff Six\":");
            Assert.Equal(5, DiagnosticsFiles.CharacterNames(this.folder, unreadable).Count);
            Assert.Equal(new[] { "character_quests.json" }, unreadable);
        }

        [Fact]
        public void ADamagedFileStillGivesItsNames()
        {
            var storage = new Storage { LiveCharacter = "Aa One", TurnedOffOn = "Zoë Two" };
            storage.StoryCharacters["Bb \"Three\""] = new StoryCharacterState();
            storage.Characters["Cc Four"] = new CharacterList();
            storage.ManualCompletedAchievements[12] = new List<int> { 1 };
            var json = JsonSerializer.Serialize(storage);
            File.WriteAllText(Path.Combine(this.folder, "persistanceStorage.json"), json.Substring(0, json.Length - 1));
            File.WriteAllText(Path.Combine(this.folder, "character_quests.json"), "{\"Dd Five\":{\"Ids\":[1]},\"Ee");

            var unreadable = new List<string>();
            var names = DiagnosticsFiles.CharacterNames(this.folder, unreadable);
            Assert.Equal(2, unreadable.Count);
            Assert.Equal(new[] { "Aa One", "Bb \"Three\"", "Cc Four", "Dd Five", "Zoë Two" }, names.OrderBy(n => n, StringComparer.Ordinal));
        }

        // A new text in Wisp's saved data is a character's name until it's listed here as something else.
        [Fact]
        public void EveryTextInTheSavedDataIsKnownToBeANameOrNot()
        {
            var noNames = new[] { "NotesSeen", "Live", "NewCharacters" };

            foreach (var type in new[] { typeof(Storage), typeof(PathingProfileIndex) })
            {
                foreach (var property in type.GetProperties().Where(p => p.CanWrite && !noNames.Contains(p.Name)))
                {
                    var json = property.PropertyType == typeof(string) ? $"{{\"{property.Name}\":\"Tarn Ashfall\"}}"
                        : property.PropertyType.Name == "Dictionary`2" && property.PropertyType.GetGenericArguments()[0] == typeof(string) ? $"{{\"{property.Name}\":{{\"Tarn Ashfall\":{{}}}}}}"
                        : null;

                    if (json != null)
                    {
                        Assert.True(DiagnosticsFiles.CharacterNamesIn(json, byName: false).Contains("Tarn Ashfall"), $"{type.Name}.{property.Name}");
                    }
                }
            }
        }

        [Fact]
        public void KeepsTheNewestAndNothingOfThePlayersGoes()
        {
            var own = Path.Combine(this.folder, DiagnosticsFiles.FolderName);
            Directory.CreateDirectory(own);
            File.WriteAllText(Path.Combine(own, "notes.txt"), "x");
            File.WriteAllText(Path.Combine(this.folder, "data.json"), "x");

            var paths = Enumerable.Range(0, 7).Select(i => DiagnosticsFiles.Save(this.folder, new DateTime(2026, 1, 1, 10, 0, i), "Zoë")).ToList();
            Assert.Equal(paths.Skip(2).Concat(new[] { Path.Combine(own, "notes.txt") }).OrderBy(p => p), Directory.GetFiles(own).OrderBy(p => p));
            Assert.EndsWith("wisp-diagnostics-2026-01-01-100006.txt", paths[6]);
            Assert.Equal(0xEF, File.ReadAllBytes(paths[6])[0]);
            Assert.Equal(new[] { "data.json" }, DiagnosticsFiles.List(this.folder).Select(f => f.Name));
        }

        [Fact]
        public void ACopyThePlayerRenamedStays()
        {
            var own = Path.Combine(this.folder, DiagnosticsFiles.FolderName);
            Directory.CreateDirectory(own);
            var copies = new[] { "wisp-diagnostics-2025-01-01-100000 - Copy.txt", "wisp-diagnostics-mine.txt", "wisp-diagnostics-2025-01-01-100000.txt.txt" };
            foreach (var copy in copies)
            {
                File.WriteAllText(Path.Combine(own, copy), "x");
            }

            File.WriteAllText(Path.Combine(own, "wisp-diagnostics-2025-01-01-100000.txt"), "x");
            foreach (var second in Enumerable.Range(0, DiagnosticsFiles.Keep))
            {
                _ = DiagnosticsFiles.Save(this.folder, new DateTime(2026, 1, 1, 10, 0, second), "x");
            }

            Assert.All(copies, c => Assert.True(File.Exists(Path.Combine(own, c)), c));
            Assert.False(File.Exists(Path.Combine(own, "wisp-diagnostics-2025-01-01-100000.txt")));
            Assert.Equal(copies.Length + DiagnosticsFiles.Keep, Directory.GetFiles(own).Length);
        }

        [Fact]
        public void AFullDiskLeavesNothingBehindAndTheOldFilesStay()
        {
            var old = Enumerable.Range(0, DiagnosticsFiles.Keep).Select(i => DiagnosticsFiles.Save(this.folder, new DateTime(2026, 1, 1, 10, 0, i), "x")).ToList();

            Assert.Throws<IOException>(() => DiagnosticsFiles.Save(this.folder, new DateTime(2026, 1, 2), "whole", (path, text) =>
            {
                File.WriteAllText(path, "wh");
                throw new IOException("There is not enough space on the disk.");
            }));

            Assert.Equal(old, Directory.GetFiles(Path.Combine(this.folder, DiagnosticsFiles.FolderName)).OrderBy(p => p, StringComparer.Ordinal));
        }

        [Fact]
        public void SavingTwiceInOneSecondKeepsTheLast()
        {
            _ = DiagnosticsFiles.Save(this.folder, new DateTime(2026, 1, 1), "one");
            Assert.Equal("two", File.ReadAllText(DiagnosticsFiles.Save(this.folder, new DateTime(2026, 1, 1), "two")));
        }

        [Fact]
        public void TheTextHasEverySectionInOrder()
        {
            var info = new DiagnosticsInfo { NowUtc = new DateTime(2026, 1, 2), CurrentLog = new LogText(new[] { "log line\n" }) };
            info.Versions.Add(("Wisp", "1.2.3"));
            info.Settings.Add(new DiagnosticsSetting { Key = "A", Name = "Aa", Value = "1", Default = "2" });
            info.Settings.Add(new DiagnosticsSetting { Key = "B", Value = "1", Default = "1" });
            info.Settings.Add(new DiagnosticsSetting { Key = "C", Value = "1" });
            info.Files.Add(new DiagnosticsDataFile { Name = "Tarn Ashfall.bak", Bytes = 2048, ChangedUtc = new DateTime(2026, 1, 1) });
            var text = DiagnosticsText.Build(info, new DiagnosticsRedactor(new[] { "Tarn Ashfall" }));

            Assert.StartsWith("A problem report from Wisp's Support tab.", text);
            Assert.DoesNotContain("\n", text.Replace("\r\n", string.Empty));
            var lines = text.Split(new[] { "\r\n" }, StringSplitOptions.None);
            Assert.Equal(
                new[] { "Report", "Versions and screen", "Related modules", "API key", "Settings that differ from the default", "All settings", "Saved data, counted", "Wisp's data files", "Log, this session (Wisp's lines, and all warnings and errors)", "Log, the session before" }.Select(h => $"== {h} =="),
                lines.Where(l => l.StartsWith("==", StringComparison.Ordinal)));
            Assert.Contains("== Settings that differ from the default ==\r\nAa [A]: 1 (default 2)\r\n\r\n== All settings ==\r\nAa [A]: 1\r\nB: 1\r\nC: 1\r\n", text);
            Assert.Contains("Character 1.bak: 2 KB, changed 1 day ago", text);
            Assert.Contains("log line\r\n", text);
            Assert.EndsWith("(none)\r\n", text);
        }

        [Fact]
        public void SizesAgesAndWindows()
        {
            Assert.Equal("5 bytes", DiagnosticsText.Size(5));
            Assert.Equal("1.5 MB", DiagnosticsText.Size(1536 * 1024));
            Assert.Equal("just now", DiagnosticsText.Age(TimeSpan.FromSeconds(-5)));
            Assert.Equal("2 hours ago", DiagnosticsText.Age(TimeSpan.FromHours(2.9)));
            Assert.Equal("Windows 11 Home 24H2 (build 26100.5)", DiagnosticsText.Windows("Windows 10 Home", "24H2", 26100, 5));
            Assert.Equal("Windows 10 Home (build 19045.5)", DiagnosticsText.Windows("Windows 10 Home", null, 19045, 5));
        }
    }
}
