using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.Services
{
    // 1.1.0: asks for the map the player is on, then for its waypoints and areas, and again when that didn't bring it, for as long as
    // the player stays there. What's asked with answers true once it's in, false when the API says there's no such thing (RetryWaits.NotFound),
    // and throws when the request failed. Blish-free, so the test project links it.
    public sealed class MapLoader : IDisposable
    {
        private readonly Func<int, Task<bool>> askMap;
        private readonly Func<int, Task<bool>> askFloors;
        private readonly Func<TimeSpan, CancellationToken, Task> wait;
        private readonly Action<Exception, string> logWarn;
        private readonly Action<string> logInfo;

        // Requests still out: someone who leaves and comes back waits for the same one.
        private readonly Dictionary<int, Task<bool>> mapRequests = new Dictionary<int, Task<bool>>();
        private readonly Dictionary<int, Task<bool>> floorRequests = new Dictionary<int, Task<bool>>();

        private readonly object sync = new object();
        private CancellationTokenSource visit = new CancellationTokenSource();
        private bool disposed;

        public MapLoader(Func<int, Task<bool>> askMap, Func<int, Task<bool>> askFloors, Func<TimeSpan, CancellationToken, Task> wait, Action<Exception, string> logWarn, Action<string> logInfo)
        {
            this.askMap = askMap;
            this.askFloors = askFloors;
            this.wait = wait;
            this.logWarn = logWarn;
            this.logInfo = logInfo;
        }

        public int MapId { get; private set; } = -1;

        // Another map, or more is known of this one: once the first request is over, and again for what came only later.
        public event Action Changed;

        public void Enter(int mapId)
        {
            CancellationTokenSource before;
            CancellationToken left;

            lock (this.sync)
            {
                if (this.disposed)
                {
                    return;
                }

                before = this.visit;
                this.visit = new CancellationTokenSource();
                left = this.visit.Token;
                this.MapId = mapId;
            }

            before.Cancel();
            _ = this.VisitAsync(mapId, left);
        }

        public void Dispose()
        {
            lock (this.sync)
            {
                this.disposed = true;
            }

            this.visit.Cancel();
        }

        private async Task VisitAsync(int mapId, CancellationToken left)
        {
            // 0 at character select.
            if (mapId <= 0)
            {
                this.Tell();
                return;
            }

            if (await this.AskAsync(mapId, "the map", this.askMap, this.mapRequests, this.Tell, left) == Answer.Left)
            {
                return;
            }

            // Asked for before the change is told, so the waypoints are there as soon as they can be.
            var floors = this.AskAsync(mapId, "the waypoints and areas", this.askFloors, this.floorRequests, null, left);
            this.Tell();

            // The first time they come a moment after the map, and whoever needs them looks every few seconds. Only the Here list doesn't.
            if (await floors == Answer.Late)
            {
                this.Tell();
            }
        }

        // Until it's in, or the player has left.
        private async Task<Answer> AskAsync(int mapId, string what, Func<int, Task<bool>> ask, Dictionary<int, Task<bool>> requests, Action firstMiss, CancellationToken left)
        {
            var failures = 0;

            for (var misses = 0; ; )
            {
                Exception failure = null;
                var there = false;

                try
                {
                    there = await Shared(requests, ask, mapId);
                }
                catch (Exception ex)
                {
                    failure = ex;
                    failures++;
                }

                if (left.IsCancellationRequested)
                {
                    return Answer.Left;
                }

                if (there)
                {
                    if (misses > 0)
                    {
                        this.logInfo($"Map {mapId}: {what} came in after {misses} request(s) without.");
                    }

                    return misses > 0 ? Answer.Late : Answer.In;
                }

                // Once a visit: the API can be down for hours.
                if (++misses == 1)
                {
                    this.logWarn(failure, failure is null
                        ? $"Map {mapId}: the game's API says there's no such thing as {what}. Asking again every 5 minutes while the player is there."
                        : $"Map {mapId}: couldn't get {what}. Trying again in 10 s, then 30 s, then every minute while the player is there.");
                    firstMiss?.Invoke();
                }

                try
                {
                    await this.wait(failure is null ? RetryWaits.NotFound : RetryWaits.After(failures), left);
                }
                catch (OperationCanceledException)
                {
                    return Answer.Left;
                }
            }
        }

        private static Task<bool> Shared(Dictionary<int, Task<bool>> requests, Func<int, Task<bool>> ask, int mapId)
        {
            lock (requests)
            {
                if (!requests.TryGetValue(mapId, out var request) || request.IsCompleted)
                {
                    requests[mapId] = request = ask(mapId);
                }

                return request;
            }
        }

        private void Tell()
        {
            try
            {
                this.Changed?.Invoke();
            }
            catch (Exception ex)
            {
                this.logWarn(ex, "A listener to the map change failed.");
            }
        }

        private enum Answer
        {
            // The player is on another map, or Wisp was turned off.
            Left,
            In,

            // Not at the first request.
            Late,
        }
    }

    // The floors a map's waypoints and areas can be on. Some maps aren't on their own default floor (Desert Highlands), so each is tried.
    public sealed class FloorLadder
    {
        private readonly List<int> floors;

        public FloorLadder(int defaultFloor, IEnumerable<int> floors)
            => this.floors = new[] { defaultFloor }.Concat(floors).Distinct().ToList();

        // False when every floor says no. A failed request ends the try: with the API down that's one request, not one a floor. The next
        // try begins at the floor after it, in case only this one fails.
        public async Task<bool> ClimbAsync(Func<int, Task<bool>> ask)
        {
            for (var asked = 0; asked < this.floors.Count; asked++)
            {
                var floor = this.floors[0];
                this.floors.RemoveAt(0);
                this.floors.Add(floor);

                if (await ask(floor))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
