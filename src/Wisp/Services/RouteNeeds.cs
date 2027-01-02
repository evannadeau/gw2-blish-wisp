using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Models;
using Wisp.Models.Markers;

namespace Wisp.Services
{
    // 0.35.0 (docs/PACK-ITEMS-DESIGN.md): which categories a route needs on in Pathing. Never changes: what's needed now is another object.
    // Blish-free, like the rest of this file, so the test project can link it.
    public sealed class RouteNeeds
    {
        private readonly HashSet<string> needed;

        public RouteNeeds(IEnumerable<string> leaves, IEnumerable<string> restingLeaves, bool known)
        {
            this.Categories = leaves.SelectMany(WithParents).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            this.needed = new HashSet<string>(this.Categories, StringComparer.OrdinalIgnoreCase);
            this.RestingLeaves = new HashSet<string>(restingLeaves, StringComparer.OrdinalIgnoreCase);
            this.Resting = new HashSet<string>(this.RestingLeaves.SelectMany(WithParents).Where(ns => !this.needed.Contains(ns)), StringComparer.OrdinalIgnoreCase);
            this.Known = known;
        }

        // Every category of the route, whatever is done or switched off.
        public static RouteNeeds All(AchievementRoute route)
            => new RouteNeeds(route.Objectives.Select(o => o.Namespace).Where(ns => !string.IsNullOrEmpty(ns)).Distinct(StringComparer.OrdinalIgnoreCase), Enumerable.Empty<string>(), known: true);

        // Parents included, a parent before what's under it.
        public IReadOnlyList<string> Categories { get; }

        // Needed if it weren't for the maps that are done. Parents included, unless something else needs them.
        public HashSet<string> Resting { get; }

        public HashSet<string> RestingLeaves { get; }

        // False when Pathing has none of the route's categories: then needing nothing says nothing.
        public bool Known { get; }

        // No part that the route has is switched on.
        public bool IsSwitchedOff => this.Categories.Count == 0 && this.RestingLeaves.Count == 0;

        public bool Has(string categoryNamespace) => this.needed.Contains(categoryNamespace);

        // "a.b.c" -> "a", "a.b", "a.b.c". Pathing hides a category when a parent is off, so turning on only the leaf shows nothing. The root
        // first (#105): a child is never turned on while a parent above it is still off.
        public static IEnumerable<string> WithParents(string categoryNamespace)
        {
            for (var dot = categoryNamespace.IndexOf('.'); dot >= 0; dot = categoryNamespace.IndexOf('.', dot + 1))
            {
                yield return categoryNamespace.Substring(0, dot);
            }

            yield return categoryNamespace;
        }
    }

    // What HuntService.Reconcile did.
    public sealed class RouteChange
    {
        // False when it has to be asked again: Pathing is loading, or the route hasn't been turned on yet.
        public bool Looked { get; set; }

        public int TurnedOn { get; set; }

        public int TurnedOff { get; set; }

        // Categories Wisp unticked because their maps were done, and the player ticked in Pathing since.
        public List<string> TickedAgain { get; } = new List<string>();
    }

    // What each category of a route has, read once per route: a route can have thousands of points.
    public sealed class RoutePacks
    {
        private static readonly RouteParts[] EachKind = { RouteParts.PointsOnly, RouteParts.PathsOnly };

        private readonly Dictionary<string, Category> categories = new Dictionary<string, Category>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, RouteParts> kindsByMap = new Dictionary<int, RouteParts>();

        public RoutePacks(AchievementRoute route)
        {
            this.Route = route;

            foreach (var objective in route.Objectives.Where(o => !string.IsNullOrEmpty(o.Namespace)))
            {
                if (!this.categories.TryGetValue(objective.Namespace, out var category))
                {
                    this.categories[objective.Namespace] = category = new Category(objective.Namespace);
                }

                var kind = objective.IsTrail ? RouteParts.PathsOnly : RouteParts.PointsOnly;
                category.Add(objective, kind);
                this.Kinds |= kind;
                _ = this.kindsByMap.TryGetValue(objective.MapId, out var here);
                this.kindsByMap[objective.MapId] = here | kind;
            }

            this.Namespaces = this.categories.Keys.ToList();
            this.OnePerPack = this.categories.Values.GroupBy(c => c.Pack, StringComparer.OrdinalIgnoreCase).Select(p => p.First().Namespace).ToList();
        }

        public AchievementRoute Route { get; }

        public IReadOnlyList<string> Namespaces { get; }

        public IReadOnlyList<string> OnePerPack { get; }

        public RouteParts Kinds { get; }

        public RouteParts KindsOn(int mapId) => this.kindsByMap.TryGetValue(mapId, out var kinds) ? kinds : 0;

        public RouteParts KindsOn(int mapId, string categoryNamespace)
            => this.categories.TryGetValue(categoryNamespace, out var category) && category.KindsByMap.TryGetValue(mapId, out var kinds) ? kinds : 0;

        public static string PackOf(string categoryNamespace) => categoryNamespace.Split('.')[0];

