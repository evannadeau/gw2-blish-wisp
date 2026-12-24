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
            this.hunt.Hide(Shown);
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
            Assert.Equal(RouteParts.PathsOnly, this.parts.Choices[A]);
            this.tracker.RemoveAchievement(A);
            this.tracker.TrackAchievement(A);
            Assert.Empty(this.parts.Choices);

            this.Play("Main");
            Assert.Equal(RouteParts.PathsOnly, this.parts.Choices[A]);
            this.Play("Alt");
            Assert.Empty(this.parts.Choices);
        }

        [Fact]
        public void ANewCharacterStartsWithACopy()
        {
            this.service.Update();
            this.tracker.TrackAchievement(A);
            this.pathing.Sets.Clear();

            this.Play("New");
            Assert.Equal(new[] { A }, this.tracker.ActiveAchievements);
            Assert.Empty(this.pathing.Sets);

            this.tracker.TrackAchievement(B);
            this.Play("Main");
            Assert.Equal(new[] { A }, this.tracker.ActiveAchievements);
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

            // On again while on Main: it takes what's there now, and Alt returns to what it had.
            this.tracker.RemoveAchievement(B);
            this.enabled = true;
            this.service.Update();
            Assert.Equal(new[] { Shared }, this.tracker.ActiveAchievements);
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
    }
}
