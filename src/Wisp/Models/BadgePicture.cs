using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Wisp.Models
{
    // 1.1.0: how a badge looks: the game's own picture, by the asset id Blish fetches it with, or Wisp's own icon while that isn't there.
    // Which picture a badge has is decided here and nowhere else.
    public sealed class BadgePicture
    {
        // The crown and the small chest of the game's own achievement panel.
        public static readonly BadgePicture Title = new BadgePicture(IconStyle.BadgeTitleFile, 605001, 5);
        public static readonly BadgePicture Item = new BadgePicture(IconStyle.BadgeItemFile, 605005, 4);

        private const int GoldSun = 3124910;
        private const int TealSun = 2491567;
        private const int GraySun = 3691450;
        private const int WhiteSun = 1078543;

        // The edge the gray and white ones have more than the others.
        private const int SmallSunMargin = 4;

        private static readonly BadgePicture OtherMastery = new BadgePicture(IconStyle.BadgeMasteryFile, GraySun, SmallSunMargin);

        // Blish knows no picture for the points of Tyria, Maguuma and Magic. They're another region's in their own color: a tint only darkens, so
        // it's one that is bright in that color, and a little of the white one over it makes up for the rest.
        private static readonly IReadOnlyDictionary<string, BadgePicture> Masteries = new Dictionary<string, BadgePicture>
        {
            ["Tyria"] = Recolored(GoldSun, new Color(255, 90, 70), new Color(255, 30, 20) * 0.4f),
            ["Maguuma"] = Recolored(TealSun, new Color(255, 255, 60), new Color(20, 255, 60) * 0.25f),
            ["Desert"] = new BadgePicture(IconStyle.BadgeMasteryFile, 1770234),
            ["Tundra"] = new BadgePicture(IconStyle.BadgeMasteryFile, 2221466),
            ["Jade"] = new BadgePicture(IconStyle.BadgeMasteryFile, TealSun),
            ["Sky"] = new BadgePicture(IconStyle.BadgeMasteryFile, GoldSun),
            ["Wild"] = new BadgePicture(IconStyle.BadgeMasteryFile, 3379042),
            ["Magic"] = Recolored(GoldSun, new Color(255, 150, 90), new Color(255, 120, 30) * 0.3f),
        };

        private BadgePicture(string file, int assetId, int margin = 0, Color? tint = null, BadgePicture over = null)
        {
            this.File = file;
            this.AssetId = assetId;
            this.Margin = margin;
            this.Tint = tint ?? Color.White;
            this.Over = over;
        }

        // Wisp's own, drawn in IconStyle.Badge.
        public string File { get; }

        public int AssetId { get; }

        // The empty edge of the game's picture that's left out, in its own pixels.
        public int Margin { get; }

        // White: the picture's own colors.
        public Color Tint { get; }

        // Drawn over it, if there is one.
        public BadgePicture Over { get; }

        // The region as the API calls it.
        public static BadgePicture Mastery(string region) => Masteries.TryGetValue(region, out var picture) ? picture : OtherMastery;

        private static BadgePicture Recolored(int sun, Color tint, Color over)
            => new BadgePicture(IconStyle.BadgeMasteryFile, sun, 0, tint, new BadgePicture(IconStyle.BadgeMasteryFile, WhiteSun, SmallSunMargin, over));
    }
}