        // Per kind, the pack that covers the most maps and steps, and others only for what it doesn't cover.
        public PackChoice Choose(Func<string, bool> isKnown, ICollection<(string Pack, RouteParts Kind)> passedOver = null)
        {
            var known = this.categories.Values.Where(c => isKnown(c.Namespace)).ToList();
            var chosen = new Dictionary<Category, RouteParts>();

            foreach (var kind in EachKind)
            {
                var packs = known
                    .Where(c => (c.Kinds & kind) != 0)
                    .GroupBy(c => c.Pack, StringComparer.OrdinalIgnoreCase)
                    .Where(p => passedOver is null || !passedOver.Contains((p.Key.ToLowerInvariant(), kind)))
                    .Select(p => (Name: p.Key, Categories: p.ToList(), Left: new HashSet<(bool IsMap, int Id)>(p.SelectMany(c => c.Covers[kind]))))
                    .OrderBy(p => Rank(p.Name))
                    .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                while (packs.Count > 0)
                {
                    // The first of the best.
                    var best = packs.Aggregate((a, b) => b.Left.Count > a.Left.Count ? b : a);
                    if (best.Left.Count == 0)
                    {
                        break;
                    }

                    _ = packs.Remove(best);

                    foreach (var category in best.Categories)
                    {
                        _ = chosen.TryGetValue(category, out var kinds);
                        chosen[category] = kinds | kind;
                    }

                    foreach (var other in packs)
                    {
                        other.Left.ExceptWith(best.Categories.SelectMany(c => c.Covers[kind]));
                    }
                }
            }

            return new PackChoice(chosen.Select(c => (c.Key.Namespace, (IReadOnlyDictionary<int, RouteParts>)c.Key.KindsByMap, c.Value)), known.Count > 0 || this.categories.Count == 0);
        }

        // The loaded packs with nothing on for a kind that another pack has on. Both are asked per category.
        public HashSet<(string Pack, RouteParts Kind)> OffBesideAnother(RouteParts kinds, Func<string, bool> isKnown, Func<string, bool> isOn)
        {
            var off = new HashSet<(string, RouteParts)>();

            foreach (var kind in EachKind.Where(k => (k & kinds) != 0))
            {
                var packs = this.categories.Values
                    .Where(c => (c.Kinds & kind) != 0 && isKnown(c.Namespace))
                    .GroupBy(c => c.Pack, StringComparer.OrdinalIgnoreCase)
                    .ToLookup(p => p.Any(c => isOn(c.Namespace)), p => p.Key.ToLowerInvariant());

                if (packs[true].Any())
                {
                    off.UnionWith(packs[false].Select(p => (p, kind)));
                }
            }

            return off;
        }

        // For packs that cover the same: Lady Elyssa, Tekkit, the others, ReActif.
        private static int Rank(string pack)
        {
            switch (pack.ToLowerInvariant())
            {
                case "leag":
                case "legs":
                    return 0;
                case "tw_guides":
                    return 1;
                case "reactif":
                    return 3;
                default:
                    return 2;
            }
        }

        private sealed class Category
        {
            public Category(string categoryNamespace)
            {
                this.Namespace = categoryNamespace;
                this.Pack = PackOf(categoryNamespace);
            }

            public string Namespace { get; }

            public string Pack { get; }

            public RouteParts Kinds { get; private set; }

            public Dictionary<int, RouteParts> KindsByMap { get; } = new Dictionary<int, RouteParts>();

            // The maps and the steps it has something for.
            public Dictionary<RouteParts, HashSet<(bool IsMap, int Id)>> Covers { get; } = EachKind.ToDictionary(k => k, _ => new HashSet<(bool, int)>());

            public void Add(AchievementObjective objective, RouteParts kind)
            {
                this.Kinds |= kind;
                _ = this.KindsByMap.TryGetValue(objective.MapId, out var here);
                this.KindsByMap[objective.MapId] = here | kind;
                _ = this.Covers[kind].Add((true, objective.MapId));

                if (objective.Bit >= 0)
                {
                    _ = this.Covers[kind].Add((false, objective.Bit));
                }
            }
        }
    }

    // The packs a route is shown from.
    public sealed class PackChoice
    {
        private readonly Dictionary<string, (IReadOnlyDictionary<int, RouteParts> KindsByMap, RouteParts Uses)> chosen;
        private readonly bool known;

        public PackChoice(IEnumerable<(string Namespace, IReadOnlyDictionary<int, RouteParts> KindsByMap, RouteParts Uses)> chosen, bool known)
        {
            this.chosen = chosen.ToDictionary(c => c.Namespace, c => (c.KindsByMap, c.Uses), StringComparer.OrdinalIgnoreCase);
            this.known = known;
            this.LeavesPartOut = this.chosen.Values.Any(c => c.KindsByMap.Values.Any(k => (k & ~c.Uses) != 0));
        }

        // Some category is used for its points or its paths only: another pack has the rest.
        public bool LeavesPartOut { get; }

        public bool Takes(string pack, RouteParts kind)
            => this.chosen.Any(c => (c.Value.Uses & kind) != 0 && RoutePacks.PackOf(c.Key).Equals(pack, StringComparison.OrdinalIgnoreCase));

        // What the route takes from a category. 0 when its pack isn't one of the chosen ones.
        public RouteParts Uses(string categoryNamespace) => this.chosen.TryGetValue(categoryNamespace, out var category) ? category.Uses : 0;

        // on is what shows on a map that isn't done; done has the maps that are, each with what the player wants to see there anyway.
        public RouteNeeds Needs(RouteParts on, IReadOnlyDictionary<int, RouteParts> done)
        {
            var leaves = new List<string>();
            var resting = new List<string>();

            foreach (var category in this.chosen)
            {
                var maps = category.Value.KindsByMap;
                var uses = category.Value.Uses;

                if (maps.Any(m => (m.Value & uses & (done.TryGetValue(m.Key, out var anyway) ? anyway : on)) != 0))
                {
                    leaves.Add(category.Key);
                }
                else if (maps.Any(m => (m.Value & uses & on) != 0))
                {
                    resting.Add(category.Key);
                }
            }

            return new RouteNeeds(leaves, resting, this.known);
        }
    }
}
