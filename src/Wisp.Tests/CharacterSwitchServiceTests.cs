using System.Collections.Generic;
using System.Linq;
using Wisp.Models;
using Wisp.Models.Persistence;
using Wisp.Services;
using Wisp.Tests.Fakes;
using Xunit;

namespace Wisp.Tests
{
    public class CharacterSwitchServiceTests
    {
        private const int A = 1;
        private const int B = 2;
        private const int Shared = 3;
        private const int Shown = 4;

        private readonly FakePathingBridge pathing = new FakePathingBridge();
        private readonly FakePackIndex index = new FakePackIndex();
        private readonly FakeTracker tracker = new FakeTracker();
        private readonly FakeMap map = new FakeMap();
        private readonly HuntService hunt;
        private readonly RoutePartsService parts;
        private readonly CharacterSwitchService service;
        private PackItemsMode mode = PackItemsMode.Tracked;
        private bool enabled = true;
        private string name = "Main";
        private int changes;

        public CharacterSwitchServiceTests()
        {
            // A and Shared both need r.common; Shown is only ever shown by hand.
            this.index.Add(A, "r.a", "r.common");
            this.index.Add(B, "r.b");
            this.index.Add(Shared, "r.common");
            this.index.Add(Shown, "r.shown");
            this.pathing.Inactive.UnionWith(new[] { "r.a", "r.b", "r.common", "r.shown" });
            this.hunt = new HuntService(this.pathing, this.index, this.tracker, this.map, () => this.mode, null, null);
            this.parts = new RoutePartsService(this.pathing, this.hunt, this.index, this.tracker, () => RouteParts.PointsOnly);
            this.service = this.Create();
        }

        private CharacterSwitchService Create()
        {
            var created = new CharacterSwitchService(this.tracker, this.hunt, this.parts, () => this.enabled, () => this.name, null);
            created.Changed += () => this.changes++;
            return created;
        }

        private void Play(string character)
        {
            this.name = character;
            this.service.Update();
        }

        private void AssertOn(params string[] on)
            => Assert.Equal(on.OrderBy(x => x), new[] { "r.a", "r.b", "r.common", "r.shown" }.Where(this.pathing.IsOn));

        // Main: A tracked, and Shown by hand. Alt: B and Shared.
        private void TwoCharacters()
        {
            this.service.Update();
            this.tracker.TrackAchievement(A);
            this.hunt.Peek(Shown);
            this.Play("Alt");
            this.tracker.Replace(new[] { B, Shared });
        }

        [Fact]
        public void EachCharacterGetsItsListAndRoutesBack()
        {
            this.TwoCharacters();
            this.AssertOn("r.b", "r.common");

            this.Play("Main");
            Assert.Equal(new[] { A }, this.tracker.ActiveAchievements);
            Assert.True(this.hunt.IsRevealed(Shown));
            this.AssertOn("r.a", "r.common", "r.shown");

            this.Play("Alt");
            Assert.Equal(new[] { B, Shared }, this.tracker.ActiveAchievements);
            Assert.False(this.hunt.IsRevealed(Shown));
            this.AssertOn("r.b", "r.common");
        }

        [Fact]
        public void PointsAndPathsChoicesFollowTheCharacter()
        {
            this.service.Update();
            this.tracker.TrackAchievement(A);
            this.parts.Replace(new Dictionary<int, RouteParts> { [A] = RouteParts.PathsOnly });

            this.Play("Alt");
            this.tracker.TrackAchievement(A);
            Assert.Empty(this.parts.Choices);

            this.Play("Main");
            Assert.Equal(RouteParts.PathsOnly, this.parts.Choices[A]);
            this.Play("Alt");
            Assert.Empty(this.parts.Choices);
        }

        [Fact]
        public void ANewCharacterStartsWithNothing()
        {
            this.service.Update();
            this.tracker.TrackAchievement(A);
            this.hunt.Peek(Shown);

            this.Play("New");
            Assert.Empty(this.tracker.ActiveAchievements);
            this.AssertOn();

            this.tracker.TrackAchievement(B);
            this.Play("Main");
            Assert.Equal(new[] { A }, this.tracker.ActiveAchievements);
        }

