using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Models.Markers;
using Wisp.Services;
using Wisp.Tests.Fakes;
using Xunit;

namespace Wisp.Tests
{
    // 0.35.0: whatever the player does in Wisp and in Pathing, in any order.
    //  1. A box he ticked is never unticked, and once nothing is shown any more the boxes are as he left them.
    //  2. A box that isn't his is on only for something that shows on some map, from the one pack that was chosen; and if he unticked
    //     nothing, all of those are on.
    //  3. What's drawn is what the buttons say, each spot once, whatever is on.
    //  4. What Wisp remembers as unticked by itself is off.
    //  5. What he unticked while routes were shown stays off, whatever is done or opens, until he does something in Wisp again.
    public class RouteBoxesRandomTests
    {
        private const RouteParts Nothing = 0;
        private const RouteParts Points = RouteParts.PointsOnly;
        private const RouteParts Paths = RouteParts.PathsOnly;
        private static readonly int[] Maps = { 50, 15, 20 };
        private static readonly RouteParts[] EachKind = { Points, Paths };

        // By achievement and kind, the packs by hand: with everything loaded, without legs, without zz.
        private static readonly Dictionary<(int Id, RouteParts Kind), (string[] All, string[] NoLegs, string[] NoZz)> Chosen = new Dictionary<(int, RouteParts), (string[], string[], string[])>
        {
            [(1, Points)] = (new[] { "legs" }, new[] { "zz" }, new[] { "legs" }),
            [(1, Paths)] = (new[] { "zz" }, new[] { "zz" }, new string[0]),
            [(2, Points)] = (new[] { "zz", "legs" }, new[] { "zz" }, new[] { "legs" }),
            [(2, Paths)] = (new[] { "legs" }, new string[0], new[] { "legs" }),
            [(3, Points)] = (new[] { "legs" }, new[] { "zz" }, new[] { "legs" }),
            [(3, Paths)] = (new[] { "legs" }, new string[0], new[] { "legs" }),
            [(4, Paths)] = (new[] { "legs" }, new[] { "zz" }, new[] { "legs" }),
            [(4, Points)] = (new string[0], new string[0], new string[0]),
        };

        private static readonly (int Id, string Namespace, RouteParts Kind, int Map, int Bit)[] World =
        {
            // Two packs with the same points, one category per map or one for all; the paths are in the other pack.
            (1, "legs.g.arch", Points, 50, 0), (1, "legs.g.lake", Points, 15, 1), (1, "legs.h.wood", Points, 20, 2),
            (1, "zz.all", Points, 50, 0), (1, "zz.all", Points, 15, 1), (1, "zz.all", Points, 20, 2), (1, "zz.all", Paths, 50, -1), (1, "zz.road", Paths, 15, -1),

            // zz has more, legs the step it doesn't have. Shares a category with 1.
            (2, "zz.most", Points, 50, 0), (2, "zz.most", Points, 15, 1), (2, "zz.wood", Points, 20, 2), (2, "legs.g.arch", Points, 50, 3), (2, "legs.h.path", Paths, 15, -1),

            // One map.
            (3, "legs.one", Points, 50, 0), (3, "legs.one", Paths, 50, -1), (3, "zz.one", Points, 50, 0),

            // Only paths.
            (4, "legs.h.run", Paths, 20, -1), (4, "zz.run", Paths, 20, -1),
        };

        private static readonly string[] All = World.SelectMany(o => RouteNeeds.WithParents(o.Namespace)).Distinct().OrderBy(x => x).ToArray();

        private readonly FakePathingBridge pathing = new FakePathingBridge();
        private readonly FakePackIndex index = new FakePackIndex();
        private readonly HashSet<(int Id, int Map)> done = new HashSet<(int, int)>();
        private readonly List<Item> items = new List<Item>();
        private readonly HashSet<string> his = new HashSet<string>();
        private readonly HashSet<string> hisOff = new HashSet<string>();
        private FakeTracker tracker = new FakeTracker();
        private FakeMap mapSource = new FakeMap();
        private HuntService hunt;
        private RoutePartsService service;
        private PackItemsMode mode = PackItemsMode.Tracked;
        private RouteParts setting = Points;
        private int map = 50;

        // He unticked something a route needed, so that may be missing until everything is gone.
        private bool untickedSome;

        private void Start()
        {
            this.hunt = new HuntService(this.pathing, this.index, this.tracker, this.mapSource, () => this.mode, null, null);
            this.service = new RoutePartsService(this.pathing, this.hunt, this.index, this.tracker, () => this.setting, () => this.map, (id, m) => this.done.Contains((id, m)) && World.Any(o => o.Id == id && o.Map == m));
        }

