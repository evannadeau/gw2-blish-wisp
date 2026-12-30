using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Wisp.Models.Markers;

namespace Wisp.Services
{
    // 0.25.0: a route sorted by map, once. A route can be hundreds of points over several maps, and the Target List went through all of
    // them three times per item on every refresh, most of the time to find that none is on this map. The pack index never changes a
    // route once it's loaded, so what's kept here stays right; which steps and pins are done is asked every time. Free of Blish types.
    public sealed class RouteShape
    {
        private static readonly ConditionalWeakTable<AchievementRoute, RouteShape> Shapes = new ConditionalWeakTable<AchievementRoute, RouteShape>();

        private readonly Dictionary<int, List<AchievementObjective>> byMap = new Dictionary<int, List<AchievementObjective>>();
        private readonly List<(int MapId, int Bit)> steps = new List<(int, int)>();
        private readonly Dictionary<int, UntaggedPins> untagged = new Dictionary<int, UntaggedPins>();

        private RouteShape(AchievementRoute route)
        {
            var seen = new HashSet<(int, int)>();

            foreach (var objective in route.Objectives)
            {
                if (!this.byMap.TryGetValue(objective.MapId, out var here))
                {
                    this.byMap[objective.MapId] = here = new List<AchievementObjective>();
                }

                here.Add(objective);

                if (objective.Bit >= 0)
                {
                    if (seen.Add((objective.MapId, objective.Bit)))
                    {
                        this.steps.Add((objective.MapId, objective.Bit));
                    }

                    continue;
                }

                if (!this.untagged.TryGetValue(objective.MapId, out var pins))
                {
                    this.untagged[objective.MapId] = pins = new UntaggedPins();
                }

                pins.All.Add(objective);

                if (!string.IsNullOrEmpty(objective.Guid))
                {
                    pins.WithGuid.Add(objective);
                }
            }
        }

        public static RouteShape Of(AchievementRoute route) => Shapes.GetValue(route, r => new RouteShape(r));

        // This map's points, in the route's own order.
        public IReadOnlyList<AchievementObjective> On(int mapId)
            => this.byMap.TryGetValue(mapId, out var here) ? here : (IReadOnlyList<AchievementObjective>)Array.Empty<AchievementObjective>();

        // What's left on every map: a step once for each map it's on, and a map's unlabelled pins together with how many they are.
        // anyDismissed: this achievement has dismissed pins. Without any, a pin with no guid (every point of a trail) can't be done.
        public IEnumerable<(int MapId, int Bit, bool Strong, int Count)> Left(Func<int, bool> bitFinished, bool anyDismissed, Func<AchievementObjective, bool> pinDone)
        {
            foreach (var (mapId, bit) in this.steps)
            {
                if (!bitFinished(bit))
                {
                    yield return (mapId, bit, true, 1);
                }
            }

            foreach (var pair in this.untagged)
            {
                var ask = anyDismissed ? pair.Value.All : pair.Value.WithGuid;
                var count = pair.Value.All.Count;

                foreach (var pin in ask)
                {
                    count -= pinDone(pin) ? 1 : 0;
                }

                if (count > 0)
                {
                    yield return (pair.Key, -1, false, count);
                }
            }
        }

        private sealed class UntaggedPins
        {
            public List<AchievementObjective> All { get; } = new List<AchievementObjective>();

            public List<AchievementObjective> WithGuid { get; } = new List<AchievementObjective>();
        }
    }
}
