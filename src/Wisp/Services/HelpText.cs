// 0.33.0: what the "?" buttons explain: the cards, the Story tab, the Target List and the Inspector. Pure apart from Color, so the
// tests compile it; HelpWindow shows it. What's drawn comes from IconStyle and GuidanceInfo, as in those windows themselves.
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Wisp.Models;

namespace Wisp.Services
{
    public enum HelpTopic
    {
        Cards,
        Story,
        TargetList,
        Inspector,
    }

    public static class HelpText
    {
        public const string ButtonText = "?";

        // Tune here. The window is as tall as its rows, so it never scrolls.
        public const int Pad = 16;
        public const int TopPad = 8;
        public const int MarkWidth = 72;
        public const int MarkGap = 6;
        public const int TextGap = 12;
        public const int TextWidth = 380;
        public const int TipWidth = MarkWidth + TextGap + TextWidth;
        public const int RowHeight = 25;
        public const int TallRowHeight = 30;
        public const int TipHeight = 21;
        public const int HeadingHeight = 26;
        public const int GroupGap = 6;

        public const int WindowWidth = Pad + TipWidth + Pad;

        private const int ScreenGap = 8;

        private const string EyeText = "Lit: on your Target List. Click to switch.";
        private const string GoldText = "Gold count: 75% done or more.";
        private const string BadgesText = "You get a mastery point, a title, an item to keep.";
        private const string KeptText = "Items to keep: weapons, armor, back items, minis and skins.";
        private const string OverlayText = "Switches between window and floating text.";

        // Only what a player wouldn't expect or find without it: what shows or says itself stays out.
        private static readonly Page Cards = new Page(
            "Help: Cards",
            "What the icons on the cards mean",
            new Group(
                "On a card",
                Row(
                    EyeText,
                    Mark.Icon(IconStyle.EyeOffFile, IconStyle.EyeSize),
                    Mark.Icon(IconStyle.EyeOnFile, IconStyle.EyeSize)),
                Row(
                    "Lit: on the list for all characters. Click to switch.",
                    Mark.Icon(IconStyle.AllEyeOffFile, IconStyle.EyeSize),
                    Mark.Icon(IconStyle.AllEyeOnFile, IconStyle.EyeSize)),
                Row(GoldText, Mark.Count("3 / 4", IconStyle.NearDone)),
                Row(BadgesText, Badges()),
                Tip(KeptText),
                Tip("The second eye needs Target List per character on, in Settings."),
                Tip("Clicking an unfinished card adds it to your Target List."),
                Tip("If it's on that list or the one for all characters, a click removes it.")),
            new Group(
                "On a card in Here",
                Row("Rank in Here. 1 is the closest to done.", Mark.Word("1", IconStyle.Rank)),
                Row(
                    "Route points in Pathing. Blue box: on.",
                    Mark.Route(IconStyle.RoutePointsFile, false),
                    Mark.Route(IconStyle.RoutePointsFile, true)),
                Row(
                    "Route paths in Pathing. Blue box: on.",
                    Mark.Route(IconStyle.RoutePathsFile, false),
                    Mark.Route(IconStyle.RoutePathsFile, true))),
            new Group(
                "Line on top of a card, in Here",
                Row("Markers disappear when done. Some may stay.", Mark.Line(GuidanceTier.Tagged)),
                Row("Markers or paths stay when a step is done.", Mark.Line(GuidanceTier.Route)),
                Row("Location from the wiki.", Mark.Line(GuidanceTier.Coordinate)),
                Row("Only the area is known.", Mark.Line(GuidanceTier.Area))));

        private static readonly Page Story = new Page(
            "Help: Story",
            "How the Story tab works",
            new Group(
                "Current story",
                Row("Your current story, pinned or guessed. Or its season.", Mark.Of(MarkKind.InEffect, "Story", IconStyle.RouteOn)),
                Tip("The guess is the story of the last new quest Wisp found,"),
                Tip("or the furthest story with quests on record."),
                Tip("If all its quests are on record, it's the next story, if there is one."),
                Row("Shown when you point at a story. Click to pin it.", Mark.Word(IconStyle.PinText, IconStyle.TextMuted)),
                Tip("Wisp unpins it when it finds a new quest in one of these stories.")),
            new Group(
                "In the list",
                Row("Done, or a quest on record.", Mark.Of(MarkKind.SquareDone)),
                Row("Achievement started.", Mark.Of(MarkKind.SquareStarted)),
                Row(
                    EyeText,
                    Mark.Icon(IconStyle.EyeOffFile, IconStyle.StoryEyeSize),
                    Mark.Icon(IconStyle.EyeOnFile, IconStyle.StoryEyeSize)),
                Tip("On record: started or done. The game doesn't say which."),
                Tip("Just play it: done by playing the instance. Not tracked from here.")));

