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
        public const int StepRowHeight = 30;
        public const int TipHeight = 21;
        public const int HeadingHeight = 26;
        public const int GroupGap = 6;

        public const int WindowWidth = Pad + TipWidth + Pad;

        private const int ScreenGap = 8;

        private const string LockedText = "Locked. You can't start it yet.";
        private const string GoldText = "Gold count: 75% done or more.";
        private const string OverlayText = "Turns the window's background off or on.";

        private static readonly Page Cards = new Page(
            "Help: Cards",
            "What the icons on the cards mean",
            new Group(
                "On a card",
                Row("Its place in the Here list. 1 comes first.", Mark.Word("1", IconStyle.Rank)),
                Row(
                    "Lit: on your Target List. Click the card to change it.",
                    Mark.Icon(IconStyle.EyeOffFile, IconStyle.EyeSize),
                    Mark.Icon(IconStyle.EyeOnFile, IconStyle.EyeSize)),
                Row(
                    "The same, for all your characters.",
                    Mark.Icon(IconStyle.AllEyeOffFile, IconStyle.EyeSize),
                    Mark.Icon(IconStyle.AllEyeOnFile, IconStyle.EyeSize)),
                Row(
                    "Shows the route's points in Pathing. Blue box: on.",
                    Mark.Route(IconStyle.RoutePointsFile, false),
                    Mark.Route(IconStyle.RoutePointsFile, true)),
                Row(
                    "Shows the route's paths in Pathing. Blue box: on.",
                    Mark.Route(IconStyle.RoutePathsFile, false),
                    Mark.Route(IconStyle.RoutePathsFile, true)),
                Row(LockedText, Mark.Lock(IconStyle.EyeSize)),
                Row(GoldText, Mark.Count("3 / 4", IconStyle.NearDone)),
                Row(
                    "Hides the card, or brings it back.",
                    Mark.Word(IconStyle.HideGlyph, IconStyle.Rank),
                    Mark.Word(IconStyle.UnhideGlyph, IconStyle.Rank))),
            new Group(
                "Line on top of a card, in Here",
                Row("The markers disappear as you finish them.", Mark.Line(GuidanceTier.Tagged)),
                Row("A spot from the wiki. No marker in the world.", Mark.Line(GuidanceTier.Coordinate)),
                Row("Markers or a path. They stay when you're done.", Mark.Line(GuidanceTier.Route)),
                Row("Only the area is known, not the spot.", Mark.Line(GuidanceTier.Area)),
                Row("No color: no place known on this map.", Mark.Line(GuidanceTier.None))));

        private static readonly Page Story = new Page(
            "Help: Story",
            "How the Story tab works",
            new Group(
                "Which story you're in",
                Row("Your story now. A closed season turns blue for it too.", Mark.Of(MarkKind.InEffect, "Story", IconStyle.RouteOn)),
                Tip("(you picked): you pinned it. (auto guess): Wisp worked it out."),
                Tip("A new quest moves the guess to its story, or to the next one."),
                Tip("Until then, it's the furthest story with quests on record."),
                Tip("The line above the list says why it's this one.")),
            new Group(
                "Pin a story",
                Row("Shows when you point at a story. Click to pin it.", Mark.Word(IconStyle.PinText, IconStyle.TextMuted)),
                Row("You pinned it. Click to go back to the guess.", Mark.Word(IconStyle.PinnedText, IconStyle.RouteOn)),
                Tip("The button Use auto guess does the same."),
                Tip("A new quest clears the pin by itself.")),
            new Group(
                "In the list",
                Row("Achievement done, or quest on record.", Mark.Of(MarkKind.SquareDone)),
                Row("Achievement started.", Mark.Of(MarkKind.SquareStarted)),
                Row("Not yet.", Mark.Of(MarkKind.SquareTodo)),
                Row("How many of the story's quests are on record.", Mark.Of(MarkKind.Bar, null, IconStyle.ProgressFill)),
                Row(
                    "Lit: on your Target List. Click it to change that.",
                    Mark.Icon(IconStyle.EyeOffFile, IconStyle.StoryEyeSize),
                    Mark.Icon(IconStyle.EyeOnFile, IconStyle.StoryEyeSize)),
                Row(LockedText, Mark.Lock(IconStyle.GuideIconSize)),
                Tip("On record: started or done. The game doesn't say which."),
                Tip("Click an achievement to see it in the Inspector."),
                Tip("Track these, Track unfinished: adds the rest to the Target List."),
                Tip("Just play it: you get it by playing the story."),
                Tip("Dim quest: on a path you didn't take.")));

        private static readonly Page TargetList = new Page(
            "Help: Target List",
            "How the Target List works",
            new Group(
                "At the top",
                Row("Copies the waypoint nearest to your closest target.", Mark.Icon(IconStyle.WaypointFile, IconStyle.TitleIconSize)),
                Row("Opens Wisp.", Mark.Icon(IconStyle.OpenWispFile, IconStyle.TitleIconSize)),
                Row("How many cards Here has for this map. Opens Here.", Mark.Of(MarkKind.Nearby, "3", IconStyle.TitleGold)),
                Row(OverlayText, Mark.Icon(IconStyle.OverlayFile, IconStyle.TitleIconSize)),
                Row("Where the wisp is leading you now.", Mark.Of(MarkKind.Strip, null, IconStyle.ProgressFill))),
            new Group(
                "On a row",
                Row("Which way to go, from where you're looking.", Mark.Of(MarkKind.Arrow)),
                Row("The same, but the spot isn't exact.", Mark.Of(MarkKind.FaintArrow)),
                Row("You're there.", Mark.Of(MarkKind.Arrived)),
                Row(
                    "Click and the wisp leads you there. In color: it's on.",
                    Mark.Icon(IconStyle.GuideFile, IconStyle.GuideIconSize, IconStyle.GuideOff),
                    Mark.Icon(IconStyle.GuideFile, IconStyle.GuideIconSize)),
                Row("Takes it off the list.", Mark.Icon(IconStyle.EyeOnFile, IconStyle.ListEyeSize)),
                Row(GoldText, Mark.Count("3 / 4", IconStyle.NearDone)),
                Row("Under HERE: adds it to the list.", Mark.Count(IconStyle.AddGlyph, IconStyle.NearDone)),
                Tip("Click a name to see it in the Inspector. Right-click for more.")),
            new Group(
                "Move and resize",
                Tip("Drag the top bar to move it, the bottom right corner to resize it."),
                Tip("Fit to content: the corner sets the most rows it shows."),
                Tip($"Double-click the corner to go back to {WindowFit.DefaultMaxRows} rows."),
                Tip("Fixed: double-click the corner for the standard height."),
                Tip("Pick one in Settings, under Target List. The width stays yours."),
                Tip("All of this works with the background off, too.")));

        private static readonly Page Inspector = new Page(
            "Help: Inspector",
            "How the Inspector works",
            new Group(
                "At the top",
                Row("Stops showing this item.", Mark.Icon(IconStyle.ClearFile, IconStyle.ClearIconSize)),
                Row(OverlayText, Mark.Icon(IconStyle.OverlayFile, IconStyle.TitleIconSize))),
            new Group(
                "The numbered steps",
                Row("Done. The game says so.", Mark.Of(MarkKind.StepDone, "1")),
                Row("Ticked by you. Only Wisp knows.", Mark.Of(MarkKind.StepTicked, "2")),
                Row("Not done.", Mark.Of(MarkKind.StepTodo, "3")),
                Row("The step you're looking at. Click it again to go back.", Mark.Of(MarkKind.StepSelected, "4")),
                Tip("Click a step to see it. Right-click to tick it, or to undo that.")),
            new Group(
                "Lists and buttons",
                Row(
                    "Lit: on your Target List. Click it to change that.",
                    Mark.Icon(IconStyle.EyeOffFile, IconStyle.StoryEyeSize),
                    Mark.Icon(IconStyle.EyeOnFile, IconStyle.StoryEyeSize)),
                Row("Your progress isn't up to date, and why.", Mark.Word("Gold line", IconStyle.NearDone)),
                Tip("Click a name in a list to open it here, or a picture to enlarge it."),
                Tip("Track unfinished: adds what's left to your Target List."),
                Tip("Show or Hide points and paths: the route's markers in Pathing."),
                Tip("Copy waypoint: the one nearest to the closest step."),
                Tip("Copy name: to paste in the game's achievement search."),
                Tip("Wiki: opens the page in your browser."),
                Tip("Stop guiding to this pin: hides a pin you've done. Undo shows it.")),
            new Group(
                "Move and resize",
                Tip("Drag the top bar to move it. You can't drag its size."),
                Tip("Its height fits what it shows, or is fixed."),
                Tip("Pick one in Settings, under Inspector.")));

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

        private static Entry Tip(string text) => new Entry(text);

        public enum MarkKind
        {
            Icon,
            Route,
            Lock,
            Word,
            Count,
            Line,
            Arrow,
            FaintArrow,
            Arrived,
            Nearby,
            Strip,
            InEffect,
            SquareDone,
            SquareStarted,
            SquareTodo,
            Bar,
            StepDone,
            StepTicked,
            StepTodo,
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

            public int Height => this.Marks.Count == 0 ? TipHeight : this.Marks.Any(m => m.IsStep) ? StepRowHeight : RowHeight;

            public int Width => this.Marks.Count == 0 ? TipWidth : TextWidth;
        }

        public sealed class Mark
        {
            public MarkKind Kind { get; private set; }

            public string File { get; private set; }

            public string Text { get; private set; }

            // White: the icon's own colors, or the kind has a fixed look.
            public Color Color { get; private set; } = Color.White;

            // The width it takes; 0: as wide as its text.
            public int Size { get; private set; }

            public bool On { get; private set; }

            public GuidanceTier Tier { get; private set; }

            public bool IsStep => this.Kind >= MarkKind.StepDone;

            public static Mark Icon(string file, int size) => Icon(file, size, Color.White);

            public static Mark Icon(string file, int size, Color tint) => new Mark { Kind = MarkKind.Icon, File = file, Size = size, Color = tint };

            public static Mark Route(string file, bool on)
                => new Mark { Kind = MarkKind.Route, File = file, Size = IconStyle.RoutePartSize, On = on, Color = on ? IconStyle.RouteOn : IconStyle.RouteOff };

            public static Mark Lock(int size) => new Mark { Kind = MarkKind.Lock, File = IconStyle.LockFile, Size = size };

            public static Mark Word(string text, Color color) => new Mark { Kind = MarkKind.Word, Text = text, Color = color };

            public static Mark Count(string text, Color color) => new Mark { Kind = MarkKind.Count, Text = text, Color = color };

            // The line with the word the card shows for it.
            public static Mark Line(GuidanceTier tier)
            {
                var guidance = new GuidanceInfo { Tier = tier };
                return new Mark { Kind = MarkKind.Line, Tier = tier, Text = guidance.Label, Color = IconStyle.LineColor(guidance), Size = MarkWidth };
            }

            public static Mark Of(MarkKind kind, string text = null) => Of(kind, text, Color.White);

            public static Mark Of(MarkKind kind, string text, Color color) => new Mark { Kind = kind, Text = text, Color = color, Size = SizeOf(kind) };

            private static int SizeOf(MarkKind kind)
            {
                switch (kind)
                {
                    case MarkKind.Arrow:
                    case MarkKind.FaintArrow:
                    case MarkKind.Arrived:
                        return IconStyle.ArrowSize;
                    case MarkKind.Nearby:
                        return IconStyle.TitleIconSize;
                    case MarkKind.SquareDone:
                    case MarkKind.SquareStarted:
                    case MarkKind.SquareTodo:
                        return 9;
                    case MarkKind.StepDone:
                    case MarkKind.StepTicked:
                    case MarkKind.StepTodo:
                    case MarkKind.StepSelected:
                        return IconStyle.StepSize;
                    default:
                        return MarkWidth;
                }
            }
        }
    }
}
