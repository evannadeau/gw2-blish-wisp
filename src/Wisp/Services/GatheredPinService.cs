using Wisp.Interfaces;
using Blish_HUD;
using Blish_HUD.Modules.Managers;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace Wisp.Services
{
    // Reads the Pathing module's saved hidden/gathered markers so NEAREST stops pointing at unlabelled
    // pins the player already took. Pathing writes one "{guid},t{ISO8601 UTC expiry}" line per marker
    // (permanent = DateTime.MaxValue) and rewrites the file within about 10 s of an interaction, so a
    // 5 s re-read is plenty. The file is tiny, so the read is inline; it never throws.
    public class GatheredPinService : IGatheredPinService
    {
        private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(5);

        private readonly DirectoriesManager directoriesManager;
        private readonly Logger logger;
        private readonly Stopwatch sinceRead = new Stopwatch();
        private readonly object gate = new object();

        // Guid -> expiry. Kept as a map so an entry that expires between reads stops counting. Keyed by the text an objective
        // holds ("D" format), so asking about a pin doesn't parse its guid each time.
        private Dictionary<string, DateTime> gathered = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private string lastError;
        private bool loggedFirstLoad;

        public GatheredPinService(DirectoriesManager directoriesManager, Logger logger)
        {
            this.directoriesManager = directoriesManager;
            this.logger = logger;
        }

        public bool IsGathered(string guid)
        {
            if (string.IsNullOrEmpty(guid))
            {
                return false;
            }

            lock (this.gate)
            {
                if (!this.sinceRead.IsRunning || this.sinceRead.Elapsed >= RefreshInterval)
                {
                    this.Refresh();
                    this.sinceRead.Restart();
                }

                return this.gathered.TryGetValue(guid, out var expiry) && expiry > DateTime.UtcNow;
            }
        }

        // Pack POI GUID attributes are 16 bytes in base64 (22 chars unpadded, 24 padded). Pathing's
        // timers.txt holds the same bytes as a .NET Guid, so new Guid(bytes) matches it. Null when the
        // value is missing or not a 16-byte base64 string.
        internal static string NormaliseBase64Guid(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            try
            {
                var text = value.Trim();
                if (text.Length == 22)
                {
                    text += "==";
                }

                var bytes = Convert.FromBase64String(text);
                return bytes.Length == 16 ? new Guid(bytes).ToString("D") : null;
            }
            catch (FormatException)
            {
                return null;
            }
        }

        private void Refresh()
        {
            string path = null;

            try
            {
                path = Path.Combine(this.directoriesManager.GetFullDirectoryPath(ModuleConstants.MarkerPacksDirectoryName), "data", "states", "timers.txt");

                var next = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

                if (File.Exists(path))
                {
                    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var reader = new StreamReader(stream))
                    {
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            var comma = line.IndexOf(',');
                            if (comma <= 0 || comma + 2 > line.Length || line[comma + 1] != 't')
                            {
                                continue;
                            }

                            if (Guid.TryParse(line.Substring(0, comma).Trim(), out var id) &&
                                DateTime.TryParse(line.Substring(comma + 2).Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var expiry))
                            {
                                next[id.ToString("D")] = expiry;
                            }
                        }
                    }
                }

                this.gathered = next;
                this.lastError = null;

                if (!this.loggedFirstLoad)
                {
                    this.loggedFirstLoad = true;
                    var now = DateTime.UtcNow;
                    var live = 0;
                    foreach (var expiry in next.Values)
                    {
                        if (expiry > now)
                        {
                            live++;
                        }
                    }

                    this.logger.Info($"GatheredPinService: {live} gathered pin guid(s) found in {path}.");
                }
            }
            catch (Exception ex)
            {
                // Keep the last good set; say so once per distinct error.
                var message = ex.GetType().Name + ": " + ex.Message;
                if (message != this.lastError)
                {
                    this.lastError = message;
                    this.logger.Warn(ex, $"GatheredPinService: could not read {path ?? "timers.txt"}; keeping the last known gathered pins.");
                }
            }
        }
    }
}
