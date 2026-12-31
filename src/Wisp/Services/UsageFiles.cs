// 0.31.0 (docs/USAGE-STATS.md): the two files of the usage stats, in Wisp's data folder. The answer, the random id and the number of the last
// report are apart from the counts: they have to outlive them. Pure file IO, so the tests compile it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Wisp.Services
{
    // usage_stats.json
    public sealed class UsageChoice
    {
        public const string Yes = "yes";
        public const string No = "no";

        // Null: not asked yet, or no answer.
        public string Answer { get; set; }

        // The list of fields (UsageReport.CurrentFormat) the answer was about.
        public int Format { get; set; }

        // Made at the first yes, and kept until everything under it is deleted.
        public string Id { get; set; }

        // The last number given to a report under this id. If it started again, the server would take the next ones for copies.
        public int LastReport { get; set; }

        // The version of Wisp the server doesn't take reports from any more.
        public string GoneFor { get; set; }

        public UsageChoice Clone() => (UsageChoice)this.MemberwiseClone();
    }

    // usage_counts.json: only there while the player shares.
    public sealed class UsageCounts
    {
        public UsageHour Hour { get; set; }

        public List<UsageReport> Waiting { get; set; } = new List<UsageReport>();

        public UsageReport LastSent { get; set; }

        // No sending before this.
        public DateTime NextSendUtc { get; set; }
    }

    public sealed class UsageFiles
    {
        public const string ChoiceName = "usage_stats.json";
        public const string CountsName = "usage_counts.json";

        private readonly Func<string> directory;
        private readonly Action<string> logWarn;

        public UsageFiles(Func<string> directory, Action<string> logWarn)
        {
            this.directory = directory;
            this.logWarn = logWarn;
        }

        // A damaged file is no answer, never a yes. Null when there's a file that can't be opened now: then nobody knows, and asking again
        // would write over it.
        public UsageChoice LoadChoice()
        {
            try
            {
                var choice = this.Read<UsageChoice>(ChoiceName);
                if (choice is null)
                {
                    return new UsageChoice();
                }

                if (IsSound(choice))
                {
                    return choice;
                }

                this.logWarn($"Usage stats: {ChoiceName} is damaged, which counts as no answer.");
                return new UsageChoice();
            }
            catch (JsonException)
            {
                this.logWarn($"Usage stats: {ChoiceName} is damaged, which counts as no answer.");
                return new UsageChoice();
            }
            catch (Exception ex)
            {
                this.logWarn($"Usage stats: {ChoiceName} can't be opened ({ex.GetType().Name}). Nothing is counted or sent.");
                return null;
            }
        }

        public UsageCounts LoadCounts()
        {
            try
            {
                var counts = this.Read<UsageCounts>(CountsName) ?? new UsageCounts();
                counts.Waiting = counts.Waiting ?? new List<UsageReport>();
                return counts;
            }
            catch (Exception ex)
            {
                this.logWarn($"Usage stats: {CountsName} can't be read ({ex.GetType().Name}); counting starts again.");
                return new UsageCounts();
            }
        }

        // False when it couldn't be written. Then the old file is still there.
        public bool Save(UsageChoice choice) => this.Write(ChoiceName, choice);

        public bool Save(UsageCounts counts) => this.Write(CountsName, counts);

        public bool DeleteCounts()
        {
            try
            {
                File.Delete(this.PathOf(CountsName));
                File.Delete(this.PathOf(CountsName) + ".tmp");
                return true;
            }
            catch (DirectoryNotFoundException)
            {
                return true;
            }
            catch (Exception ex)
            {
                this.logWarn($"Usage stats: couldn't delete {CountsName} ({ex.GetType().Name}).");
                return false;
            }
        }

        private static bool IsSound(UsageChoice choice)
            => (choice.Answer is null || choice.Answer == UsageChoice.Yes || choice.Answer == UsageChoice.No)
                && (choice.Id is null ? choice.Answer != UsageChoice.Yes : UsageReport.IsId(choice.Id))
                && choice.LastReport >= 0;

        private string PathOf(string name) => Path.Combine(this.directory(), name);

        private T Read<T>(string name)
            where T : class
        {
            var path = this.PathOf(name);
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllBytes(path)) ?? throw new JsonException() : null;
        }

        private bool Write<T>(string name, T value)
        {
            try
            {
                _ = Directory.CreateDirectory(this.directory());
                var path = this.PathOf(name);
                var temp = path + ".tmp";

                // Under another name first, so there's never half a file.
                File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(value));

                if (File.Exists(path))
                {
                    File.Replace(temp, path, null);
                }
                else
                {
                    File.Move(temp, path);
                }

                return true;
            }
            catch (Exception ex)
            {
                this.logWarn($"Usage stats: couldn't write {name} ({ex.GetType().Name}).");
                return false;
            }
        }
    }
}