        private void Restart(bool revertFirst, Action meanwhile)
        {
            var (records, reveals, hand) = (this.hunt.HuntEnabledNamespaces, this.hunt.PackItemsRevealed, this.hunt.RevealedIds);
            var (unticked, choices, doneMaps) = (this.hunt.UntickedAsDone, this.service.Choices, this.service.DoneMaps);
            var tracked = this.tracker.ActiveAchievements.ToList();
            meanwhile();
            this.hunt.Dispose();
            this.tracker = new FakeTracker();
            tracked.ForEach(this.tracker.Restore);
            this.mapSource = new FakeMap();
            this.Start();
            this.service.Load(choices, doneMaps);
            this.hunt.Load(records, reveals, revertFirst, hand, unticked);
            this.hunt.SettleLastSession();
            this.Go(this.map);
        }

        private void Go(int mapId)
        {
            this.map = mapId;
            this.items.Clear();
            this.items.AddRange(World.Where(o => o.Map == mapId).Select(o => (o.Namespace, o.Kind)).Distinct().Select(o => new Item(o.Namespace, o.Kind == Paths)));
            this.pathing.Pathables = new PathableSnapshot(this.items.Where(i => !this.pathing.Unloaded.Contains(i.Namespace.Split('.')[0])).ToArray<IPathable>());
            this.mapSource.Change();
            this.AWhile();
        }

        private void AWhile()
        {
            for (var i = 0; i < 2 * RoutePartsService.LooksPerCheck; i++)
            {
                this.service.Update();
            }
        }

        private bool IsVisible(string ns) => RouteNeeds.WithParents(ns).All(this.pathing.IsOn);

        private string[] PacksFor(int id, RouteParts kind)
        {
            var (all, noLegs, noZz) = Chosen[(id, kind)];
            return this.pathing.Unloaded.Contains("legs") ? noLegs : this.pathing.Unloaded.Contains("zz") ? noZz : all;
        }

        private static string PackOf(string ns) => ns.Split('.')[0];

        private void AssertHisAreOn(string when)
        {
            var off = this.his.Where(ns => !this.pathing.IsOn(ns)).ToList();
            Assert.True(off.Count == 0, $"{when}: unticked though he ticked it: {string.Join(", ", off)}");
            var on = this.hisOff.Where(this.pathing.IsOn).ToList();
            Assert.True(on.Count == 0, $"{when}: ticked though he unticked it: {string.Join(", ", on)}");
        }

        private void Check(string when)
        {
            var needed = new HashSet<string>();

            foreach (var mapId in Maps.Concat(new[] { this.map }).ToList())
            {
                this.Go(mapId);
                var shown = this.hunt.ShownRoutes.ToList();

                foreach (var id in shown)
                {
                    var lit = this.service.Lit(id);

                    foreach (var o in World.Where(o => o.Id == id && o.Map == mapId && (lit & o.Kind) != 0 && this.PacksFor(id, o.Kind).Contains(PackOf(o.Namespace))))
                    {
                        needed.UnionWith(RouteNeeds.WithParents(o.Namespace));
                    }
                }

                foreach (var item in this.items)
                {
                    var kind = item.IsPath ? Paths : Points;
                    var routes = World.Where(o => o.Namespace == item.Namespace && shown.Contains(o.Id)).Select(o => o.Id).Distinct().ToList();

                    if (!this.IsVisible(item.Namespace) || this.pathing.Unloaded.Contains(PackOf(item.Namespace)) || routes.Count == 0)
                    {
                        Assert.False(item.Hidden && routes.Count == 0, $"{when}: {item} is hidden on {mapId} for nothing");
                        continue;
                    }

                    // From a chosen pack, when one of the routes takes anything from this category; else it's his own box, and follows the
                    // buttons of any.
                    var takes = routes.Where(id => World.Any(o => o.Id == id && o.Namespace == item.Namespace && this.PacksFor(id, o.Kind).Contains(PackOf(o.Namespace)))).ToList();
                    var wanted = takes.Count > 0
                        ? takes.Any(id => (this.service.Lit(id) & kind) != 0 && this.PacksFor(id, kind).Contains(PackOf(item.Namespace)))
                        : routes.Any(id => (this.service.Lit(id) & kind) != 0);

                    if (!this.untickedSome)
                    {
                        Assert.True(item.Hidden != wanted, $"{when}: {item} on {mapId}: wanted {wanted}, hidden {item.Hidden}");
                    }
                }
            }

            var on = All.Where(ns => this.pathing.IsOn(ns) && !this.pathing.Unloaded.Contains(PackOf(ns))).ToList();
            var wronglyUnticked = this.hunt.UntickedAsDone.SelectMany(u => u.Value).Intersect(on).ToList();
            Assert.True(wronglyUnticked.Count == 0, $"{when}: on, and kept as unticked by Wisp: {string.Join(", ", wronglyUnticked)}");

            if (!this.untickedSome)
            {
                var surplus = on.Where(ns => !this.his.Contains(ns) && !needed.Contains(ns)).ToList();
                Assert.True(surplus.Count == 0, $"{when}: on for nothing: {string.Join(", ", surplus)}");
                var missing = needed.Except(on).ToList();
                Assert.True(missing.Count == 0, $"{when}: needed and off: {string.Join(", ", missing)}");
            }
        }

