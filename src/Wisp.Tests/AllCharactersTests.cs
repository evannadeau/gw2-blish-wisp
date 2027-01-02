using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Wisp.Models;
using Wisp.Models.Markers;
using Wisp.Models.Persistence;
using Wisp.Services;
using Wisp.Tests.Fakes;
using Xunit;

namespace Wisp.Tests
{
    // 0.24.0 (docs/PROFILES-PAGE-DESIGN.md): the All characters list, and what a save file does to it.
    public class AllCharactersTests
    {
        private const int A = 1;
        private const int B = 2;
        private const int Weekly = 3;
        private const int Shown = 4;

        private static readonly string[] Categories = { "r.a", "r.b", "r.w", "r.shown" };

        private readonly FakePathingBridge pathing = new FakePathingBridge();
        private readonly FakePackIndex index = new FakePackIndex();
        private readonly FakeMap map = new FakeMap();
        private FakeTracker tracker;
        private HuntService hunt;
        private RoutePartsService parts;
        private readonly HashSet<(int Id, int Map)> done = new HashSet<(int, int)>();
        private int onMap;
        private CharacterSwitchService service;
        private PackItemsMode mode = PackItemsMode.Tracked;
        private bool enabled = true;
        private string name = "Main";

        public AllCharactersTests()
        {
            this.index.Add(A, "r.a");
            this.index.Add(B, "r.b");
            this.index.Add(Weekly, "r.w");
            this.index.Add(Shown, "r.shown");

            // B and Weekly are switched to their paths below, so they have one.
            foreach (var (id, ns) in new[] { (B, "r.b"), (Weekly, "r.w") })
            {
                _ = this.index.TryGet(id, out var route);
                route.Objectives.Add(new AchievementObjective { Namespace = ns, IsTrail = true });
            }

            this.pathing.Inactive.UnionWith(Categories);
            this.Start(new Storage());
        }

        // As DependencyInjectionContainer loads it.
        private void Start(Storage saved, bool forgetRevealed = false)
        {
            this.hunt?.Dispose();
            this.tracker = new FakeTracker();
            saved.TrackedAchievements.Distinct().ToList().ForEach(this.tracker.Restore);
            this.hunt = new HuntService(this.pathing, this.index, this.tracker, this.map, () => this.mode, null, null);
            this.parts = new RoutePartsService(this.pathing, this.hunt, this.index, this.tracker, () => RouteParts.PointsOnly, () => this.onMap, (id, mapId) => this.done.Contains((id, mapId)));
            this.parts.Load(saved.RouteParts, saved.DoneMaps);
            this.hunt.Load(saved.HuntEnabledNamespaces, saved.PackItemsRevealed, forgetRevealed, saved.HandShown, saved.UntickedAsDone);
            this.service = new CharacterSwitchService(this.tracker, this.hunt, this.parts, () => this.enabled, () => this.name, null);
            this.service.Load(saved.LiveCharacter, saved.Characters, forgetRevealed, saved.ForAll, saved.TurnedOffOn);
        }

        // As PersistenceService.Save writes it.
        private string Save() => JsonSerializer.Serialize(new Storage
        {
            TrackedAchievements = this.tracker.ActiveAchievements.ToList(),
            HuntEnabledNamespaces = this.hunt.HuntEnabledNamespaces.ToDictionary(kv => kv.Key, kv => kv.Value),
            PackItemsRevealed = this.hunt.PackItemsRevealed.ToDictionary(kv => kv.Key, kv => kv.Value),
            HandShown = this.hunt.RevealedIds.ToList(),
            UntickedAsDone = this.hunt.UntickedAsDone.ToDictionary(kv => kv.Key, kv => kv.Value),
            RouteParts = this.parts.Choices.ToDictionary(kv => kv.Key, kv => kv.Value),
            DoneMaps = this.parts.DoneMaps.ToDictionary(kv => kv.Key, kv => kv.Value),
            LiveCharacter = this.service.LiveCharacter,
            Characters = this.service.Snapshot(),
            ForAll = this.service.ForAll.ToList(),
            TurnedOffOn = this.service.TurnedOffOn,
        });

