using Microsoft.Xna.Framework;

namespace Wisp.Models
{
    // 0.33.0: the icon files, glyphs, sizes and colors that carry a meaning on a card, in the Story tab, the Target List or the
    // Inspector. Those and the help window (HelpText) draw from these, so the help can't show something else. Like GuidanceStyle
    // it only needs Color, so the test project links it; UiStyle hands the colors on.
    public static class IconStyle
    {
        public const string EyeOffFile = "track_disabled.png";
        public const string EyeOnFile = "track_enabled.png";
        public const string AllEyeOffFile = "track_all_disabled.png";
        public const string AllEyeOnFile = "track_all_enabled.png";
        public const string RoutePointsFile = "route_points.png";
        public const string RoutePathsFile = "route_paths.png";
        public const string LockFile = "lock.png";
        public const string GuideFile = "wisp_icon.png";
        public const string WaypointFile = "link.png";
        public const string OpenWispFile = "achievement_icon.png";
        public const string OverlayFile = "overlay_icon.png";
        public const string ClearFile = "eraser_icon.png";
        public const string BadgeMasteryFile = "badge_mastery.png";
        public const string BadgeTitleFile = "badge_title.png";
        public const string BadgeItemFile = "badge_item.png";

        public const string HideGlyph = "x";
        public const string UnhideGlyph = "+";
        public const string AddGlyph = "+";
        public const string PinText = "I'm here";
        public const string PinnedText = "Pinned";

        public const int EyeSize = 22;
        public const int RoutePartSize = 22;
        public const int StoryEyeSize = 18;
        public const int ListEyeSize = 14;
        public const int GuideIconSize = 16;
        public const int ArrowSize = 14;
        public const int TitleIconSize = 20;
        public const int ClearIconSize = 24;
        public const int StepSize = 28;
        public const int BadgeSize = 16;

        // The ticked blue at the bottom of a confirmed step.
        public const int StepBarHeight = 4;

        // The 2 px line on top of a card.
        public const int LineHeight = 2;

        // A count of 75% or more, and the ring around the Inspector's selected step.
        public static readonly Color NearDone = new Color(212, 175, 55);

        public static readonly Color Rank = new Color(143, 138, 124);

        public static readonly Color TextMuted = new Color(150, 150, 150);

        // A route icon says on or off and nothing else: bright blue in a lit box, or plain gray whatever the kind of markers.
        // The same blue marks the Story tab's story in effect.
        public static readonly Color RouteOn = new Color(90, 215, 235);
        public static readonly Color RouteOnBox = new Color(10, 40, 48);
        public static readonly Color RouteOff = new Color(130, 130, 130);

        // One color for all three badges, so only the shape says which. Not the gray of something that's off.
        public static readonly Color Badge = new Color(222, 214, 190);

        // The Inspector's numbered steps: confirmed by the game, or ticked by the player.
        public static readonly Color StepDone = new Color(60, 110, 65);
        public static readonly Color StepTicked = new Color(50, 95, 160);
        public static readonly Color StepTickedText = Color.White;

        // The wisp icon while the wisp isn't leading there. In its own colors when it is.
        public static readonly Color GuideOff = new Color(110, 110, 110);

        // The letters and the count in a title bar.
        public static readonly Color TitleGold = new Color(255, 214, 110);

        // The Story tab's squares and bars.
        public static readonly Color Done = new Color(120, 200, 120);
        public static readonly Color ProgressFill = new Color(120, 170, 220);

        public static readonly Color Border = new Color(238, 233, 217) * 0.12f;

        // Without guidance the line is the card's own border.
        public static Color LineColor(GuidanceInfo guidance) => guidance.Tier == GuidanceTier.None ? Border : guidance.Color;
    }
}
