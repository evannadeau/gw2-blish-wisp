using Blish_HUD;
using Blish_HUD.Modules.Managers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.Services
{
    // 0.7.0: every map's name and continent rectangle, so points can be named by map without visiting it.
    // One public call per session.
    public class MapCatalogService
    {
        private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

        private readonly Gw2ApiManager gw2ApiManager;
        private readonly Logger logger;
        private int loading;
        private DateTime failedUtc = DateTime.MinValue;

        public MapCatalogService(Gw2ApiManager gw2ApiManager, Logger logger)
        {
            this.gw2ApiManager = gw2ApiManager;
            this.logger = logger;
        }

        // Null until the fetch lands.
        public IReadOnlyList<MapArea> Maps { get; private set; }

        public IReadOnlyDictionary<int, MapArea> ById { get; private set; }

        public bool Failed => this.failedUtc != DateTime.MinValue;

        public void RetryIfFailed()
        {
            if (this.Maps is null && this.Failed && DateTime.UtcNow - this.failedUtc > RetryAfter)
            {
                _ = Task.Run(() => this.LoadAsync());
            }
        }

        public async Task LoadAsync(CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref this.loading, 1) == 1)
            {
                return;
            }

            try
            {
                var response = await this.gw2ApiManager.Gw2ApiClient.V2.Maps.AllAsync(cancellationToken);

                var maps = response.Select(map =>
                {
                    var rect = map.ContinentRect;

                    return new MapArea(
                        map.Id,
                        map.Name,
                        string.Equals(map.Type.RawValue, "Public", StringComparison.OrdinalIgnoreCase),
                        map.ContinentId,
                        Math.Min(rect.TopLeft.X, rect.BottomRight.X),
                        Math.Min(rect.TopLeft.Y, rect.BottomRight.Y),
                        Math.Max(rect.TopLeft.X, rect.BottomRight.X),
                        Math.Max(rect.TopLeft.Y, rect.BottomRight.Y));
                }).ToList();

                this.ById = maps.ToDictionary(m => m.Id);
                this.Maps = maps;
                this.failedUtc = DateTime.MinValue;
                this.logger.Info($"MapCatalogService: {maps.Count} maps.");
            }
            catch (OperationCanceledException)
            {
                // Module disabled mid-fetch.
            }
            catch (Exception ex)
            {
                this.failedUtc = DateTime.UtcNow;
                this.logger.Warn(ex, "MapCatalogService: couldn't fetch the map list; other maps can't be named yet.");
            }
            finally
            {
                _ = Interlocked.Exchange(ref this.loading, 0);
            }
        }
    }
}
