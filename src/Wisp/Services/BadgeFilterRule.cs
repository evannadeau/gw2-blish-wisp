// 1.1.0: the badge filter on All achievements and on Here: what the player picked, its words, and what it leaves. Pure, so the tests
// compile it.
using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Models;

namespace Wisp.Services
{
    public enum BadgeFilterPlace
    {
        AllAchievements,
        Here,
    }

    // Each tab has its own. Kept while Wisp runs, and never saved. Picked on the main thread, read on any.
    public sealed class BadgeFilterChoice
    {
        private readonly BadgeFilter[] picked = new BadgeFilter[Enum.GetValues(typeof(BadgeFilterPlace)).Length];

        // The player picked something else in one of the dropdowns: the one place that hears of every change.
        public event Action<BadgeFilterPlace, BadgeFilter> Picked;

        public BadgeFilter Of(BadgeFilterPlace place) => this.picked[(int)place];

        public void Pick(BadgeFilterPlace place, BadgeFilter filter)
        {
            if (this.Of(place) != filter)
            {
                this.picked[(int)place] = filter;
                this.Picked?.Invoke(place, filter);
            }
        }
    }

    public static class BadgeFilterRule
    {
        // In the order of BadgeFilter.
        public static readonly IReadOnlyList<string> Names = new[] { "Everything", "Mastery point", "Title", "Item to keep" };

        public const string Tooltip = "Shows only achievements that give this.";

        public static string NameOf(BadgeFilter filter) => Names[(int)filter];

        public static BadgeFilter Parse(string name) => (BadgeFilter)Math.Max(0, Names.ToList().IndexOf(name));

        // Behind "nothing".
        public static string With(BadgeFilter filter)
            => filter == BadgeFilter.MasteryPoint ? "with a mastery point"
                : filter == BadgeFilter.Title ? "with a title"
                : filter == BadgeFilter.ItemToKeep ? "with an item to keep"
                : string.Empty;

        public static string NothingLeft(BadgeFilter filter) => $"Nothing {With(filter)} left to do.";

        public static string CategoryText(string name, BadgeFilter filter, int left) => filter == BadgeFilter.Everything ? name : $"{name} ({left})";

        // The matches first and then the cap, so the places go to matches only.
        public static List<T> Pick<T>(IEnumerable<T> ranked, Func<T, bool> matches, int max) => ranked.Where(matches).Take(max).ToList();

        // The categories with a match that isn't done, with how many of those, and the groups that have any.
        public static List<(TGroup Group, List<(TCategory Category, int Left)> Categories)> Categories<TGroup, TCategory>(
            IEnumerable<(TGroup Group, IEnumerable<TCategory> Categories)> groups,
            Func<TCategory, IEnumerable<int>> achievementsOf,
            Func<int, bool> matches,
            Func<int, bool> isDone)
            => groups
                .Select(g => (g.Group, Categories: g.Categories
                    .Select(c => (Category: c, Left: achievementsOf(c).Distinct().Count(id => matches(id) && !isDone(id))))
                    .Where(c => c.Left > 0)
                    .ToList()))
                .Where(g => g.Categories.Count > 0)
                .ToList();
    }
}
