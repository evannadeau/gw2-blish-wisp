using System;
using System.Collections.Generic;
using Wisp.Interfaces;
using Wisp.Models.Persistence;
using Wisp.Services;

namespace Wisp.Tests.Fakes
{
    // wisp/pathing_snapshot.json in memory. Load hands out a copy, like reading the file.
    public class FakeSnapshotStore : IPathingSnapshotStore
    {
        public PathingSnapshot Stored { get; set; }

        public bool FailSave { get; set; }

        public int Saves { get; private set; }

        public int Deletes { get; private set; }

        // Runs inside Save, before it returns: lets a test look at Pathing at the moment the snapshot is written.
        public Action OnSave { get; set; }

        public PathingSnapshot Load() => this.Stored?.Clone();

        public bool Save(PathingSnapshot snapshot)
        {
            this.OnSave?.Invoke();

            if (this.FailSave)
            {
                return false;
            }

            this.Saves++;
            this.Stored = snapshot.Clone();
            return true;
        }

        public bool FailDelete { get; set; }

        public bool Delete()
        {
            if (this.FailDelete)
            {
                return false;
            }

            this.Deletes++;
            this.Stored = null;
            return true;
        }
    }

    // wisp/profiles/ in memory. Hands out and keeps copies, like files.
    public class FakeProfileStore : IPathingProfileStore
    {
        public PathingProfileIndex Index { get; set; }

        public Dictionary<string, PathingChoices> Files { get; } = new Dictionary<string, PathingChoices>();

        public HashSet<string> Unreadable { get; } = new HashSet<string>();

        public bool FailIndexSave { get; set; }

        public bool FailSave { get; set; }

        public bool FailDelete { get; set; }

        public bool FailLoad { get; set; }

        public bool FailIndexLoad { get; set; }

        public Action OnIndexSave { get; set; }

        public int Writes { get; private set; }

        public static string Key(string profile, string character) => character is null ? profile : $"{profile}.{character}";

        public StoreRead LoadIndex(out PathingProfileIndex index)
        {
            index = this.FailIndexLoad ? null : this.Index?.Clone();
            return this.FailIndexLoad ? StoreRead.Failed : index is null ? StoreRead.Missing : StoreRead.Found;
        }

        public bool SaveIndex(PathingProfileIndex index)
        {
            if (this.FailIndexSave)
            {
                return false;
            }

            this.OnIndexSave?.Invoke();
            this.Writes++;
            this.Index = index.Clone();
            return true;
        }

        public StoreRead Load(string profile, string character, out PathingChoices choices)
        {
            choices = null;
            var key = Key(profile, character);

            if (this.FailLoad)
            {
                return StoreRead.Failed;
            }

            if (this.Unreadable.Remove(key))
            {
                _ = this.Files.Remove(key);
                return StoreRead.Unreadable;
            }

            if (!this.Files.TryGetValue(key, out var file))
            {
                return StoreRead.Missing;
            }

            choices = file.Clone();
            return StoreRead.Found;
        }

        public bool Save(string profile, string character, PathingChoices choices)
        {
            if (this.FailSave)
            {
                return false;
            }

            this.Writes++;
            this.Files[Key(profile, character)] = choices.Clone();
            return true;
        }

        public bool Delete(string profile, string character)
        {
            if (this.FailDelete)
            {
                return false;
            }

            _ = this.Files.Remove(Key(profile, character));
            return true;
        }
    }
}
