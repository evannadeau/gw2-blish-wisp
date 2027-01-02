using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Models;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class ExpansionOwnershipTests
    {
        private static readonly StorySeasonInfo[] Seasons =
        {
            new StorySeasonInfo { Id = "215AAA0F-CDAC-4F93-86DA-C155A99B5784", Name = "My Story" },
            new StorySeasonInfo { Id = "B8901E58-DC9D-4525-ADB2-79C93593291E", Name = "Heart of Thorns" },
            new StorySeasonInfo { Id = "EAB597C0-C484-4FD3-9430-31433BAC81B6", Name = "Path of Fire" },
            new StorySeasonInfo { Id = "5effbb71-7c6d-4594-a87d-88b8cf38fda3", Name = "Janthir Wilds" },
            new StorySeasonInfo { Id = "5F35F25C-AE33-4D92-A061-227CE54FA5DC", Name = "Visions of Eternity" },
        };

        private static IEnumerable<string> Flagged(params string[] access)
        {
            var unowned = ExpansionOwnership.UnownedSeasonIds(Seasons, access);
            return Seasons.Where(s => unowned.Contains(s.Id)).Select(s => s.Name);
        }

        // From a player's report: they own it, and the API's list stops at Janthir Wilds (gw2-api/issues#118).
        [Fact]
        public void VisionsOfEternityIsNeverMissing_AsTheApiLeavesItOut()
        {
            string[] access = { "GuildWars2", "HeartOfThorns", "PlayForFree", "PathOfFire", "EndOfDragons", "SecretsOfTheObscure", "JanthirWilds" };
            Assert.Empty(Flagged(access));
            Assert.True(ExpansionOwnership.Owns(access, "Visions of Eternity"));
        }

        // Heart of Thorns comes with Path of Fire, and the API then lists only that one (gw2-api/issues#86).
        [Fact]
        public void HeartOfThornsComesWithPathOfFire()
        {
            Assert.Equal(new[] { "Janthir Wilds" }, Flagged("GuildWars2", "PathOfFire"));
            Assert.True(ExpansionOwnership.Owns(new[] { "PathOfFire" }, "Heart of Thorns"));
        }

        [Fact]
        public void AnExpansionThatIsntListedIsMissing()
        {
            Assert.Equal(new[] { "Heart of Thorns", "Path of Fire", "Janthir Wilds" }, Flagged("GuildWars2"));
            Assert.False(ExpansionOwnership.Owns(new[] { "GuildWars2", "HeartOfThorns" }, "Path of Fire"));
        }

        [Fact]
        public void WithoutAListNothingIsMissing()
        {
            Assert.Empty(Flagged());
            Assert.Empty(ExpansionOwnership.UnownedSeasonIds(Seasons, null));
            Assert.True(ExpansionOwnership.Owns(null, "Path of Fire"));
            Assert.True(ExpansionOwnership.Owns(Array.Empty<string>(), "Path of Fire"));
        }

        [Theory]
        [InlineData("Secrets of the Obscure")]
        [InlineData("SecretsOfTheObscure")]
        [InlineData("secrets of the obscure ")]
        public void NamesMatchHoweverTheyAreWritten(string name)
            => Assert.True(ExpansionOwnership.Owns(new[] { "GuildWars2", "SecretsOfTheObscure" }, name));
    }
}
