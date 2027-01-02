using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.Services
{
    // 1.1.0: asks for the map the player is on, then for its waypoints and areas, and again after a failed request for as long as the
    // player stays there. What's asked with answers true once it's in, false when the API says there's no such thing, and throws when
    // the request failed. Blish-free, so the test project links it.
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

        // Another map, or more is known of this one: once the first answer or failure is in, and again for what came only after a failure.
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
            var map = await this.AskAsync(mapId, "the map", this.askMap, this.mapRequests, this.Tell, left);

            if (map == Answer.Left || map == Answer.NoneAfterAll)
            {
                return;
            }

            // Asked for before the change is told, so the waypoints are there as soon as they can be.
            var floors = map == Answer.None ? null : this.AskAsync(mapId, "the waypoints and areas", this.askFloors, this.floorRequests, null, left);
            this.Tell();

            // The first time they come a moment after the map, and whoever needs them looks every few seconds. Only the Here list doesn't.
            if (floors != null && await floors == Answer.InAfterAll)
            {
                this.Tell();
            }
        }

        private async Task<Answer> AskAsync(int mapId, string what, Func<int, Task<bool>> ask, Dictionary<int, Task<bool>> requests, Action firstFailure, CancellationToken left)
        {
            for (var failures = 0; ; )
            {
                try
                {
                    var there = await Shared(requests, ask, mapId);

                    if (left.IsCancellationRequested)
                    {
                        return Answer.Left;
                    }

                    if (failures == 0)
                    {
                        return there ? Answer.In : Answer.None;
                    }

                    this.logInfo($"Map {mapId}: {what} answered after {failures} failed request(s).");
                    return there ? Answer.InAfterAll : Answer.NoneAfterAll;
                }
                catch (Exception ex)
                {
                    if (left.IsCancellationRequested)
                    {
                        return Answer.Left;
                    }

                    // Once a visit: the API can be down for hours.
                    if (++failures == 1)
                    {
                        this.logWarn(ex, $"Map {mapId}: couldn't get {what}. Trying again in 10 s, then 30 s, then every minute while the player is there.");
                        firstFailure?.Invoke();
                    }
                }

                try
                {
                    await this.wait(RetryWaits.After(failures), left);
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
            None,

            // After a failure.
            InAfterAll,
            NoneAfterAll,
        }
    }

    // The floors a map's waypoints and areas can be on. Some maps aren't on their own default floor (Desert Highlands), so each is tried.
    public sealed class FloorLadder
    {
        private readonly List<int> left;

        public FloorLadder(int defaultFloor, IEnumerable<int> floors)
            => this.left = new[] { defaultFloor }.Concat(floors).Distinct().ToList();

        // False when it's on none of them, and then for good. A failed request ends the try: with the API down that's one request, not one
        // a floor. The next try begins at another floor, in case only this one fails.
        public async Task<bool> ClimbAsync(Func<int, Task<bool>> ask)
        {
            while (this.left.Count > 0)
            {
                var floor = this.left[0];
                this.left.RemoveAt(0);

                try
                {
                    if (await ask(floor))
                    {
                        return true;
                    }
                }
                catch
                {
                    this.left.Add(floor);
                    throw;
                }
            }

            return false;
        }
    }
}