        private static readonly Page TargetList = new Page(
            "Help: Target List",
            "How the Target List works",
            new Group(
                "At the top",
                Row("Copies a waypoint for your closest target.", Mark.Icon(IconStyle.WaypointFile, IconStyle.TitleIconSize)),
                Row("Number of ranked cards in Here. Click to open Here.", Mark.Of(MarkKind.Nearby, "3", IconStyle.TitleGold)),
                Row(OverlayText, Mark.Icon(IconStyle.OverlayFile, IconStyle.TitleIconSize)),
                Row("Where the wisp is leading you.", Mark.Of(MarkKind.Strip, null, IconStyle.ProgressFill)),
                Row("Faint arrow: the location isn't exact.", Mark.Of(MarkKind.FaintArrow))),
            new Group(
                "On a row",
                Row(
                    "In color: set as the wisp's target. Click to switch.",
                    Mark.Icon(IconStyle.GuideFile, IconStyle.GuideIconSize, IconStyle.GuideOff),
                    Mark.Icon(IconStyle.GuideFile, IconStyle.GuideIconSize)),
                Row("Removes it from the list.", Mark.Icon(IconStyle.EyeOnFile, IconStyle.ListEyeSize)),
                Row(GoldText, Mark.Count("3 / 4", IconStyle.NearDone)),
                Tip("Right-click a row for a menu.")),
            new Group(
                "Height",
                Tip("Fit to content: drag the corner to set the most rows it shows."),
                Tip($"Fit to content: double-click the corner to reset that to {WindowFit.DefaultMaxRows}."),
                Tip("Fixed: double-click the corner to reset the height."),
                Tip("Pick one in Settings, under Target List.")));

        private static readonly Page Inspector = new Page(
            "Help: Inspector",
            "How the Inspector works",
            new Group(
                "At the top",
                Row(OverlayText, Mark.Icon(IconStyle.OverlayFile, IconStyle.TitleIconSize)),
                Row(BadgesText, Badges()),
                Tip(KeptText)),
            new Group(
                "Numbered steps",
                Row("Done, confirmed by the game.", Mark.Of(MarkKind.StepDone, "1")),
                Row("Ticked by you. Green once the game confirms it.", Mark.Of(MarkKind.StepTicked, "2")),
                Row("Confirmed, and you stopped the guiding to it.", Mark.Of(MarkKind.StepDoneAndStopped, "3")),
                Row("Selected. Click again to go back.", Mark.Of(MarkKind.StepSelected, "4")),
                Tip("Right-click to tick or untick, if the tooltip offers it."),
                Tip("Led back to a finished step? Go there and right-click it."),
                Tip("Wisp skips ticked steps and leads to the next closest one.")),
            new Group(
                "Lists and buttons",
                Row(
                    EyeText,
                    Mark.Icon(IconStyle.EyeOffFile, IconStyle.StoryEyeSize),
                    Mark.Icon(IconStyle.EyeOnFile, IconStyle.StoryEyeSize)),
                Tip("Copy waypoint: one for the spots left on this map."),
                Tip("Stop guiding to this pin or trail: Undo brings it back.")),
            new Group(
                "Height",
                Tip("Fits the content or is fixed. Pick one in Settings, under Inspector.")));

        public static Page For(HelpTopic topic)
            => topic == HelpTopic.Story ? Story
                : topic == HelpTopic.TargetList ? TargetList
                : topic == HelpTopic.Inspector ? Inspector
                : Cards;

        // The Wisp window has one button; what it explains goes with the tab. Null: nothing to explain, no button.
        public static HelpTopic? ForTab(string tab)
            => tab == MainWindowTabs.Story ? HelpTopic.Story
                : tab == MainWindowTabs.Here || tab == MainWindowTabs.ClosestToDone || tab == MainWindowTabs.AllAchievements ? HelpTopic.Cards
                : (HelpTopic?)null;

        // Beside the window it's about, so that stays in view: right of it, else left of it, else at the screen's right edge.
        public static (int X, int Y) Place(int ownerX, int ownerY, int ownerWidth, int height, int screenWidth, int screenHeight)
        {
            var right = ownerX + ownerWidth + ScreenGap;
            var left = ownerX - ScreenGap - WindowWidth;
            var x = right + WindowWidth <= screenWidth ? right : left >= 0 ? left : Math.Max(screenWidth - WindowWidth, 0);
            return (x, Math.Max(Math.Min(ownerY, screenHeight - height), 0));
        }

        private static Entry Row(string text, params Mark[] marks) => new Entry(text, marks);

        private static Mark[] Badges()
            => new[] { Mark.Badge(BadgePicture.Mastery("Tyria")), Mark.Badge(BadgePicture.Title), Mark.Badge(BadgePicture.Item()) };