        private void DropAll(string when)
        {
            this.pathing.Unloaded.Clear();
            this.pathing.FailSets = false;
            this.pathing.IsLoading = false;
            this.AWhile();
            this.tracker.ActiveAchievements.ToList().ForEach(this.tracker.RemoveAchievement);
            this.hunt.RevealedIds.ToList().ForEach(this.hunt.Hide);
            this.hunt.SettleLastSession();
            this.mapSource.Change();
            this.AWhile();

            var on = All.Where(this.pathing.IsOn).ToList();
            Assert.True(on.SequenceEqual(this.his.OrderBy(x => x)), $"{when}: on with nothing shown: {string.Join(", ", on)}; his: {string.Join(", ", this.his.OrderBy(x => x))}");
            Assert.Empty(this.hunt.HeldNamespaces);
            Assert.Empty(this.hunt.UntickedAsDone);
            Assert.Empty(this.service.DoneMaps);
            Assert.DoesNotContain(this.items, i => i.Hidden);
            this.untickedSome = false;
        }

        // Each of these found something. Changed the services? Try a few hundred others once.
        [Theory]
        [InlineData(1, true)]
        [InlineData(8, false)]
        [InlineData(11, false)]
        [InlineData(15, false)]
        [InlineData(109, false)]
        [InlineData(137, false)]
        [InlineData(1254, false)]
        [InlineData(6123, true)]
        public void WhateverThePlayerDoes(int seed, bool unticks)
        {
            var random = new Random(seed);

            // Apart from random, so the seeds above stay what they were.
            var other = new Random(seed);
            this.pathing.Inactive.UnionWith(All);

            foreach (var id in World.Select(o => o.Id).Distinct())
            {
                this.index.Add(id);
                _ = this.index.TryGet(id, out var route);
                route.Objectives.AddRange(World.Where(o => o.Id == id).Select(o => new AchievementObjective { Namespace = o.Namespace, IsTrail = o.Kind == Paths, MapId = o.Map, Bit = o.Bit }));
            }

            this.Start();
            this.Go(50);
            var checks = 0;
            var trail = new Queue<string>();

            for (var i = 0; i < 5000; i++)
            {
                var id = random.Next(1, 5);
                var did = string.Empty;

                switch (random.Next(16))
                {
                    case 0:
                    case 1:
                        did = $"track {id}";
                        this.tracker.TrackAchievement(id);
                        break;
                    case 2:
                        did = $"untrack {id}";
                        this.tracker.RemoveAchievement(id);
                        break;
                    case 3:
                    case 4:
                        var part = EachKind[random.Next(2)];
                        did = $"click {part} of {id} on {this.map}";
                        this.service.Toggle(id, part);
                        break;
                    case 5:
                        this.Go(Maps[random.Next(3)]);
                        did = $"go to {this.map}";
                        break;
                    case 6:
                    case 7:
                        var at = (id, Maps[random.Next(3)]);
                        did = $"{at} is {(this.done.Contains(at) ? "open" : "done")}";

                        if (!this.done.Remove(at))
                        {
                            _ = this.done.Add(at);
                        }

                        break;
                    case 8:
                        // All of them: most achievements end that way.
                        did = $"{id} is done everywhere";
                        this.done.UnionWith(Maps.Select(m => (id, m)));
                        break;
                    case 9:
                        var old = this.mode;
                        this.mode = old == PackItemsMode.Off ? PackItemsMode.Tracked : PackItemsMode.Off;
                        did = $"{this.mode}";
                        this.hunt.ModeChanged(old, this.mode);
                        break;
                    case 10:
                        this.setting = (RouteParts)random.Next(1, 4);
                        did = $"setting {this.setting}";
                        this.service.SettingChanged();
                        break;
                    case 11:
                        // One he unticked while Wisp held it is back as Wisp had it: Wisp can't tell.
                        var tick = All[random.Next(All.Length)];

                        if (!this.pathing.IsOn(tick) && !this.hunt.HeldNamespaces.Contains(tick) && !this.pathing.Unloaded.Contains(PackOf(tick)))
                        {
                            did = $"tick {tick}";
                            _ = this.pathing.Inactive.Remove(tick);
                            _ = this.his.Add(tick);

                            // What's under or over it can come with it.
                            this.hisOff.Clear();
                        }

                        break;
                    case 12:
                        var untick = All[random.Next(All.Length)];

                        // Half the time before Wisp has followed what he did last: that can still turn it on.
                        var hasLooked = other.Next(2) == 0;

                        if (hasLooked)
                        {
                            this.AWhile();
                        }

                        if (this.pathing.IsOn(untick) && !this.pathing.Unloaded.Contains(PackOf(untick)) && (unticks || this.hunt.ShownRoutes.Count == 0))
                        {
                            did = $"untick {untick}";
                            _ = this.pathing.Inactive.Add(untick);
                            _ = this.his.Remove(untick);

                            if (hasLooked)
                            {
                                _ = this.hisOff.Add(untick);
                            }
                            this.untickedSome |= this.hunt.ShownRoutes.Count > 0;
                        }

                        break;
                    case 13:
                        // Written nothing for a while, or packs coming and going.
                        if (random.Next(2) == 0)
                        {
                            did = "can't write for a while";
                            this.pathing.FailSets = true;
                            this.AWhile();
                            this.pathing.FailSets = false;
                            this.mapSource.Change();
                        }
                        else
                        {
                            var gone = this.pathing.Unloaded.Count > 0 ? null : random.Next(2) == 0 ? "legs" : "zz";
                            did = $"without {gone ?? "nothing"}";
                            this.pathing.Unloaded.Clear();

                            if (gone != null)
                            {
                                _ = this.pathing.Unloaded.Add(gone);
                            }

                            this.Go(this.map);
                        }

                        break;
                    case 14:
                        var revert = random.Next(3) == 0;
                        did = $"restart{(revert ? " with the routes off" : string.Empty)}";
                        this.AWhile();

                        // Or a map opens or is done while Blish is closed, often the one he's on.
                        this.Restart(revert, () =>
                        {
                            var changed = (id, other.Next(2) == 0 ? this.map : Maps[other.Next(3)]);

                            if (other.Next(2) == 0)
                            {
                                did += $", {changed} is {(this.done.Contains(changed) ? "open" : "done")} meanwhile";

                                if (!this.done.Remove(changed))
                                {
                                    _ = this.done.Add(changed);
                                }
                            }
                        });
                        break;
                    default:
                        if (random.Next(4) == 0)
                        {
                            did = "drop all";
                            this.DropAll($"{seed}/{i}");
                        }

                        break;
                }

                trail.Enqueue(did);

                if (trail.Count > 25)
                {
                    _ = trail.Dequeue();
                }

                // His own doing in Wisp, or a start that turns every route off and on, or one without a pack: another takes its place.
                if (new[] { "track", "untrack", "click", "setting", "Off", "Tracked", "drop", "without", "can't", "restart with" }.Any(did.StartsWith)
                    || (did.StartsWith("restart") && this.pathing.Unloaded.Count > 0))
                {
                    this.hisOff.Clear();
                }

                var when = $"{seed}/{i} after {string.Join("; ", trail.Where(t => t.Length > 0))}";
                this.AssertHisAreOn(when);

                if (random.Next(2) == 0)
                {
                    this.AWhile();
                    this.AssertHisAreOn(when);
                    this.Check(when);
                    checks++;
                }
            }

            this.DropAll($"{seed}, the end");
            Assert.True(checks > 2000);
        }

        private sealed class Item : IPathable
        {
            public Item(string ns, bool isPath)
            {
                this.Namespace = ns;
                this.IsPath = isPath;
            }

            public string Namespace { get; }

            public bool IsPath { get; }

            public bool Hidden { get; private set; }

            public void SetHidden(bool hidden) => this.Hidden = hidden;

            public override string ToString() => this.Namespace + (this.IsPath ? " (path)" : " (point)");
        }
    }
}
