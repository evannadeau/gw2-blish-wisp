using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace Wisp.Services
{
    public enum SaveFileState
    {
        // Nothing saved yet.
        New,
        Read,

        // The file was damaged, and the save before it was read instead. A copy of the damaged one is kept.
        ReadBackup,

        // Damaged, and so is the save before it, or there is none.
        Damaged,

        // In use by another program, or not ours to read. What's in it is most likely fine, so it must not be written over.
        Unreadable,
    }

    // 1.0.0: one file of the player's data, written so that a full disk or a crash leaves the save before it.
    public sealed class SaveFile<T>
        where T : class
    {
        private readonly string path;
        private readonly Action<Exception, string> warn;
        private readonly TimeSpan wait;

        // The file there now is damaged, so it doesn't belong in the backup's place.
        private bool damaged;

        public SaveFile(string path, Action<Exception, string> warn, TimeSpan? wait = null)
        {
            this.path = path;
            this.warn = warn;
            this.wait = wait ?? TimeSpan.FromMilliseconds(100);
        }

        public string BadPath => this.path + ".bad";

        private string BackupPath => this.path + ".bak";

        private string TempPath => this.path + ".tmp";

        public (SaveFileState State, T Value) Read()
        {
            if (!File.Exists(this.path))
            {
                return this.ReadUnfinished();
            }

            // Left from a write that never finished. Without this it could come back when the player deletes the file to start over.
            TryDelete(this.TempPath);

            var (state, value) = this.ReadOne(this.path);

            if (state != SaveFileState.Damaged)
            {
                return (state, value);
            }

            this.damaged = true;

            try
            {
                File.Copy(this.path, this.BadPath, overwrite: true);
            }
            catch (Exception ex)
            {
                this.warn(ex, $"Couldn't keep a copy of the damaged {Path.GetFileName(this.path)}.");
            }

            if (!File.Exists(this.BackupPath))
            {
                return (SaveFileState.Damaged, null);
            }

            var backup = this.ReadOne(this.BackupPath);
            return backup.State == SaveFileState.Read ? (SaveFileState.ReadBackup, backup.Value) : backup;
        }

        // Without the file but with a whole temporary one, Wisp stopped in the middle of swapping them. Half a one never got that far.
        private (SaveFileState State, T Value) ReadUnfinished()
        {
            if (!File.Exists(this.TempPath))
            {
                return (SaveFileState.New, null);
            }

            var (state, value) = this.ReadOne(this.TempPath);

            if (state == SaveFileState.Damaged)
            {
                return (SaveFileState.New, null);
            }

            if (state == SaveFileState.Read)
            {
                try
                {
                    File.Move(this.TempPath, this.path);
                }
                catch (Exception ex) when (FileSwap.IsInUse(ex))
                {
                    this.warn(ex, $"Couldn't put {Path.GetFileName(this.path)} back in place.");
                }
            }

            return (state, value);
        }

        // Throws when it can't be written; what was there before is then still there.
        public void Write(T value)
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(this.path));

            try
            {
                using (var stream = new FileStream(this.TempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    var bytes = JsonSerializer.SerializeToUtf8Bytes(value);
                    stream.Write(bytes, 0, bytes.Length);

                    // On the disk before it takes the other's place, or a power cut could leave it empty.
                    stream.Flush(flushToDisk: true);
                }

                FileSwap.Into(this.TempPath, this.path, this.damaged ? null : this.BackupPath, this.wait);
                this.damaged = false;
            }
            catch
            {
                // Kept when it's the only sign of a swap that stopped halfway (Read).
                if (File.Exists(this.path))
                {
                    TryDelete(this.TempPath);
                }

                throw;
            }
        }

        private (SaveFileState State, T Value) ReadOne(string from)
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    using (var stream = FileSwap.OpenToRead(from))
                    using (var reader = new StreamReader(stream, Encoding.UTF8))
                    {
                        var value = JsonSerializer.Deserialize<T>(reader.ReadToEnd());
                        return value is null ? (SaveFileState.Damaged, null) : (SaveFileState.Read, value);
                    }
                }
                catch (Exception ex) when (FileSwap.IsInUse(ex))
                {
                    if (attempt == FileSwap.Attempts)
                    {
                        this.warn(ex, $"Couldn't read {Path.GetFileName(from)}.");
                        return (SaveFileState.Unreadable, null);
                    }

                    Thread.Sleep(this.wait);
                }
                catch (Exception ex)
                {
                    this.warn(ex, $"{Path.GetFileName(from)} is damaged.");
                    return (SaveFileState.Damaged, null);
                }
            }
        }

        private static void TryDelete(string file)
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (FileSwap.IsInUse(ex))
            {
            }
        }
    }
}