        private void Restart() => this.Start(JsonSerializer.Deserialize<Storage>(this.Save()));

        private void Play(string character)
        {
            this.name = character;
            this.service.Update();
        }

        private void AssertTracked(params int[] ids) => Assert.Equal(ids.OrderBy(x => x), this.tracker.ActiveAchievements.OrderBy(x => x));

        private void AssertOn(params string[] on) => Assert.Equal(on.OrderBy(x => x), Categories.Where(this.pathing.IsOn).OrderBy(x => x));

        // Main has A, Alt has B, and Weekly is for all. Alt is on.
        private void TwoCharactersAndOneForAll()
        {
            this.service.Update();
            this.tracker.TrackAchievement(A);
            this.tracker.TrackAchievement(Weekly);
            this.service.SetForAll(Weekly, true);
            this.Play("Alt");
            this.tracker.TrackAchievement(B);
        }

        [Fact]
        public void ItsShownWithEveryCharactersList()
        {
            this.TwoCharactersAndOneForAll();
            this.AssertTracked(B, Weekly);
            Assert.Equal(new[] { Weekly }, this.service.ForAll);
            Assert.Equal(new[] { B }, this.service.Own);

            this.Play("Main");
            this.AssertTracked(A, Weekly);
            Assert.Equal(new[] { B }, this.service.Others()["Alt"].Tracked);
        }

        [Fact]
        public void ANewCharacterGetsOnlyThat()
        {
            this.TwoCharactersAndOneForAll();
            this.Play("New");
            this.AssertTracked(Weekly);
        }

        [Theory]
        [InlineData(PackItemsMode.Tracked)]
        [InlineData(PackItemsMode.Off)]
        public void ASwitchLeavesItsRouteAndChoicesAlone(PackItemsMode packItems)
        {
            this.mode = packItems;
            this.TwoCharactersAndOneForAll();
            this.hunt.Peek(Weekly);
            this.parts.Replace(new Dictionary<int, RouteParts> { [Weekly] = RouteParts.PathsOnly, [B] = RouteParts.PathsOnly });
            Assert.True(this.pathing.IsOn("r.w"));
            this.pathing.Sets.Clear();
            var untracked = new List<int>();
            this.tracker.AchievementUntracked += untracked.Add;

            foreach (var character in new[] { "Main", "New", "Alt" })
            {
                this.Play(character);
                Assert.DoesNotContain(this.pathing.Sets, s => s.Namespace == "r.w");
                Assert.True(this.pathing.IsOn("r.w"));
                Assert.Equal(RouteParts.PathsOnly, this.parts.Choices[Weekly]);
                Assert.Equal(packItems == PackItemsMode.Off, this.hunt.IsRevealed(Weekly));
            }

            Assert.DoesNotContain(Weekly, untracked);
            Assert.Equal(RouteParts.PathsOnly, this.parts.Choices[B]);
            Assert.DoesNotContain(Weekly, this.service.Snapshot().Values.SelectMany(c => c.Tracked.Concat(c.RouteParts.Keys).Concat(c.Revealed)));

            this.tracker.RemoveAchievement(Weekly);
            Assert.False(this.pathing.IsOn("r.w"));
        }

        [Fact]
        public void WhilePathingLoadsItsRouteStaysToo()
        {
            this.TwoCharactersAndOneForAll();
            this.pathing.Sets.Clear();
            this.pathing.IsLoading = true;
            this.Play("Main");
            this.pathing.IsLoading = false;
            this.hunt.SettleLastSession();
            this.AssertOn("r.a", "r.w");
            Assert.DoesNotContain(this.pathing.Sets, s => s.Namespace == "r.w");
        }

