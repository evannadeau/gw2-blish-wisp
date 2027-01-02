using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Wisp.Models;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class AchievementBadgesTests
    {
        private const string File = "{\"newest\":100,\"achievements\":{\"7\":{\"mastery\":\"Maguuma\",\"title\":\"Golden\"},\"9\":{\"item\":\"Mini Llama\",\"icon\":42}}}";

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
                ids => Task.FromResult((IReadOnlyDictionary<int, (string, int)>)ids.Where(id => id != 666).ToDictionary(id => id, id => ($"<c=@flavor>Item {id}</c>", 1000 + id))),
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
            Assert.Equal(42, badges.Of(9).Shown.Single().Picture.AssetId);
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
            Assert.Equal(1006, badges.Of(101).Shown.Last().Picture.AssetId);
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
            Assert.Equal(IconStyle.BadgeItemFile, BadgePicture.Item(42).File);
        }

        [Theory]
        [InlineData("https://render.guildwars2.com/file/0A1B/1770234.png", 1770234)]
        [InlineData("https://render.guildwars2.com/file/0A1B/", 0)]
        [InlineData(null, 0)]
        public void AnIconsAssetIdIsInItsAddress(string url, int id) => Assert.Equal(id, BadgePicture.AssetIdOf(url));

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

            // Every item comes with its icon.
            Assert.All(all.Where(b => b.Item != null), b => Assert.True(b.ItemIcon > 0));

            // Every region has its name, and no name has the game's color tags.
            Assert.DoesNotContain(all.SelectMany(Lines), t => t == "Mastery point" || t == "Item" || t.Contains("<"));
        }
    }
}
