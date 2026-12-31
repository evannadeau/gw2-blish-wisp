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

    public enum UsageLock
    {
        Held,

        // Another copy of Wisp has it.
        Busy,
        Failed,
    }

    public sealed class UsageFiles
    {
        public const string ChoiceName = "usage_stats.json";
        public const string CountsName = "usage_counts.json";

        // Empty, and only there while Wisp runs.
        public const string LockName = "usage_stats.lock";

        // Empty: a yes in the file no longer holds. Only there when the no itself couldn't be written.
        public const string OffName = "usage_stats.off";

        private readonly Func<string> directory;
        private readonly Action<string> logWarn;

        // Much is tried again every minute. Each line is logged once a session.
        private readonly HashSet<string> logged = new HashSet<string>();
        private FileStream held;

        public UsageFiles(Func<string> directory, Action<string> logWarn)
        {
            this.directory = directory;
            this.logWarn = logWarn;
        }

        private void Warn(string line)
        {
            if (this.logged.Add(line))
            {
                this.logWarn(line);
            }
        }

        // One copy of Wisp at a time: Blish can run twice, for two games. The system lets go of the file when its program ends, also after a
        // crash, so what's left of it blocks nobody.
        public UsageLock Take()
        {
            if (this.held != null)
            {
                return UsageLock.Held;
            }

            try
            {
                _ = Directory.CreateDirectory(this.directory());
                this.held = new FileStream(this.PathOf(LockName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
                return UsageLock.Held;
            }
            catch (IOException ex) when (IsInUse(ex))
            {
                return UsageLock.Busy;
            }
            catch (Exception ex)
            {
                this.Warn($"Usage stats: {LockName} can't be opened ({ex.GetType().Name}). Nothing is counted or sent.");
                return UsageLock.Failed;
            }
        }

        public void Release()
        {
            try
            {
                this.held?.Dispose();
            }
            catch (Exception ex)
            {
                this.Warn($"Usage stats: couldn't close {LockName} ({ex.GetType().Name}).");
            }

            this.held = null;
        }

        // Windows' two codes for it, and the ones of Linux and macOS, where the tests run.
        private static bool IsInUse(IOException ex)
        {
            var code = ex.HResult & 0xFFFF;
            return code == 32 || code == 33 || code == 11 || code == 35;
        }

        // A damaged file is no answer, never a yes. Null when there's a file that can't be opened now: then nobody knows, and asking again
        // would write over it.
        public UsageChoice LoadChoice()
        {
            try
            {
                var choice = this.Read<UsageChoice>(ChoiceName) ?? new UsageChoice();
                return this.WithOff(IsSound(choice) ? choice : this.Damaged());
            }
            catch (JsonException)
            {
                return this.WithOff(this.Damaged());
            }
            catch (Exception ex)
            {
                this.Warn($"Usage stats: {ChoiceName} can't be opened ({ex.GetType().Name}). Nothing is counted or sent.");
                return null;
            }
        }

        private UsageChoice Damaged()
        {
            this.Warn($"Usage stats: {ChoiceName} is damaged, which counts as no answer.");
            return new UsageChoice();
        }

        private UsageChoice WithOff(UsageChoice choice)
        {
            if (File.Exists(this.PathOf(OffName)))
            {
                choice.Answer = UsageChoice.No;
            }

            return choice;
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
                this.Warn($"Usage stats: {CountsName} can't be read ({ex.GetType().Name}); counting starts again.");
                return new UsageCounts();
            }
        }

        // False when it couldn't be written. Then the old file is still there.
        public bool Save(UsageChoice choice)
        {
            // After it: until the new answer is there, a no still holds.
            return this.Write(ChoiceName, choice) && (this.Delete(OffName) || choice.Answer != UsageChoice.Yes);
        }

        // For a no that couldn't be saved: the file may be in use by another program while the folder can still be written.
        public bool MarkOff()
        {
            try
            {
                File.WriteAllBytes(this.PathOf(OffName), new byte[0]);
                return true;
            }
            catch (Exception ex)
            {
                this.Warn($"Usage stats: couldn't write {OffName} ({ex.GetType().Name}).");
                return false;
            }
        }

        public bool Save(UsageCounts counts) => this.Write(CountsName, counts);

        public bool DeleteCounts() => this.Delete(CountsName) & this.Delete(CountsName + ".tmp");

        private bool Delete(string name)
        {
            try
            {
                File.Delete(this.PathOf(name));
                return true;
            }
            catch (DirectoryNotFoundException)
            {
                return true;
            }
            catch (Exception ex)
            {
                this.Warn($"Usage stats: couldn't delete {name} ({ex.GetType().Name}).");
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
                this.Warn($"Usage stats: couldn't write {name} ({ex.GetType().Name}).");
                return false;
            }
        }
    }
}