        [Fact]
        public void UntrackedItsGoneForEveryone()
        {
            this.TwoCharactersAndOneForAll();
            this.tracker.RemoveAchievement(Weekly);
            Assert.Empty(this.service.ForAll);
            this.Play("Main");
            this.AssertTracked(A);
        }

        [Fact]
        public void BackToOneCharacterItStaysThere()
        {
            this.TwoCharactersAndOneForAll();
            this.service.SetForAll(Weekly, false);
            this.AssertTracked(B, Weekly);
            this.Play("Main");
            this.AssertTracked(A);
            this.Play("Alt");
            this.AssertTracked(B, Weekly);
        }

        [Fact]
        public void ACharacterThatHadItKeepsIt_AndItShowsOnce()
        {
            this.TwoCharactersAndOneForAll();
            this.parts.Replace(new Dictionary<int, RouteParts> { [B] = RouteParts.PathsOnly });
            this.Play("Main");
            this.tracker.TrackAchievement(B);
            this.service.SetForAll(B, true);

            // Alt had B of its own, with its own choice. A restart there doesn't forget that.
            this.Play("Alt");
            this.AssertTracked(B, Weekly);
            Assert.Empty(this.parts.Choices);
            this.Restart();
            this.AssertTracked(B, Weekly);
            Assert.DoesNotContain("Alt", this.service.Others().Keys);

            this.Play("Main");
            this.AssertTracked(A, B, Weekly);
            this.tracker.RemoveAchievement(B);
            this.Play("Alt");
            this.AssertTracked(B, Weekly);
            Assert.Equal(new[] { B }, this.service.Own);
            Assert.Equal(RouteParts.PathsOnly, this.parts.Choices[B]);
        }

        // 0.35.0: the maps that are done go with the list, or the switch back would tick them all in Pathing until each is visited.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ACharactersDoneMapsComeBackWithItsList(bool restart)
        {
            _ = this.index.TryGet(A, out var route);
            route.Objectives.ForEach(o => o.MapId = 50);
            this.service.Update();
            this.tracker.TrackAchievement(A);
            this.onMap = 50;
            _ = this.done.Add((A, 50));
            this.AWhile();
            this.AssertOn();

            this.onMap = 15;
            this.Play("Alt");
            this.AWhile();
            Assert.Empty(this.parts.DoneMaps);

            if (restart)
            {
                this.Restart();
            }

            this.Play("Main");
            this.AWhile();
            Assert.Equal(new[] { 50 }, this.parts.DoneMaps[A]);
            this.AssertOn();

            this.done.Clear();
            this.onMap = 50;
            this.AWhile();
            this.AssertOn("r.a");
        }

        private void AWhile()
        {
            for (var i = 0; i < 2 * RoutePartsService.LooksPerCheck; i++)
            {
                this.parts.Update();
            }
        }

        [Fact]
        public void UntrackedOnACharacterThatHadItTooItsGoneThereAsWell()
        {
            this.TwoCharactersAndOneForAll();
            this.Play("Main");
            this.tracker.TrackAchievement(B);
            this.service.SetForAll(B, true);
            this.Play("Alt");
            this.tracker.RemoveAchievement(B);
            this.Play("Main");
            this.Play("Alt");
            this.AssertTracked(Weekly);
        }

        [Fact]
        public void UntrackAllEmptiesTheCurrentCharactersListOnly()
        {
            this.TwoCharactersAndOneForAll();
            this.service.UntrackOwn();
            this.AssertTracked(Weekly);
            this.Play("Main");
            this.AssertTracked(A, Weekly);
        }

        // ---- The question ----

        [Fact]
        public void TurningItOnAsksOnce_AndNoAnswerMeansKeep()
        {
            this.tracker.TrackAchievement(A);
            this.service.Update();
            Assert.True(this.service.Asking);
            Assert.Equal(new[] { A }, this.service.Own);

            this.Play("Alt");
            Assert.False(this.service.Asking);
            this.AssertTracked();
            this.Play("Main");
            Assert.False(this.service.Asking);
            this.AssertTracked(A);
        }

