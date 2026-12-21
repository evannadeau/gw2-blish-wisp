using Wisp.Services;

namespace Wisp.Interfaces
{
    // 0.13.0: wisp/pathing_snapshot.json. Never throws.
    public interface IPathingSnapshotStore
    {
        // Null when there is no file or it can't be read (logged).
        PathingSnapshot Load();

        // False when the file couldn't be written; the caller then hides nothing.
        bool Save(PathingSnapshot snapshot);

        bool Delete();
    }
}
