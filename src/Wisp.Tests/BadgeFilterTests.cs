using System.Collections.Generic;
using System.Linq;
using Wisp.Models;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class BadgeFilterTests
    {
        private static readonly Dictionary<int, Badges> All = new Dictionary<int, Badges>
        {
            [1] = new Badges { Title = "A" },
            [2] = new Badges { Mastery = "Tyria" },
            [3] = new Badges { Title = "B", Item = "Sword" },
            [4] = new Badges { Title = string.Empty },
        };

        private static Badges Of(int id) => All.TryGetValue(id, out var badges) ? badges : Badges.None;

        private static bool IsTitle(int id) => Of(id).Matches(BadgeFilter.Title);

        [Fact]
        public void EachFilterMatchesItsBadge()
        {
            int[] Matching(BadgeFilter filter) => new[] { 1, 2, 3, 4, 5 }.Where(id => Of(id).Matches(filter)).ToArray();

            Assert.Equal(new[] { 1, 2, 3, 4, 5 }, Matching(BadgeFilter.Everything));
            Assert.Equal(new[] { 2 }, Matching(BadgeFilter.MasteryPoint));
            Assert.Equal(new[] { 1, 3, 4 }, Matching(BadgeFilter.Title));
            Assert.Equal(new[] { 3 }, Matching(BadgeFilter.ItemToKeep));
        }

        [Fact]
        public void TheDropdownsWordsGoThereAndBack()
        {
            Assert.Equal(new[] { "Everything", "Mastery point", "Title", "Item to keep" }, BadgeFilterRule.Names);
            Assert.All(BadgeFilterRule.Names, name => Assert.Equal(name, BadgeFilterRule.NameOf(BadgeFilterRule.Parse(name))));
        }

        // The cap comes last, so a match far down the ranking still gets a place.
        [Fact]
        public void OnlyMatchesTakeAPlaceUnderTheCap()
            => Assert.Equal(new[] { 3, 1 }, BadgeFilterRule.Pick(new[] { 5, 2, 3, 6, 1, 4 }, IsTitle, 2));

        private static List<(string Group, List<(int[] Category, int Left)> Categories)> List(BadgeFilter filter, params int[] done)
            => BadgeFilterRule.Categories(
                new[]
                {
                    ("Story", (IEnumerable<int[]>)new[] { new[] { 1, 2, 5 }, new[] { 5, 6 } }),
                    ("Fractals", new[] { new[] { 3, 4 } }),
                },
                category => category,
                id => Of(id).Matches(filter),
                done.Contains);

        [Fact]
        public void TheListKeepsCategoriesWithAMatchStillToDoAndCountsThose()
        {
            var list = List(BadgeFilter.Title, 3);

            Assert.Equal(new[] { "Story", "Fractals" }, list.Select(g => g.Group));
            Assert.Equal(1, Assert.Single(list[0].Categories).Left);
            Assert.Equal(1, Assert.Single(list[1].Categories).Left);
        }

        [Fact]
        public void AGroupWithNothingLeftGoes()
        {
            Assert.Equal("Story", Assert.Single(List(BadgeFilter.Title, 3, 4)).Group);
            Assert.Equal("Fractals", Assert.Single(List(BadgeFilter.ItemToKeep)).Group);
            Assert.Empty(List(BadgeFilter.MasteryPoint, 2));
        }

        [Theory]
        [InlineData(BadgeFilter.Everything, 0, "Desert Journeyman")]
        [InlineData(BadgeFilter.Title, 12, "Desert Journeyman (12)")]
        public void TheCountGoesBehindTheName(BadgeFilter filter, int left, string expected)
            => Assert.Equal(expected, BadgeFilterRule.CategoryText("Desert Journeyman", filter, left));

        // What the usage stats will count: a choice of the player, once.
        [Fact]
        public void EachTabHasItsOwnChoiceAndAPickIsToldOnce()
        {
            var choice = new BadgeFilterChoice();
            var told = new List<(BadgeFilterPlace, BadgeFilter)>();
            choice.Picked += (place, filter) => told.Add((place, filter));

            choice.Pick(BadgeFilterPlace.Here, BadgeFilter.Title);
            choice.Pick(BadgeFilterPlace.Here, BadgeFilter.Title);

            Assert.Equal(BadgeFilter.Title, choice.Of(BadgeFilterPlace.Here));
            Assert.Equal(BadgeFilter.Everything, choice.Of(BadgeFilterPlace.AllAchievements));
            Assert.Equal(new[] { (BadgeFilterPlace.Here, BadgeFilter.Title) }, told);
        }

        [Theory]
        [InlineData(0, 0, 0, "Bjora Marches: nothing with a title left here.")]
        [InlineData(2, 1, 1, "Bjora Marches: 2 with a title here, none guided well enough for your settings.")]
        [InlineData(0, 1, 1, "Bjora Marches: no route known to anything with a title.")]
        [InlineData(0, 0, 1, "Bjora Marches: nothing with a title that you can start yet.")]
        public void AnEmptyHereNamesTheFilterAndSaysWhy(int underGuidance, int withoutRoute, int locked, string expected)
            => Assert.Equal(expected, HereStatusText.NoMatch("Bjora Marches", BadgeFilter.Title, underGuidance, withoutRoute, locked));

        [Theory]
        [InlineData(BadgeFilter.MasteryPoint, "Nothing with a mastery point left to do.")]
        [InlineData(BadgeFilter.ItemToKeep, "Nothing with an item to keep left to do.")]
        public void AnEmptyCategoryListNamesTheFilter(BadgeFilter filter, string expected)
            => Assert.Equal(expected, BadgeFilterRule.NothingLeft(filter));
    }
}
