using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.Xna.Framework;

namespace Wisp.Models
{
    // 1.1.0: how a badge looks: the game's own picture, by the asset id Blish fetches it with, or Wisp's own icon while that isn't there.
    // Which picture a badge has is decided here and nowhere else.
    public sealed class BadgePicture
    {
        // The crown is Wisp's own.
        public static readonly BadgePicture Title = new BadgePicture(IconStyle.BadgeTitleFile);

        // Blish knows no picture for the points of Tyria, Maguuma and Magic, so they're the game's gray one in the region's color.
        private const int GraySun = 3691450;
        private const int GraySunMargin = 4;

        private static readonly BadgePicture OtherMastery = Sun(Color.White);

        private static readonly IReadOnlyDictionary<string, BadgePicture> Masteries = new Dictionary<string, BadgePicture>
        {
            ["Tyria"] = Sun(new Color(255, 96, 72)),
            ["Maguuma"] = Sun(new Color(64, 232, 120)),
            ["Desert"] = new BadgePicture(IconStyle.BadgeMasteryFile, 1770234),
            ["Tundra"] = new BadgePicture(IconStyle.BadgeMasteryFile, 2221466),
            ["Jade"] = new BadgePicture(IconStyle.BadgeMasteryFile, 2491567),
            ["Sky"] = new BadgePicture(IconStyle.BadgeMasteryFile, 3124910),
            ["Wild"] = new BadgePicture(IconStyle.BadgeMasteryFile, 3379042),
            ["Magic"] = Sun(new Color(255, 160, 56)),
        };

        private BadgePicture(string file, int assetId = 0, int margin = 0, Color? tint = null)
        {
            this.File = file;
            this.AssetId = assetId;
            this.Margin = margin;
            this.Tint = tint ?? Color.White;
        }

        // Wisp's own, drawn in IconStyle.Badge.
        public string File { get; }

        // 0: none, so always Wisp's own.
        public int AssetId { get; }

        // The empty edge of the game's picture that's left out, in its own pixels.
        public int Margin { get; }

        // White: the picture's own colors.
        public Color Tint { get; }

        // The region as the API calls it.
        public static BadgePicture Mastery(string region) => Masteries.TryGetValue(region, out var picture) ? picture : OtherMastery;

        public static BadgePicture Item(int iconAssetId = 0) => new BadgePicture(IconStyle.BadgeItemFile, iconAssetId);

        // From an icon's address in the API: https://render.guildwars2.com/file/<signature>/<asset id>.png. 0 if it has none.
        public static int AssetIdOf(string iconUrl)
        {
            var match = Regex.Match(iconUrl ?? string.Empty, @"/(\d+)\.png$");
            return match.Success && int.TryParse(match.Groups[1].Value, out var id) ? id : 0;
        }

        private static BadgePicture Sun(Color tint) => new BadgePicture(IconStyle.BadgeMasteryFile, GraySun, GraySunMargin, tint);
    }
}
