using System;
using Wisp.Interfaces;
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

        public bool Delete()
        {
            this.Deletes++;
            this.Stored = null;
            return true;
        }
    }
}
