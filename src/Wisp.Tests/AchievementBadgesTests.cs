using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class AchievementBadgesTests
    {
        private const string File = "{\"newest\":100,\"achievements\":{\"7\":{\"mastery\":\"Maguuma\",\"title\":\"Golden\"},\"9\":{\"item\":\"Mini Llama\"}," + Shared + "}}";

        // One point for 20, 21 and 22, and another for 23 alone.
        private const string Shared = "\"20\":{\"mastery\":\"Tyria\",\"point\":5,\"title\":\"Legacy\"},\"21\":{\"mastery\":\"Tyria\",\"point\":5},\"22\":{\"mastery\":\"Tyria\",\"point\":5},\"23\":{\"mastery\":\"Tyria\"}";

        private readonly FakeProgress progress = new FakeProgress();
        private readonly Dictionary<int, IReadOnlyList<BadgeReward>> records = new Dictionary<int, IReadOnlyList<BadgeReward>>();
        private readonly List<int> asked = new List<int>();
        private readonly List<int> askedTitles = new List<int>();
        private readonly List<string> warnings = new List<string>();
        private bool apiFails;
        private int changes;
        private DateTime now = new DateTime(2027, 1, 2, 12, 0, 0, DateTimeKind.Utc);

        private async Task<AchievementBadges> Load(string json = File)
        {
            var badges = new AchievementBadges(
                id => this.records.TryGetValue(id, out var rewards) ? rewards : null,
                ids => this.asked.AddRange(ids),
                ids =>
                {
                    this.askedTitles.AddRange(ids);
                    return this.apiFails ? throw new IOException("down") : this.Names(ids, "Title");
                },
                ids => this.Names(ids.Where(id => id != 666), "Item"),
                this.progress,
                this.warnings.Add,
                TimeSpan.Zero,
                () => this.now);
            badges.Changed += () => this.changes++;
            await badges.LoadAsync(() => new MemoryStream(Encoding.UTF8.GetBytes(json)));
            return badges;
        }

        private Task<IReadOnlyDictionary<int, string>> Names(IEnumerable<int> ids, string kind)
            => Task.FromResult((IReadOnlyDictionary<int, string>)ids.ToDictionary(id => id, id => $"<c=#aabbcc>{kind} {id}</c> "));

        private static IReadOnlyList<BadgeReward> Rewards(params BadgeReward[] rewards) => rewards;

        private static IEnumerable<string> Lines(Badges badges) => badges.Shown.Select(b => b.Tooltip);

        [Fact]
        public async Task TheFileSaysWhatAnAchievementGives()
        {
            var badges = await this.Load();

            Assert.Equal(new[] { "Mastery point: Heart of Thorns", "Title: Golden" }, Lines(badges.Of(7)));
            Assert.Equal(new[] { IconStyle.BadgeMasteryFile, IconStyle.BadgeTitleFile }, badges.Of(7).Shown.Select(b => b.Picture.File));
            Assert.Equal(new[] { "Item: Mini Llama" }, Lines(badges.Of(9)));
            Assert.Empty(badges.Of(8).Shown);
        }

        [Fact]
        public async Task WhatTheFileKnowsIsNeverAskedFor()
        {
            var badges = await this.Load();
            badges.LookUp(new[] { 7, 8, 100 });
            await badges.Idle;

            Assert.Empty(this.asked);
            Assert.False(badges.IsNewer(100));
            Assert.True(badges.IsNewer(101));
        }

        [Fact]
        public async Task ANewerOneGetsItsBadgesOnceItsRecordIsIn()
        {
            var badges = await this.Load();
            badges.LookUp(new[] { 101 });
            Assert.Equal(new[] { 101 }, this.asked);
            Assert.Empty(badges.Of(101).Shown);

            this.records[101] = Rewards(new BadgeReward("Title", 5), new BadgeReward("Item", 6), new BadgeReward("Mastery", 1, "Sky"), new BadgeReward("Coins", 0));
            badges.RecordsCame();
            await badges.Idle;

            Assert.Equal(new[] { "Mastery point: Secrets of the Obscure", "Title: Title 5", "Item: Item 6" }, Lines(badges.Of(101)));
            Assert.Equal(1, this.changes);
        }

        [Fact]
        public async Task ARecordThatWasAlreadyInIsUsedAtOnce()
        {
            var badges = await this.Load();
            this.records[101] = Rewards(new BadgeReward("Mastery", 1, "Jade"));
            badges.LookUp(new[] { 101 });
            await badges.Idle;

            Assert.Equal(new[] { "Mastery point: End of Dragons" }, Lines(badges.Of(101)));
            Assert.Empty(this.askedTitles);
        }

        [Fact]
        public async Task OnesWithoutABadgeAreAskedForOnceAndChangeNothing()
        {
            var badges = await this.Load();
            this.records[101] = Rewards();
            this.records[102] = Rewards(new BadgeReward("Item", 666));
            badges.LookUp(new[] { 101, 102 });
            await badges.Idle;
            this.asked.Clear();
            badges.LookUp(new[] { 101, 102 });
            await badges.Idle;

            Assert.Empty(badges.Of(101).Shown);
            Assert.Empty(badges.Of(102).Shown);
            Assert.Empty(this.asked);
            Assert.Equal(0, this.changes);
        }

        [Fact]
        public async Task AFailedLookUpIsTriedAgainLater()
        {
            var badges = await this.Load();
            this.records[101] = Rewards(new BadgeReward("Title", 5));
            this.apiFails = true;
            badges.LookUp(new[] { 101 });
            await badges.Idle;
            badges.LookUp(new[] { 101 });
            await badges.Idle;

            Assert.Empty(badges.Of(101).Shown);
            Assert.Single(this.askedTitles);
            Assert.Single(this.warnings);

            this.apiFails = false;
            this.now = this.now.AddMinutes(1);
            badges.LookUp(new[] { 101 });
            await badges.Idle;

            Assert.Equal(new[] { "Title: Title 5" }, Lines(badges.Of(101)));
        }

        // Else every achievement would count as newer, and the filter would ask for thousands.
        [Theory]
        [InlineData("{")]
        [InlineData("null")]
        public async Task WithoutTheFileThereAreNoBadgesAndNothingIsAskedFor(string json)
        {
            var badges = await this.Load(json);
            badges.LookUp(new[] { 7, 99999 });
            await badges.Idle;

            Assert.Empty(badges.Of(7).Shown);
            Assert.Empty(this.asked);
            Assert.Single(this.warnings);
        }

        [Fact]
        public void WhatHasNoNameSaysOnlyWhatItIs()
        {
            Assert.Equal(new[] { "Mastery point", "Title", "Item" }, Lines(new Badges { Mastery = "Newland", Title = string.Empty, Item = string.Empty }));
        }

        // Wisp's own icon is what shows while the game's isn't there.
        [Fact]
        public void EveryRegionHasItsOwnPictureOfTheGame()
        {
            var regions = new[] { "Tyria", "Maguuma", "Desert", "Tundra", "Jade", "Sky", "Wild", "Magic", "Newland" }.Select(BadgePicture.Mastery).ToList();

            Assert.Equal(regions.Count, regions.Select(p => (p.AssetId, p.Tint)).Distinct().Count());
            Assert.All(regions, p => Assert.True(p.AssetId > 0 && p.File == IconStyle.BadgeMasteryFile));
        }

        [Fact]
        public void ATitleHasTheGamesCrownAndAnItemItsChest()
        {
            Assert.Equal((605001, IconStyle.BadgeTitleFile), (BadgePicture.Title.AssetId, BadgePicture.Title.File));
            Assert.Equal((605005, IconStyle.BadgeItemFile), (BadgePicture.Item.AssetId, BadgePicture.Item.File));
        }

        // The game gives a point once: its panel has no icon any more on the others.
        [Fact]
        public async Task AMasteryPointThatAnotherOneGaveIsGone()
        {
            var badges = await this.Load();
            Assert.All(new[] { 20, 21, 22, 23 }, id => Assert.True(badges.Of(id).Matches(BadgeFilter.MasteryPoint)));

            this.progress.Done.Add(21);

            Assert.Equal(new[] { "Title: Legacy" }, Lines(badges.Of(20)));
            Assert.False(badges.Of(20).Matches(BadgeFilter.MasteryPoint));
            Assert.True(badges.Of(20).Matches(BadgeFilter.Title));
            Assert.Empty(badges.Of(22).Shown);
            Assert.True(badges.Of(21).Matches(BadgeFilter.MasteryPoint));
            Assert.True(badges.Of(23).Matches(BadgeFilter.MasteryPoint));
        }

        [Fact]
        public async Task ProgressIsOnlyToldWhenItTakesABadgeAwayOrBringsItBack()
        {
            var badges = await this.Load();
            this.progress.Raise();
            this.progress.Done.Add(23);
            this.progress.Raise();
            Assert.Equal(0, this.changes);

            this.progress.Done.Add(21);
            this.progress.Raise();
            this.progress.Raise();
            Assert.Equal(1, this.changes);

            // Finished as well: it has its badge again.
            this.progress.Done.Add(22);
            this.progress.Raise();
            Assert.Equal(2, this.changes);

            this.progress.Done.Clear();
            this.progress.Raise();
            Assert.Equal(3, this.changes);
        }

        // One answer is still being worked out while a newer one comes in: the newer one must count, or the change after it isn't told.
        [Fact]
        public async Task AnOlderAnswerNeverReplacesANewerOne()
        {
            await this.Load();
            using (var older = new ThreadLocal<bool>())
            using (var started = new ManualResetEventSlim())
            using (var newerIsIn = new ManualResetEventSlim())
            {
                this.progress.IsDone = id =>
                {
                    if (!older.Value)
                    {
                        return false;
                    }

                    if (!started.IsSet)
                    {
                        started.Set();
                        newerIsIn.Wait(500);
                    }

                    return id == 21;
                };

                var first = Task.Run(() =>
                {
                    older.Value = true;
                    this.progress.Raise();

                    // The newer one can get this same thread after it.
                    older.Value = false;
                });
                Assert.True(started.Wait(5000));
                var second = Task.Run(() =>
                {
                    this.progress.Raise();
                    newerIsIn.Set();
                });
                await Task.WhenAll(first, second);
            }

            var before = this.changes;
            this.progress.IsDone = id => id == 21;
            this.progress.Raise();

            Assert.Equal(before + 1, this.changes);
        }

        // Who hears of it may ask for badges on another thread, which mustn't wait for this one.
        [Fact]
        public async Task ChangedIsToldWithoutHoldingAnybodyUp()
        {
            var badges = await this.Load();
            var others = false;
            badges.Changed += () => others = Task.Run(() => this.progress.Raise()).Wait(2000);
            this.progress.Done.Add(21);
            this.progress.Raise();

            Assert.True(others);
        }

        [Fact]
        public async Task ANewerOneCanShareThePointToo()
        {
            var badges = await this.Load();
            this.progress.Done.Add(21);
            this.records[101] = Rewards(new BadgeReward("Mastery", 5, "Tyria"));
            this.records[102] = Rewards(new BadgeReward("Mastery", 6, "Tyria"));
            badges.LookUp(new[] { 101, 102 });
            await badges.Idle;

            Assert.Empty(badges.Of(101).Shown);
            Assert.Single(badges.Of(102).Shown);
        }

        // A card that can't change doesn't listen.
        [Theory]
        [InlineData(7, false)]
        [InlineData(20, true)]
        [InlineData(23, false)]
        [InlineData(101, true)]
        public async Task OnlyNewerAndSharedOnesCanChange(int id, bool expected) => Assert.Equal(expected, (await this.Load()).CanChange(id));

        [Theory]
        [InlineData("Weapon", null, null, true)]
        [InlineData("Armor", null, null, true)]
        [InlineData("Back", null, null, true)]
        [InlineData("MiniPet", null, null, true)]
        [InlineData("Consumable", "Transmutation", null, true)]
        [InlineData("Consumable", "Unlock", "Ms", true)]
        [InlineData("Consumable", "Unlock", "GliderSkin", true)]
        [InlineData("Consumable", "Unlock", "CraftingRecipe", false)]
        [InlineData("Consumable", "Unlock", "Content", false)]
        [InlineData("Consumable", "Food", null, false)]
        [InlineData("Consumable", "Immediate", null, false)]
        [InlineData("Container", "Default", null, false)]
        [InlineData("Trinket", "Ring", null, false)]
        [InlineData("Gizmo", "Default", null, false)]
        public void AnItemToKeepIsGearAMiniOrASkin(string type, string consumable, string unlock, bool kept)
            => Assert.Equal(kept, KeptItems.IsKept(1, type, consumable, unlock));

        // Kryptis Skyscale: a skin, but a plain consumable for the API.
        [Theory]
        [InlineData(100245, true)]
        [InlineData(100246, false)]
        public void ASkinTheApiDoesntCallOneIsKeptByItsId(int id, bool kept)
            => Assert.Equal(kept, KeptItems.IsKept(id, "Consumable", "Immediate", null));

        [Fact]
        public async Task TheShippedFileIsCompleteAndReadable()
        {
            var json = System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, AchievementBadges.FileName));
            var badges = await this.Load(json);
            var all = Enumerable.Range(1, 20000).Select(badges.Of).Where(b => b.Shown.Count > 0).ToList();

            Assert.Empty(this.warnings);
            Assert.True(all.Count(b => b.Matches(BadgeFilter.MasteryPoint)) >= 909);
            Assert.True(all.Count(b => b.Matches(BadgeFilter.Title)) >= 527);
            Assert.True(all.Count(b => b.Matches(BadgeFilter.ItemToKeep)) >= 262);

            // The races' stories share one, and only what's shared has its id.
            Assert.Equal(new[] { 249, 249, 249, 249, 249 }, Enumerable.Range(69, 5).Select(id => badges.Of(id).Point));
            Assert.All(all.Where(b => b.Point != 0).GroupBy(b => b.Point), g => Assert.True(g.Count() > 1));

            // Every region has its name, and no name has the game's color tags.
            Assert.DoesNotContain(all.SelectMany(Lines), t => t == "Mastery point" || t == "Item" || t.Contains("<"));
        }

        private sealed class FakeProgress : IGameProgressSource
        {
            public FakeProgress()
            {
                this.IsDone = this.Done.Contains;
            }

            public event Action PlayerAchievementsLoaded;

            public HashSet<int> Done { get; } = new HashSet<int>();

            public Func<int, bool> IsDone { get; set; }

            public bool IsDoneInGame(int achievementId) => this.IsDone(achievementId);

            public void Raise() => this.PlayerAchievementsLoaded?.Invoke();
        }
    }
}
