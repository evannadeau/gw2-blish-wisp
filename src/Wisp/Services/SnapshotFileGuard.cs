using System.IO;

namespace Wisp.Services
{
    // 0.13.1 (#103 review note): a pathing_snapshot.json that can't be read is moved to pathing_snapshot.json.bak, so
    // the next hide writes a fresh file instead of overwriting the only copy. Pure file IO, so the test project links it.
    public static class SnapshotFileGuard
    {
        // Returns the .bak path, or null when there was no file. Throws if the move fails; the caller then refuses to save.
        public static string MoveAside(string path)
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var bak = path + ".bak";
            if (File.Exists(bak))
            {
                File.Delete(bak);
            }

            File.Move(path, bak);
            return bak;
        }
    }
}