        [Fact]
        public void TheAnswerIsOneOfTwo()
        {
            this.tracker.TrackAchievement(A);
            this.service.Update();
            this.service.KeepOnThisCharacter();
            Assert.False(this.service.Asking);
            Assert.Empty(this.service.ForAll);

            this.enabled = false;
            this.service.Update();
            this.enabled = true;
            this.service.Update();
            Assert.True(this.service.Asking);
            this.pathing.Sets.Clear();
            this.service.MoveAllToForAll();
            Assert.False(this.service.Asking);
            Assert.Equal(new[] { A }, this.service.ForAll);
            Assert.Empty(this.pathing.Sets);
            this.Play("Alt");
            this.AssertTracked(A);
        }

        [Fact]
        public void ItsNotAskedAboutNothing()
        {
            this.service.Update();
            Assert.False(this.service.Asking);
            this.tracker.TrackAchievement(A);
            Assert.False(this.service.Asking);

            this.enabled = false;
            this.service.Update();
            this.enabled = true;
            this.service.Update();
            Assert.True(this.service.Asking);
            this.tracker.RemoveAchievement(A);
            this.tracker.TrackAchievement(B);
            Assert.False(this.service.Asking);
        }

        // ---- Off and on, and the file ----

        [Fact]
        public void OffItsPartOfTheOneList_AndRemembered()
        {
            this.TwoCharactersAndOneForAll();
            this.enabled = false;
            this.service.Update();
            this.AssertTracked(B, Weekly);
            Assert.False(this.service.IsForAll(Weekly));
            this.service.SetForAll(B, true);
            this.Restart();
            this.service.Update();
            this.AssertTracked(B, Weekly);

            this.enabled = true;
            this.service.Update();
            Assert.Equal(new[] { Weekly }, this.service.ForAll);
            this.Play("Main");
            this.AssertTracked(A, Weekly);
        }

        [Fact]
        public void UntrackedWhileOffItsNotForAllAnyMore()
        {
            this.TwoCharactersAndOneForAll();
            this.enabled = false;
            this.service.Update();
            this.service.UntrackOwn();
            this.AssertTracked();
            this.enabled = true;
            this.service.Update();
            Assert.Empty(this.service.ForAll);
            this.Play("Main");
            this.AssertTracked(A);
        }

        [Fact]
        public void ClosedOnOneCharacterAndStartedOnAnother()
        {
            this.TwoCharactersAndOneForAll();
            this.Restart();
            this.Play("Main");
            this.AssertTracked(A, Weekly);
            Assert.False(this.service.Asking);
            this.hunt.SettleLastSession();
            this.AssertOn("r.a", "r.w");
            this.Play("Alt");
            this.AssertTracked(B, Weekly);
        }

        [Fact]
        public void WhatIsntTrackedIsntForAll()
        {
            this.Start(new Storage { TrackedAchievements = { A }, ForAll = new List<int> { A, A, B }, LiveCharacter = "Main" });
            Assert.Equal(new[] { A }, this.service.ForAll);
        }

        [Fact]
        public void AnOutsideEditGoesWhereItWasMade()
        {
            this.TwoCharactersAndOneForAll();

            // Written while Main was on, before B and Weekly changed; 7 is new for all, and 8 new on Main.
            this.service.Merge("Main", new[] { A, Weekly, 7, 8 }, new[] { Weekly, 7 });
            this.AssertTracked(B, Weekly, 7);
            Assert.Equal(new[] { Weekly, 7 }, this.service.ForAll);
            this.Play("Main");
            this.AssertTracked(A, 8, Weekly, 7);

            // Moved to Main since the file was written: it stays there.
            this.service.SetForAll(Weekly, false);
            this.service.Merge("Main", new[] { A, 8, Weekly, 7 }, new[] { Weekly, 7 });
            Assert.Equal(new[] { 7 }, this.service.ForAll);
            this.Play("Alt");
            this.service.Merge("Main", new[] { A, 8, Weekly, 7 }, new[] { Weekly, 7 });
            this.AssertTracked(B, 7);
        }

