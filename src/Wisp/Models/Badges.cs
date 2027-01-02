using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

namespace Wisp.Models
{
    public enum BadgeFilter
    {
        Everything,
        MasteryPoint,
        Title,
        ItemToKeep,
    }

    // 1.1.0: what an achievement gives that gets a small icon. Null: it doesn't give that. Empty: it does, and the API has no name for it.
    public sealed class Badges
    {
        public static readonly Badges None = new Badges();

        // The API's names for the regions, and the ones in the game's mastery panel.
        private static readonly IReadOnlyDictionary<string, string> Regions = new Dictionary<string, string>
        {
            ["Tyria"] = "Central Tyria",
            ["Maguuma"] = "Heart of Thorns",
            ["Desert"] = "Path of Fire",
            ["Tundra"] = "Icebrood Saga",
            ["Jade"] = "End of Dragons",
            ["Sky"] = "Secrets of the Obscure",
            ["Wild"] = "Janthir Wilds",
            ["Magic"] = "Visions of Eternity",
        };

        // The region, as the API calls it.
        [JsonPropertyName("mastery")]
        public string Mastery { get; set; }

        [JsonPropertyName("title")]
        public string Title { get; set; }

        [JsonPropertyName("item")]
        public string Item { get; set; }

        // The mastery point's id. 0 in the file if no other achievement gives the same one.
        [JsonPropertyName("point")]
        public int Point { get; set; }

        [JsonIgnore]
        public IReadOnlyList<(BadgePicture Picture, string Tooltip)> Shown
            => new[]
            {
                (BadgePicture.Mastery(this.Mastery ?? string.Empty), this.Mastery is null ? null : Line("Mastery point", Regions.TryGetValue(this.Mastery, out var region) ? region : null)),
                (BadgePicture.Title, this.Title is null ? null : Line("Title", this.Title)),
                (BadgePicture.Item, this.Item is null ? null : Line("Item", this.Item)),
            }.Where(b => b.Item2 != null).ToList();

        public bool Matches(BadgeFilter filter)
            => filter == BadgeFilter.Everything
                || (filter == BadgeFilter.MasteryPoint && this.Mastery != null)
                || (filter == BadgeFilter.Title && this.Title != null)
                || (filter == BadgeFilter.ItemToKeep && this.Item != null);

        public Badges WithoutMastery() => new Badges { Title = this.Title, Item = this.Item };

        private static string Line(string what, string name) => string.IsNullOrEmpty(name) ? what : $"{what}: {name}";
    }
}