        private static Entry Tip(string text) => new Entry(text);

        public enum MarkKind
        {
            Icon,
            Badge,
            Route,
            Word,
            Count,
            Line,
            FaintArrow,
            Nearby,
            Strip,
            InEffect,
            SquareDone,
            SquareStarted,
            StepDone,
            StepDoneAndStopped,
            StepTicked,
            StepSelected,
        }

        public sealed class Page
        {
            public Page(string title, string tooltip, params Group[] groups)
            {
                this.Title = title;
                this.Tooltip = tooltip;
                this.Groups = groups;
            }

            public string Title { get; }

            // The button's.
            public string Tooltip { get; }

            public IReadOnlyList<Group> Groups { get; }

            public int WindowHeight => WindowTopLayout.TitleBarHeight + TopPad + this.ContentHeight + Pad;

            public int ContentHeight => this.Groups.Sum(g => HeadingHeight + g.Entries.Sum(e => e.Height)) + ((this.Groups.Count - 1) * GroupGap);
        }

        public sealed class Group
        {
            public Group(string heading, params Entry[] entries)
            {
                this.Heading = heading;
                this.Entries = entries;
            }

            public string Heading { get; }

            public IReadOnlyList<Entry> Entries { get; }
        }

        // A text with what it explains in front of it, or a tip across the whole width.
        public sealed class Entry
        {
            public Entry(string text, params Mark[] marks)
            {
                this.Text = text;
                this.Marks = marks;
            }

            public string Text { get; }

            public IReadOnlyList<Mark> Marks { get; }

            public int Height => this.Marks.Count == 0 ? TipHeight : this.Marks.Any(m => m.IsStep || m.HasRouteIcons) ? TallRowHeight : RowHeight;

            public int Width => this.Marks.Count == 0 ? TipWidth : TextWidth;
        }

        public sealed class Mark
        {
            public MarkKind Kind { get; private set; }

            public string File { get; private set; }

            // A badge's only.
            public BadgePicture Picture { get; private set; }

            public string Text { get; private set; }

            // White: the icon's own colors, or the kind has a fixed look.
            public Color Color { get; private set; } = Color.White;

            // The width it takes; 0: as wide as its text.
            public int Size { get; private set; }

            public bool On { get; private set; }

            public GuidanceTier Tier { get; private set; }

            // The two route icons under the line.
            public bool HasRouteIcons => this.Kind == MarkKind.Line && (this.Tier == GuidanceTier.Tagged || this.Tier == GuidanceTier.Route);

            public bool IsStep => this.Kind >= MarkKind.StepDone;

            public static Mark Icon(string file, int size) => Icon(file, size, Color.White);

            public static Mark Icon(string file, int size, Color tint) => new Mark { Kind = MarkKind.Icon, File = file, Size = size, Color = tint };

            public static Mark Badge(BadgePicture picture)
                => new Mark { Kind = MarkKind.Badge, File = picture.File, Picture = picture, Size = IconStyle.BadgeSize, Color = IconStyle.Badge };

            public static Mark Route(string file, bool on)
                => new Mark { Kind = MarkKind.Route, File = file, Size = IconStyle.RoutePartSize, On = on, Color = on ? IconStyle.RouteOn : IconStyle.RouteOff };

            public static Mark Word(string text, Color color) => new Mark { Kind = MarkKind.Word, Text = text, Color = color };

            public static Mark Count(string text, Color color) => new Mark { Kind = MarkKind.Count, Text = text, Color = color };

            // The line, with what the card shows for it: the route icons, or the word where the card has no route to switch.
            public static Mark Line(GuidanceTier tier)
            {
                var guidance = new GuidanceInfo { Tier = tier };
                return new Mark { Kind = MarkKind.Line, Tier = tier, Text = tier == GuidanceTier.Tagged || tier == GuidanceTier.Route ? null : guidance.Label, Color = IconStyle.LineColor(guidance), Size = MarkWidth };
            }

            public static Mark Of(MarkKind kind, string text = null) => Of(kind, text, Color.White);

            public static Mark Of(MarkKind kind, string text, Color color) => new Mark { Kind = kind, Text = text, Color = color, Size = SizeOf(kind) };

            private static int SizeOf(MarkKind kind)
            {
                switch (kind)
                {
                    case MarkKind.FaintArrow:
                        return IconStyle.ArrowSize;
                    case MarkKind.Nearby:
                        return IconStyle.TitleIconSize;
                    case MarkKind.SquareDone:
                    case MarkKind.SquareStarted:
                        return 9;
                    case MarkKind.StepDone:
                    case MarkKind.StepDoneAndStopped:
                    case MarkKind.StepTicked:
                    case MarkKind.StepSelected:
                        return IconStyle.StepSize;
                    default:
                        return MarkWidth;
                }
            }
        }
    }
}