        // 0.25.0: a card's two eyes. At most one is lit; the unlit one tracks it there or moves it, the lit one untracks.
        [Fact]
        public void TheTwoEyesTrackMoveAndUntrack()
        {
            this.service.Update();
            Assert.Equal(TrackedOn.Nothing, this.service.Where(A));

            this.service.ClickEye(A, all: true);
            Assert.Equal(TrackedOn.AllCharacters, this.service.Where(A));
            this.service.ClickEye(A, all: false);
            Assert.Equal(TrackedOn.ThisCharacter, this.service.Where(A));
            this.service.ClickEye(A, all: true);
            Assert.Equal(TrackedOn.AllCharacters, this.service.Where(A));
            this.Play("Alt");
            Assert.Equal(TrackedOn.AllCharacters, this.service.Where(A));

            // Off every character.
            this.service.ClickEye(A, all: true);
            Assert.Equal(TrackedOn.Nothing, this.service.Where(A));
            this.Play("Main");
            this.AssertTracked();

            this.service.ClickEye(B, all: false);
            Assert.Equal(TrackedOn.ThisCharacter, this.service.Where(B));
            this.service.ClickEye(B, all: false);
            Assert.Equal(TrackedOn.Nothing, this.service.Where(B));
        }

        [Fact]
        public void TheMenuTracksWhatIsntTrackedAndNeverUntracks()
        {
            this.service.Update();
            this.service.Track(A, all: true);
            this.service.Track(A, all: true);
            Assert.Equal(TrackedOn.AllCharacters, this.service.Where(A));
            this.service.Track(A, all: false);
            this.service.Track(B, all: false);
            Assert.Equal(TrackedOn.ThisCharacter, this.service.Where(A));
            Assert.Equal(TrackedOn.ThisCharacter, this.service.Where(B));
        }

        // The one eye that's left is the one list.
        [Fact]
        public void WithTheSettingOffThereIsOneListAndOneEye()
        {
            this.service.Update();
            this.service.ClickEye(A, all: true);
            this.enabled = false;
            this.service.Update();
            Assert.Equal(TrackedOn.ThisCharacter, this.service.Where(A));
            this.service.ClickEye(A, all: false);
            Assert.Equal(TrackedOn.Nothing, this.service.Where(A));
        }

        [Fact]
        public void ALongListIsSwitchedAndMergedWhole()
        {
            var many = Enumerable.Range(1000, 120).ToArray();
            this.TwoCharactersAndOneForAll();
            this.service.Merge("Alt", many.Concat(new[] { B, Weekly }).ToArray(), new[] { Weekly });
            Assert.Equal(122, this.tracker.ActiveAchievements.Count);
            this.Play("Main");
            this.AssertTracked(A, Weekly);
            this.Play("Alt");
            Assert.Equal(122, this.tracker.ActiveAchievements.Count);
        }

        // ---- 0.28.0: off on one character and on again, the table in docs/PROFILES-PAGE-DESIGN.md ----

        private void Off()
        {
            this.enabled = false;
            this.service.Update();
        }

        private void On(string character)
        {
            this.enabled = true;
            this.Play(character);
        }

        // Closed and started again, as the file is now or as a version before 0.28.0 wrote it.
        private void Restart(bool olderFile)
        {
            var saved = JsonSerializer.Deserialize<Storage>(this.Save());
            saved.TurnedOffOn = olderFile ? null : saved.TurnedOffOn;
            this.Start(saved);
        }

