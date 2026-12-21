using Blish_HUD;
using Blish_HUD.Modules.Managers;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Wisp.Interfaces;

namespace Wisp.Services
{
    // 0.13.0 (docs/NO-SPOILERS-DESIGN.md): wisp/pathing_snapshot.json, next to persistanceStorage.json and not in
    // Storage, because it can hold 30,000 namespaces. Shape: {"version":1,"wasOn":[...],"wasOff":[...]}. Written to a
    // temp file and moved into place, so a crash mid-write can't leave half a snapshot.
    public class PathingSnapshotStore : IPathingSnapshotStore
    {
        private const string FileName = "pathing_snapshot.json";

        private readonly DirectoriesManager directoriesManager;
        private readonly Logger logger;

        public PathingSnapshotStore(DirectoriesManager directoriesManager, Logger logger)
        {
            this.directoriesManager = directoriesManager;
            this.logger = logger;
        }

        private string FilePath => Path.Combine(this.directoriesManager.GetFullDirectoryPath(ModuleConstants.DataDirectoryName), FileName);

        public PathingSnapshot Load()
        {
            try
            {
                var path = this.FilePath;
                if (!File.Exists(path))
                {
                    return null;
                }

                var file = JsonSerializer.Deserialize<SnapshotFile>(File.ReadAllText(path));
                var snapshot = new PathingSnapshot();
                snapshot.WasOn.UnionWith(file?.wasOn ?? new List<string>());
                snapshot.WasOff.UnionWith(file?.wasOff ?? new List<string>());
                this.logger.Info($"Pathing hide: snapshot loaded ({snapshot.WasOn.Count} on, {snapshot.WasOff.Count} off).");
                return snapshot;
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, $"Pathing hide: {FileName} is unreadable; Restore has nothing to go on.");
                return null;
            }
        }

        public bool Save(PathingSnapshot snapshot)
        {
            try
            {
                var path = this.FilePath;
                var temp = path + ".tmp";
                var file = new SnapshotFile { version = 1, wasOn = new List<string>(snapshot.WasOn), wasOff = new List<string>(snapshot.WasOff) };
                File.WriteAllText(temp, JsonSerializer.Serialize(file));

                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                File.Move(temp, path);
                return true;
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, $"Pathing hide: couldn't write {FileName}.");
                return false;
            }
        }

        public bool Delete()
        {
            try
            {
                var path = this.FilePath;
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                return true;
            }
            catch (Exception ex)
            {
                this.logger.Warn(ex, $"Pathing hide: couldn't delete {FileName}.");
                return false;
            }
        }

        // Lower-case names are the file's shape.
#pragma warning disable IDE1006
        private sealed class SnapshotFile
        {
            public int version { get; set; }

            public List<string> wasOn { get; set; }

            public List<string> wasOff { get; set; }
        }
#pragma warning restore IDE1006
    }
}