        // The line on the Profiles page that says the other characters' lists come back.
        [Fact]
        public void TurnedOff_OthersWithAListComeBack()
        {
            this.TwoCharacters();
            Assert.False(this.service.OthersComeBack);

            this.enabled = false;
            this.service.Update();
            Assert.True(this.service.OthersComeBack);

            // Also after a restart, and until it's on again.
            var saved = this.service.Snapshot();
            var restarted = this.Create();
            restarted.Load(null, saved, false, null, this.service.TurnedOffOn);
            Assert.True(restarted.OthersComeBack);

            this.enabled = true;
            Assert.False(this.service.OthersComeBack);
            this.service.Update();
            Assert.False(this.service.OthersComeBack);
        }

        [Fact]
        public void NeverTurnedOn_NothingComesBack()
        {
            this.enabled = false;
            this.service.Update();
            this.tracker.TrackAchievement(A);
            Assert.False(this.service.OthersComeBack);
        }

        // Its list is the one everyone has now.
        [Fact]
        public void TurnedOffWithOneCharacter_NothingComesBack()
        {
            this.service.Update();
            this.tracker.TrackAchievement(A);
            this.enabled = false;
            this.service.Update();
            Assert.False(this.service.OthersComeBack);
        }

        [Fact]
        public void TurnedOffWhenTheOthersListIsEmpty_NothingComesBack()
        {
            this.service.Update();
            this.Play("Alt");
            this.tracker.TrackAchievement(A);
            this.enabled = false;
            this.service.Update();
            Assert.False(this.service.OthersComeBack);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        public void NoCharacterChangesNothing(string none)
        {
            this.TwoCharacters();
            this.changes = 0;
            this.Play(none);
            Assert.Equal("Alt", this.service.LiveCharacter);
            Assert.Equal(new[] { B, Shared }, this.tracker.ActiveAchievements);
            this.Play("Alt");
            Assert.Equal(0, this.changes);
        }

        [Fact]
        public void OffIsAsBefore()
        {
            this.enabled = false;
            this.service.Update();
            this.tracker.TrackAchievement(A);
            this.Play("Alt");
            Assert.Equal(new[] { A }, this.tracker.ActiveAchievements);
            Assert.Null(this.service.LiveCharacter);
            Assert.Empty(this.service.Snapshot());
            Assert.Equal(0, this.changes);
        }

        [Fact]
        public void TurnedOffTheListIsSharedAndTurnedOnAgainTheOthersComeBack()
        {
            this.TwoCharacters();
            this.enabled = false;
            this.service.Update();
            Assert.Equal(new[] { "Alt", "Main" }, this.service.Snapshot().Keys.OrderBy(k => k));

            this.Play("Main");
            Assert.Equal(new[] { B, Shared }, this.tracker.ActiveAchievements);

            // On again while on Main: its own list and route are added to what's there now, and Alt returns to what it had.
            this.tracker.RemoveAchievement(B);
            this.enabled = true;
            this.service.Update();
            Assert.Equal(new[] { Shared, A }, this.tracker.ActiveAchievements);
            this.AssertOn("r.a", "r.common", "r.shown");
            this.Play("Alt");
            Assert.Equal(new[] { B, Shared }, this.tracker.ActiveAchievements);
        }

        [Fact]
        public void ClosedOnOneCharacterAndStartedOnAnother()
        {
            this.TwoCharacters();
            var restarted = this.Create();
            restarted.Load(this.service.LiveCharacter, this.service.Snapshot(), forgetRevealed: false);
            this.name = "Main";
            restarted.Update();

            Assert.Equal(new[] { A }, this.tracker.ActiveAchievements);
            Assert.True(this.hunt.IsRevealed(Shown));
            Assert.Equal(new[] { B, Shared }, restarted.Snapshot()["Alt"].Tracked);
            Assert.DoesNotContain("Main", restarted.Snapshot().Keys);
        }

        [Fact]
        public void RoutesShownByHandDontOutliveARestartWithRevertOn()
        {
            this.TwoCharacters();
            var restarted = this.Create();
            restarted.Load("Alt", this.service.Snapshot(), forgetRevealed: true);
            this.name = "Main";
            restarted.Update();
            Assert.False(this.hunt.IsRevealed(Shown));
        }

        [Fact]
        public void AnOlderOrDamagedFileLoads()
        {
            this.service.Load(null, null, forgetRevealed: false);
            this.service.Load("", new Dictionary<string, CharacterList> { ["X"] = null, ["Y"] = new CharacterList { Tracked = null, RouteParts = null, Revealed = null } }, forgetRevealed: true);
            Assert.Null(this.service.LiveCharacter);
            Assert.Empty(this.service.Snapshot()["Y"].Tracked);
        }

        // Logging in to a character loads a map, so Pathing is nearly always loading when the name changes.
        [Fact]
        public void WhilePathingLoadsTheListSwitchesAndTheRoutesFollow()
        {
            this.TwoCharacters();
            this.pathing.Sets.Clear();
            this.pathing.IsLoading = true;
            this.Play("Main");
            this.hunt.SettleLastSession();
            Assert.Equal(new[] { A }, this.tracker.ActiveAchievements);
            Assert.Empty(this.pathing.Sets);

            // And on again before it's done: what was owed isn't lost or shown for the wrong character.
            this.Play("Alt");
            this.Play("Main");
            Assert.Empty(this.pathing.Sets);

            this.pathing.IsLoading = false;
            this.hunt.SettleLastSession();
            this.AssertOn("r.a", "r.common", "r.shown");

            this.Play("Alt");
            this.AssertOn("r.b", "r.common");
        }

        [Fact]
        public void WithoutPathingTheListStillSwitches()
        {
            this.TwoCharacters();
            this.pathing.Available = false;
            this.Play("Main");
            Assert.Equal(new[] { A }, this.tracker.ActiveAchievements);

            this.pathing.Available = true;
            this.map.Change();
            this.hunt.SettleLastSession();
            this.AssertOn("r.a", "r.common", "r.shown");
        }

        [Fact]
        public void WhatThePlayerHadOnStaysOn()
        {
            _ = this.pathing.Inactive.Remove("r.a");
            this.TwoCharacters();
            this.Play("Main");
            this.Play("Alt");
            Assert.True(this.pathing.IsOn("r.a"));
        }

        // What a save holds, loaded by the next start: the services are new, Pathing keeps its state.
        private (HuntService Hunt, FakeTracker Tracker, CharacterSwitchService Service) Restart(string character)
        {
            var tracker2 = new FakeTracker();
            this.tracker.ActiveAchievements.ToList().ForEach(tracker2.Restore);
            var hunt2 = new HuntService(this.pathing, this.index, tracker2, this.map, () => this.mode, null, null);
            hunt2.Load(this.hunt.HuntEnabledNamespaces, this.hunt.PackItemsRevealed, false, this.hunt.RevealedIds.ToList());
            var parts2 = new RoutePartsService(this.pathing, hunt2, this.index, tracker2, () => RouteParts.PointsOnly);
            parts2.Load(this.parts.Choices);
            var service2 = new CharacterSwitchService(tracker2, hunt2, parts2, () => true, () => this.name, null);
            service2.Load(this.service.LiveCharacter, this.service.Snapshot(), forgetRevealed: false);
            this.hunt.Dispose();
            this.name = character;
            service2.Update();
            return (hunt2, tracker2, service2);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ClosedBeforePathingCaughtUpNothingIsLostOrMoved(bool available)
        {
            this.TwoCharacters();
            this.pathing.IsLoading = available;
            this.pathing.Available = available;
            this.Play("Main");
            Assert.Equal(new[] { Shown }, this.hunt.RevealedIds);

            this.pathing.IsLoading = false;
            this.pathing.Available = true;
            var next = this.Restart("Main");
            next.Hunt.SettleLastSession();
            this.map.Change();
            next.Hunt.SettleLastSession();
            Assert.Equal(new[] { Shown }, next.Hunt.RevealedIds);
            this.AssertOn("r.a", "r.common", "r.shown");
        }

        // At character select, just after Blish starts, Pathing answers but has no categories yet.
        [Fact]
        public void BeforePathingHasItsCategoriesRoutesWait()
        {
            this.TwoCharacters();
            this.pathing.TreeReady = false;
            this.Play("Main");
            this.hunt.SettleLastSession();
            var next = this.Restart("Main");
            next.Hunt.SettleLastSession();
            this.map.Change();
            Assert.False(this.pathing.IsOn("r.shown"));
            Assert.Equal(new[] { Shown }, next.Hunt.RevealedIds);

            this.pathing.TreeReady = true;
            next.Hunt.SettleLastSession();
            Assert.True(next.Hunt.IsRevealed(Shown));
            this.AssertOn("r.a", "r.common", "r.shown");
        }

        [Fact]
        public void ASwitchBeforePathingHasItsCategoriesShowsTheRoutesLater()
        {
            this.TwoCharacters();
            this.pathing.TreeReady = false;
            this.Play("Main");
            this.hunt.SettleLastSession();
            this.pathing.TreeReady = true;
            this.hunt.SettleLastSession();
            this.AssertOn("r.a", "r.common", "r.shown");
        }

        [Fact]
        public void AHideStillOwedAtTheCloseStaysHidden()
        {
            // Back on Alt, whose list has nothing shown by hand, while Main's Shown can't be turned off yet.
            this.TwoCharacters();
            this.Play("Main");
            this.pathing.IsLoading = true;
            this.Play("Alt");
            Assert.True(this.pathing.IsOn("r.shown"));

            var next = this.Restart("Alt");
            Assert.Empty(next.Hunt.RevealedIds);
            Assert.Equal(new[] { Shown }, next.Service.Snapshot()["Main"].Revealed);

            this.pathing.IsLoading = false;
            next.Hunt.SettleLastSession();
            this.AssertOn("r.b", "r.common");
        }

        [Fact]
        public void AnOutsideEditGoesToTheCharacterItWasMadeFor()
        {
            this.TwoCharacters();
            this.service.Merge("Main", new[] { A, B }, null);
            Assert.Equal(new[] { B, Shared }, this.tracker.ActiveAchievements);
            this.service.Merge("Alt", new[] { B, Shared, Shown }, null);
            Assert.Equal(new[] { B, Shared, Shown }, this.tracker.ActiveAchievements);
            this.Play("Main");
            Assert.Equal(new[] { A, B }, this.tracker.ActiveAchievements);
        }

        [Fact]
        public void AListenerThatThrowsDoesntCostAnyoneTheirList()
        {
            this.TwoCharacters();
            this.tracker.AchievementTracked += _ => throw new System.InvalidOperationException();
            this.tracker.AchievementUntracked += _ => throw new System.InvalidOperationException();
            this.parts.Changed += () => throw new System.InvalidOperationException();
            this.hunt.RevealsChanged += () => throw new System.InvalidOperationException();

            this.Play("Main");
            this.service.Update();
            Assert.Equal(new[] { A }, this.tracker.ActiveAchievements);
            Assert.Equal(new[] { Shown }, this.hunt.RevealedIds);
            this.Play("Alt");
            Assert.Equal(new[] { B, Shared }, this.tracker.ActiveAchievements);
            this.AssertOn("r.b", "r.common");
        }

        [Fact]
        public void LeaveAloneKeepsTheRoutesShownByHandForLater()
        {
            this.TwoCharacters();
            this.mode = PackItemsMode.LeaveAlone;
            this.hunt.ModeChanged(PackItemsMode.Tracked, PackItemsMode.LeaveAlone);
            this.Play("Main");
            this.hunt.SettleLastSession();
            Assert.False(this.pathing.IsOn("r.shown"));
            this.Play("Alt");
            Assert.Equal(new[] { Shown }, this.service.Snapshot()["Main"].Revealed);
        }

        [Fact]
        public void LeaveAloneSwitchesTheListAndNeverTouchesPathing()
        {
            this.mode = PackItemsMode.LeaveAlone;
            this.TwoCharacters();
            this.Play("Main");
            this.Play("Alt");
            this.hunt.SettleLastSession();
            Assert.Empty(this.pathing.Sets);
            Assert.Equal(new[] { B, Shared }, this.tracker.ActiveAchievements);
        }

        // 0.31.0: for the usage stats.
        [Fact]
        public void AClickOnEitherEyeSaysSo()
        {
            var used = new List<UsageAction>();
            this.service.Used += used.Add;
            this.service.ClickEye(A, all: false);
            this.service.ClickEye(A, all: true);
            this.service.Track(B, all: false);
            Assert.Equal(new[] { UsageAction.CardEye, UsageAction.CardEye }, used);
        }
    }
}