        // Main has A, with its route shown by hand while Pack items is Off, and Alt has B and Shown. Main is on.
        private void TwoListsOnMain()
        {
            this.service.Update();
            this.Play("Alt");
            this.tracker.TrackAchievement(B);
            this.tracker.TrackAchievement(Shown);
            this.parts.Replace(new Dictionary<int, RouteParts> { [B] = RouteParts.PathsOnly, [Shown] = RouteParts.PathsOnly });
            this.Play("Main");
            this.tracker.TrackAchievement(A);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void OffOnOneAndOnAgainOnAnother_ItsListIsAdded(bool restart, bool olderFile)
        {
            this.TwoListsOnMain();
            this.Off();
            this.Play("Alt");
            this.AssertTracked(A);

            // Shown is tracked for everyone meanwhile, with another choice: that one is newer.
            this.tracker.TrackAchievement(Shown);
            this.parts.Replace(new Dictionary<int, RouteParts> { [Shown] = RouteParts.PointsOnly });

            if (restart)
            {
                this.Restart(olderFile);
            }

            this.On("Alt");
            this.AssertTracked(A, B, Shown);
            Assert.Equal(RouteParts.PathsOnly, this.parts.Choices[B]);
            Assert.Equal(RouteParts.PointsOnly, this.parts.Choices[Shown]);
            Assert.True(this.service.Asking);
            Assert.Null(this.service.TurnedOffOn);
            this.hunt.SettleLastSession();
            this.AssertOn("r.a", "r.b", "r.shown");

            // Main has what it had, and Alt keeps the sum.
            this.Play("Main");
            this.AssertTracked(A);
            this.Play("Alt");
            this.AssertTracked(A, B, Shown);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void OffAndOnAgainOnTheSameOne_WhatsTrackedNowIsItsList(bool restart)
        {
            this.TwoListsOnMain();
            this.tracker.TrackAchievement(Weekly);
            this.Off();
            this.tracker.RemoveAchievement(A);

            if (restart)
            {
                this.Restart(olderFile: false);
            }

            this.On("Main");
            this.AssertTracked(Weekly);
            this.Play("Alt");
            this.AssertTracked(B, Shown);
            this.Play("Main");
            this.AssertTracked(Weekly);
        }

        // A file from before 0.28.0 doesn't say where it was turned off, so nothing is taken for untracked.
        [Fact]
        public void OffAndOnAgainOnTheSameOne_WithAnOlderFileTheListsAreAdded()
        {
            this.TwoListsOnMain();
            this.tracker.TrackAchievement(Weekly);
            this.Off();
            this.tracker.RemoveAchievement(A);
            this.Restart(olderFile: true);
            this.On("Main");
            this.AssertTracked(A, Weekly);
        }

        [Fact]
        public void UntrackedWhileOff_ACharacterThatHadItToo_StillHasIt()
        {
            this.TwoListsOnMain();
            this.tracker.TrackAchievement(B);
            this.Off();
            this.tracker.RemoveAchievement(B);
            this.On("Alt");
            this.AssertTracked(A, B, Shown);
        }

        [Fact]
        public void OnAgainOnACharacterWispHasntSeen_ItTakesWhatsThere()
        {
            this.TwoListsOnMain();
            this.Off();
            this.On("New");
            this.AssertTracked(A);
            this.Play("Alt");
            this.AssertTracked(B, Shown);
        }

        // Turned on at character select: the first character played is the one it's on again for.
        [Fact]
        public void OnAgainAtCharacterSelect_WaitsForTheCharacter()
        {
            this.TwoListsOnMain();
            this.Off();
            this.On(null);
            this.AssertTracked(A);
            Assert.True(this.service.IsWaiting);
            Assert.Equal("Main", this.service.TurnedOffOn);
            this.Restart(olderFile: false);
            this.Play("Alt");
            this.AssertTracked(A, B, Shown);
        }

        [Fact]
        public void OffAndOnAgain_RoutesShownByHandComeBackToo()
        {
            this.mode = PackItemsMode.Off;
            this.service.Update();
            this.hunt.Peek(A);
            this.Play("Alt");
            this.hunt.Peek(Shown);
            this.Play("Main");
            this.Off();
            this.On("Alt");
            Assert.Equal(new[] { A, Shown }, this.hunt.RevealedIds.OrderBy(x => x));
            this.AssertOn("r.a", "r.shown");
            this.Play("Main");
            this.AssertOn("r.a");
        }

        // What Alt had of its own among the "for all" items stays apart, and isn't shown twice.
        [Fact]
        public void OffAndOnAgain_OwnCopiesStayApart()
        {
            this.TwoListsOnMain();
            this.tracker.TrackAchievement(B);
            this.service.SetForAll(B, true);
            this.Off();
            this.On("Alt");
            this.AssertTracked(A, B, Shown);
            Assert.Equal(new[] { B }, this.service.ForAll);
            Assert.Equal(new[] { A, Shown }, this.service.Own.OrderBy(x => x));
            Assert.Equal(new[] { B }, this.service.Snapshot()["Alt"].Tracked);
        }

        [Fact]
        public void OwnCopiesKeepTheirDoneMaps()
        {
            _ = this.index.TryGet(B, out var route);
            route.Objectives.ForEach(o => o.MapId = 50);
            this.TwoListsOnMain();
            this.Play("Alt");
            this.tracker.TrackAchievement(B);
            this.onMap = 50;
            _ = this.done.Add((B, 50));
            this.AWhile();
            this.onMap = 15;
            this.Play("Main");
            this.tracker.TrackAchievement(B);
            this.service.SetForAll(B, true);
            this.Play("Alt");
            this.Play("Main");
            Assert.Equal(new[] { B }, this.service.Snapshot()["Alt"].Tracked.Where(id => id == B));
            Assert.Equal(new[] { 50 }, this.service.Snapshot()["Alt"].DoneMaps[B]);
        }

        // The setting and the list are saved in two files, and Blish can stop between them. enabled is what the settings say at the
        // next start; the list was saved before or after the box was clicked.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ACrashBetweenTheTwoFilesLosesNothing(bool turningOn)
        {
            this.TwoListsOnMain();

            if (turningOn)
            {
                this.Off();
            }

            var before = this.Save();
            this.enabled = turningOn;
            this.Play("Alt");
            this.Start(JsonSerializer.Deserialize<Storage>(before));
            this.Play("Alt");

            if (!turningOn)
            {
                this.AssertTracked(A);
                Assert.Equal(new[] { B, Shown }, this.service.Snapshot()["Alt"].Tracked);
                this.On("Alt");
            }

            this.AssertTracked(A, B, Shown);
            this.Play("Main");
            this.AssertTracked(A);
        }

        [Fact]
        public void TheFileSaysWhereItWasTurnedOff_AndAnOlderWispCanReadIt()
        {
            this.TwoListsOnMain();
            Assert.Null(JsonDocument.Parse(this.Save()).RootElement.GetProperty("TurnedOffOn").GetString());
            this.Off();
            var saved = JsonDocument.Parse(this.Save()).RootElement;
            Assert.Equal("Main", saved.GetProperty("TurnedOffOn").GetString());

            // Everything an older version reads is where it was: the one list, no live character, and both lists by name.
            Assert.Equal(JsonValueKind.Null, saved.GetProperty("LiveCharacter").ValueKind);
            Assert.Equal(new[] { A }, saved.GetProperty("TrackedAchievements").EnumerateArray().Select(e => e.GetInt32()));
            Assert.Equal(new[] { "Alt", "Main" }, saved.GetProperty("Characters").EnumerateObject().Select(p => p.Name).OrderBy(n => n));
        }

        // Written by 0.20.2's own Storage class: no Characters, HandShown, ForAll or NotesSeen.
        private const string From0202 = @"{""ManualCompletedAchievements"":{""335"":[0,4]},""TrackedAchievements"":[1,2,335],""HiddenAchievements"":[77],""SnoozedAchievements"":{""78"":""2026-12-24T00:00:00Z""},""HuntEnabledNamespaces"":{""1"":[""r.a""]},""PackItemsRevealed"":{""4"":[""r.shown""]},""RouteParts"":{""2"":2},""DismissedPins"":{""335"":[{""MapId"":15,""X"":1.5,""Z"":2.5}]},""StoryCharacters"":{""Main"":{""PinnedStoryId"":3,""DetectedStoryId"":null,""DetectedReason"":null,""SeenQuestIds"":null,""CreatedUtc"":null}},""TrackWindowLocationX"":10,""TrackWindowLocationY"":20,""TrackWindowLocationXFraction"":0.1,""TrackWindowLocationYFraction"":0.2,""TrackWindowWidthFraction"":0.15,""TrackWindowHeightFraction"":0.4,""InspectorXFraction"":-1,""InspectorYFraction"":-1,""InspectorWidthFraction"":-1,""InspectorHeightFraction"":-1,""OverviewXFraction"":-1,""OverviewYFraction"":-1,""OverviewWidthFraction"":-1,""OverviewHeightFraction"":-1,""ShowTrackWindow"":true,""TrackWindowCompactWidth"":300,""TrackWindowCompactHeight"":400,""OverviewWindowWidth"":913,""OverviewWindowHeight"":691}";

        [Fact]
        public void AFileFrom0202LoadsWithNothingLostAndNothingTurnedOn()
        {
            this.TurnOn("r.a", "r.shown");
            this.enabled = false; // the setting's default
            var saved = JsonSerializer.Deserialize<Storage>(From0202);
            this.Start(saved);
            this.Play("Main");
            this.Play("Alt");

            Assert.Equal(new[] { 1, 2, 335 }, this.tracker.ActiveAchievements);
            Assert.Equal(new[] { Shown }, this.hunt.RevealedIds);
            Assert.Equal(RouteParts.PathsOnly, this.parts.Choices[2]);
            Assert.Equal(new[] { 0, 4 }, saved.ManualCompletedAchievements[335]);
            Assert.Equal(15, saved.DismissedPins[335].Single().MapId);
            Assert.Equal(3, saved.StoryCharacters["Main"].PinnedStoryId);
            Assert.Equal(new[] { 77 }, saved.HiddenAchievements);
            Assert.True(saved.SnoozedAchievements.ContainsKey(78));
            Assert.True(saved.ShowTrackWindow);

            Assert.False(this.service.IsOn);
            Assert.False(this.service.Asking);
            Assert.Empty(this.service.ForAll);
            Assert.Empty(this.service.Snapshot());
            Assert.False(saved.AllCharactersFolded);
            Assert.NotEmpty(WhatsNew.Unseen(saved.NotesSeen));

            // Turned on after that, the list stays with the character.
            this.enabled = true;
            this.service.Update();
            Assert.True(this.service.Asking);
            Assert.Equal(new[] { 1, 2, 335 }, this.service.Own);
            this.Play("Main");
            this.AssertTracked();
            this.Play("Alt");
            this.AssertTracked(1, 2, 335);
            Assert.Equal(new[] { Shown }, this.hunt.RevealedIds);
        }

        [Fact]
        public void AFileFrom0230LoadsAsItIs()
        {
            this.Start(JsonSerializer.Deserialize<Storage>(@"{""TrackedAchievements"":[1],""HandShown"":[],""LiveCharacter"":""Main"",""Characters"":{""Alt"":{""Tracked"":[2],""RouteParts"":{},""Revealed"":[4]}},""NotesSeen"":""0.22.0""}"));
            this.Play("Main");
            Assert.False(this.service.Asking);
            Assert.Empty(this.service.ForAll);
            this.AssertTracked(A);
            this.Play("Alt");
            this.AssertTracked(B);
            Assert.True(this.hunt.IsRevealed(Shown));
        }

        private void TurnOn(params string[] namespaces) => this.pathing.Inactive.ExceptWith(namespaces);
    }
}
