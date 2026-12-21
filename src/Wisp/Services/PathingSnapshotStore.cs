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
        private bool refuseSave;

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
                // 0.13.1: keep the unreadable file. Moved aside, the next hide starts a fresh snapshot; if it can't be
                // moved, saving is refused, so a hide never overwrites the only record of what was on.
                try
                {
                    var bak = SnapshotFileGuard.MoveAside(this.FilePath);
                    this.logger.Warn(ex, $"Pathing hide: {FileName} is unreadable; kept as {Path.GetFileName(bak)}. Restore has nothing to go on.");
                }
                catch (Exception moveEx)
                {
                    this.refuseSave = true;
                    this.logger.Warn(ex, $"Pathing hide: {FileName} is unreadable and couldn't be moved aside ({moveEx.Message}); hides are refused until it is fixed or removed.");
                }

                return null;
            }
        }

        public bool Save(PathingSnapshot snapshot)
        {
            if (this.refuseSave)
            {
                this.logger.Warn($"Pathing hide: not writing {FileName}: the unreadable one couldn't be moved aside.");
                return false;
            }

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
