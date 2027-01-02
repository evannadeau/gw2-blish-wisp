using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Wisp.Models.Persistence;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    // 1.1.0: another account logged in with Blish open.
    public class ProgressOwnerTests
    {
        private const string A = "aaaa";
        private const string B = "bbbb";

        private static readonly Func<int, bool> OneWasDone = id => id == 1;

        [Fact]
        public void ANewKeyIsOneQuestion_WhoseItIs()
        {
            var owner = new ProgressOwner();
            Assert.False(owner.KeyKnown);
            Assert.Equal(WhoseProgress.Same, owner.Answered(owner.NewKey(), A));
            Assert.True(owner.KeyKnown);
            Assert.False(ProgressRule.MustFetch(ProgressSource.Account, false, owner.KeyKnown));

            // Renewed: asked whose it is, and that's all.
            var renewed = owner.NewKey();
            Assert.True(ProgressRule.MustFetch(ProgressSource.Account, false, owner.KeyKnown));
            Assert.Equal(WhoseProgress.Same, owner.Answered(renewed, A));
            Assert.False(ProgressRule.MustFetch(ProgressSource.Account, false, owner.KeyKnown));
            Assert.Equal(0, owner.Switches);
        }

        [Fact]
        public void AnotherAccountIsNoticedOnce()
        {
            var owner = new ProgressOwner();
            _ = owner.Answered(owner.NewKey(), A);
            var key = owner.NewKey();
            Assert.Equal(WhoseProgress.Another, owner.Answered(key, B));
            Assert.Equal(WhoseProgress.Same, owner.Answered(key, B)); // the five-minute check, at the same moment
            Assert.Equal((1, true, B), (owner.Switches, owner.SeveralAccounts, owner.Account));
        }

        [Fact]
        public void AnAnswerToAnOlderKeyCountsForNothing()
        {
            var owner = new ProgressOwner();
            var old = owner.NewKey();
            _ = owner.Answered(old, A);
            _ = owner.NewKey();
            Assert.Equal(WhoseProgress.OldKey, owner.Answered(old, B));
            Assert.Equal((A, 0, false), (owner.Account, owner.Switches, owner.KeyKnown));
        }

        [Fact]
        public void SavedProgressOfAnotherAccountIsASwitchToo_AndOneWithoutAnAccountIsnt()
        {
            var owner = new ProgressOwner();
            owner.FromFile(A, false);
            Assert.Equal(WhoseProgress.Another, owner.Answered(owner.Key, B));

            // Written by 1.0.1.
            owner = new ProgressOwner();
            owner.FromFile(null, false);
            Assert.Equal(WhoseProgress.Same, owner.Answered(owner.Key, B));
        }

        [Fact]
        public void WithOneAccountNothingIsOldNews()
        {
            var owner = new ProgressOwner();
            owner.FromFile(A, false);
            _ = owner.Answered(owner.NewKey(), A);
            Assert.False(owner.OldNews(OneWasDone)(1));
            Assert.False(owner.OldNews(null)(1));
        }

        [Fact]
        public void WhatTheOtherAccountHadDoneIsOldNews()
        {
            var owner = new ProgressOwner();
            owner.FromFile(A, false);
            _ = owner.Answered(owner.NewKey(), B);
            Assert.True(owner.OldNews(null)(1));

            // The next start, still with the other one, or back on the first: what was done then is no news, the rest is.
            owner = new ProgressOwner();
            owner.FromFile(B, true);
            _ = owner.Answered(owner.NewKey(), B);
            Assert.True(owner.OldNews(OneWasDone)(1));
            Assert.False(owner.OldNews(OneWasDone)(2));
        }

        [Fact]
        public void TheAccountsIdIsntWhatsKept()
        {
            var id = Guid.NewGuid();
            var key = AccountKey.Of(id);
            Assert.Equal(key, AccountKey.Of(id));
            Assert.NotEqual(key, AccountKey.Of(Guid.NewGuid()));
            Assert.Matches("^[0-9a-f]{16}$", key);
            Assert.DoesNotContain(key, id.ToString("N"));
        }

        private static Dictionary<int, List<int>> Ticks() => new Dictionary<int, List<int>> { [1] = new List<int> { 0, 3 }, [2] = new List<int> { 1 } };

        private static (int, bool, IReadOnlyCollection<int>) Record(int id, bool done, params int[] bits) => (id, done, bits);

        [Fact]
        public void ATickGoesOnceTheApiHasTheStep()
        {
            var ticks = Ticks();
            var before = new Dictionary<int, (bool, IReadOnlyCollection<int>)> { [1] = (false, new[] { 2 }) };
            Assert.True(HandTicks.Drop(ticks, new[] { Record(1, false, 2, 3), Record(2, true) }, before, false));
            Assert.Equal(new[] { 0 }, ticks[1]);
            Assert.False(ticks.ContainsKey(2));
            Assert.False(HandTicks.Drop(ticks, new[] { Record(1, false, 2, 3), Record(2, true) }, before, false));
        }

        // One that stayed behind (Blish was killed before the save) too: with one account there's nobody else's to keep.
        [Fact]
        public void WithOneAccountEveryTickTheApiHasGoes()
        {
            var ticks = Ticks();
            var before = new Dictionary<int, (bool, IReadOnlyCollection<int>)> { [1] = (false, new[] { 3 }), [2] = (true, null) };
            Assert.True(HandTicks.Drop(ticks, new[] { Record(1, false, 3), Record(2, true) }, before, false));
            Assert.Equal(new[] { 0 }, ticks[1]);
            Assert.False(ticks.ContainsKey(2));
            Assert.False(HandTicks.Drop(ticks, new[] { Record(1, false, 3), Record(2, true) }, null, false));
        }

        [Fact]
        public void AnotherAccountsProgressDropsNoTick()
        {
            var ticks = Ticks();
            var answer = new[] { Record(1, false, 0, 3), Record(2, true) };
            Assert.False(HandTicks.Drop(ticks, answer, null, true));

            // Nor do its later answers, unless the step was done since.
            var before = new Dictionary<int, (bool, IReadOnlyCollection<int>)> { [1] = (false, new[] { 3 }), [2] = (true, null) };
            Assert.True(HandTicks.Drop(ticks, answer, before, true));
            Assert.Equal(new[] { 3 }, ticks[1]);
            Assert.Equal(new[] { 1 }, ticks[2]);
        }

        // /v2/account keeps failing, or its answer can't be read, while the progress can be had.
        [Fact]
        public void WithNoAccountKnownNothingHangsOnWhoseItIs()
        {
            var owner = new ProgressOwner();
            owner.FromFile(null, false);
            var key = owner.NewKey();
            owner.AskingFailed(key);
            Assert.True(owner.MayDoWithout);

            // As in 1.0.1: no switch, reported, saved.
            Assert.False(owner.TakeUnknown(key));
            Assert.Equal((0, false, true, (string)null), (owner.Switches, owner.Careful, owner.MaySave, owner.Account));
            Assert.False(owner.OldNews(null)(1));
            Assert.Equal(WhoseProgress.Same, owner.Answered(key, A));
            Assert.Equal((A, false), (owner.Account, owner.SeveralAccounts));
        }

        [Fact]
        public void WithAnAccountKnownItTakesFourFailures_AndANewKeyStartsOver()
        {
            var owner = new ProgressOwner();
            owner.FromFile(A, false);
            var key = owner.NewKey();
            for (var i = 0; i < 3; i++)
            {
                owner.AskingFailed(key);
                Assert.False(owner.MayDoWithout);
            }

            owner.AskingFailed(key);
            Assert.True(owner.MayDoWithout);

            _ = owner.NewKey();
            owner.AskingFailed(key);
            Assert.False(owner.MayDoWithout);
        }

        [Fact]
        public void ProgressThatCanBeAnotherAccountsIsTreatedAsSuch_AndNotSaved()
        {
            var owner = new ProgressOwner();
            owner.FromFile(A, false);
            var key = owner.NewKey();
            Assert.True(owner.TakeUnknown(key));
            Assert.False(owner.TakeUnknown(key)); // the next answer to the same key
            Assert.Equal((1, true, false, false, (string)null), (owner.Switches, owner.Careful, owner.MaySave, owner.KeyKnown, owner.Account));
            Assert.True(owner.OldNews(null)(1));

            // It was the same one after all. Nothing to take away: the progress came with this key.
            Assert.Equal(WhoseProgress.Same, owner.Answered(key, A));
            Assert.Equal((1, false, true, A, false), (owner.Switches, owner.Careful, owner.MaySave, owner.Account, owner.SeveralAccounts));
        }

        [Fact]
        public void ItWasAnotherAccountAfterAll()
        {
            var owner = new ProgressOwner();
            _ = owner.Answered(owner.NewKey(), A);
            var key = owner.NewKey();
            _ = owner.TakeUnknown(key);
            Assert.Equal(WhoseProgress.Same, owner.Answered(key, B));
            Assert.Equal((1, true, true, B), (owner.Switches, owner.SeveralAccounts, owner.MaySave, owner.Account));
        }

        // Nobody knows whose the progress of the key before was, so it isn't taken for this one's.
        [Theory]
        [InlineData(null)]
        [InlineData(A)]
        public void UnknownProgressOfAnOlderKeyGoes(string known)
        {
            var owner = new ProgressOwner();
            owner.FromFile(known, false);
            _ = owner.TakeUnknown(owner.NewKey());
            var switches = owner.Switches;
            Assert.Equal(WhoseProgress.Another, owner.Answered(owner.NewKey(), A));
            Assert.Equal((switches + 1, false, A), (owner.Switches, owner.SeveralAccounts, owner.Account));
        }

        // The API can answer before Wisp has read the Target List. A look at the empty list would note nothing as old, and the next one
        // would report it all.
        [Fact]
        public void NothingIsLookedAtBeforeTheTargetListIsLoaded()
        {
            var latch = new CompletionLatch();
            var tracked = new int[0];
            (CompletionLook Look, IReadOnlyList<int> Done, IReadOnlyList<int> StartedAgain) Look()
                => latch.Look(true, new[] { 5 }, tracked, id => id == 5, _ => false, heard: true, account: 1, oldNews: _ => true);

            Assert.Equal(CompletionLook.None, Look().Look);
            tracked = new[] { 5 };
            latch.TargetListLoaded = true;
            Assert.Equal(CompletionLook.First, Look().Look);
            Assert.Empty(Look().Done);
        }

        [Fact]
        public void AnotherAccountStartsQuietly()
        {
            var latch = new CompletionLatch { TargetListLoaded = true };
            var tracked = new[] { 1, 2, 3 };
            var finished = new HashSet<int> { 1 };
            (CompletionLook Look, IReadOnlyList<int> Done, IReadOnlyList<int> StartedAgain) Look(int account, Func<int, bool> oldNews)
                => latch.Look(true, finished, tracked, finished.Contains, _ => true, heard: true, account: account, oldNews: oldNews);

            Assert.Equal(new[] { 1 }, Look(0, _ => false).Done);

            // The other account has 2 done for years, and not 1.
            finished.Clear();
            _ = finished.Add(2);
            var first = Look(1, _ => true);
            Assert.Equal(CompletionLook.First, first.Look);
            Assert.Empty(first.Done);
            Assert.Empty(first.StartedAgain);

            // 3 is done by the player, on this account.
            _ = finished.Add(3);
            var later = Look(1, _ => true);
            Assert.Equal(CompletionLook.Later, later.Look);
            Assert.Equal(new[] { 3 }, later.Done);

            // A look at the first account's progress that was held up until now.
            Assert.Equal(CompletionLook.None, Look(0, _ => false).Look);
            Assert.Empty(Look(1, _ => true).Done);
        }

        // Nobody listens yet when the first answer comes early; old news mustn't be told at the next look instead.
        [Fact]
        public void OldNewsStaysOldWhenNobodyListened()
        {
            var latch = new CompletionLatch { TargetListLoaded = true };
            var done = new[] { 1, 2 };
            (CompletionLook Look, IReadOnlyList<int> Done, IReadOnlyList<int> StartedAgain) Look(bool heard)
                => latch.Look(true, done, done, _ => true, _ => false, heard, oldNews: id => id == 1);

            Assert.Equal(new[] { 2 }, Look(false).Done);
            Assert.Equal(new[] { 2 }, Look(true).Done);
        }

        [Fact]
        public void OnlyThisAccountsDeletedCharactersAreForgotten()
        {
            var states = new Dictionary<string, StoryCharacterState>
            {
                ["Playing"] = new StoryCharacterState { PinnedStoryId = 1 },
                ["Known"] = new StoryCharacterState { PinnedStoryId = 2, Account = A },
                ["Deleted"] = new StoryCharacterState { PinnedStoryId = 3, Account = A },
                ["On the other account"] = new StoryCharacterState { PinnedStoryId = 4, Account = B },
                ["From 1.0.1"] = new StoryCharacterState { PinnedStoryId = 5 },
            };

            var (deleted, changed) = StoryRoster.Settle(states, new[] { "Known", "Playing", "Never seen" }, A, new[] { "Playing" });
            Assert.Equal(new[] { "Deleted" }, deleted);
            Assert.True(changed);
            Assert.Equal(new[] { "From 1.0.1", "Known", "On the other account", "Playing" }, states.Keys.OrderBy(k => k, StringComparer.Ordinal));
            Assert.Equal((A, B, null), (states["Playing"].Account, states["On the other account"].Account, states["From 1.0.1"].Account));

            Assert.False(StoryRoster.Settle(states, new[] { "Known", "Playing" }, A, new[] { "Playing" }).Changed);
        }

        [Fact]
        public void TheCharacterBeingPlayedIsNeverForgotten()
        {
            var states = new Dictionary<string, StoryCharacterState> { ["Me"] = new StoryCharacterState { Account = A } };
            Assert.Empty(StoryRoster.Settle(states, new[] { "me" }, A, new[] { "Me" }).Deleted);
            Assert.Single(states);
        }

        // StoryCharacterState as 1.0.1 has it.
        private sealed class OldState
        {
            public int? PinnedStoryId { get; set; }

            public DateTime? CreatedUtc { get; set; }
        }

        [Fact]
        public void StoryPinsGoBetweenThisVersionAnd101()
        {
            var old = JsonSerializer.Deserialize<StoryCharacterState>("{\"PinnedStoryId\":7,\"DetectedStoryId\":null,\"DetectedReason\":null,\"SeenQuestIds\":[1],\"CreatedUtc\":null}");
            Assert.Equal((7, null), (old.PinnedStoryId, old.Account));

            old.Account = A;
            Assert.Equal(A, old.Clone().Account);
            Assert.Equal(7, JsonSerializer.Deserialize<OldState>(JsonSerializer.Serialize(old)).PinnedStoryId);
        }
    }
}
