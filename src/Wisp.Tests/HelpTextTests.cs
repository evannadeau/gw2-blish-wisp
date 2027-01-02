using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.Xna.Framework;
using Wisp.Models;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class HelpTextTests
    {
        // How far each character from space to ~ moves the pen in Blish's Menomonia 14 regular, the help window's text.
        private static readonly int[] Advances =
        {
            6, 3, 5, 9, 7, 10, 10, 3, 5, 5, 7, 7, 3, 6, 3, 8, 9, 5, 9, 8, 8, 8, 8, 9, 8, 8, 3, 3, 7, 8, 7, 6,
            12, 9, 9, 10, 10, 8, 8, 10, 10, 4, 4, 9, 8, 13, 10, 11, 8, 11, 9, 9, 10, 10, 9, 16, 9, 9, 9, 5, 8, 5, 7, 17,
            7, 8, 8, 8, 8, 8, 6, 8, 8, 4, 4, 8, 4, 13, 8, 8, 8, 8, 5, 7, 6, 8, 8, 13, 8, 8, 8, 5, 4, 5, 8,
        };

        public static IEnumerable<object[]> Topics => Enum.GetValues(typeof(HelpTopic)).Cast<HelpTopic>().Select(t => new object[] { t });

        private static IEnumerable<HelpText.Entry> Entries(HelpTopic topic) => HelpText.For(topic).Groups.SelectMany(g => g.Entries);

        private static IEnumerable<HelpText.Mark> Marks(HelpTopic topic) => Entries(topic).SelectMany(e => e.Marks);

        private static IEnumerable<HelpText.Mark> AllMarks => Enum.GetValues(typeof(HelpTopic)).Cast<HelpTopic>().SelectMany(Marks);

        [Fact]
        public void EveryTopicHasItsOwnPageAndTooltip()
        {
            var pages = Enum.GetValues(typeof(HelpTopic)).Cast<HelpTopic>().Select(HelpText.For).ToList();

            Assert.Equal(4, pages.Select(p => p.Title).Distinct().Count());
            Assert.Equal(4, pages.Select(p => p.Tooltip).Distinct().Count());
        }

        [Theory]
        [InlineData(MainWindowTabs.Story, HelpTopic.Story)]
        [InlineData(MainWindowTabs.Here, HelpTopic.Cards)]
        [InlineData(MainWindowTabs.ClosestToDone, HelpTopic.Cards)]
        [InlineData(MainWindowTabs.AllAchievements, HelpTopic.Cards)]
        public void TheWispWindowsButtonExplainsTheTab(string tab, HelpTopic topic) => Assert.Equal(topic, HelpText.ForTab(tab));

        [Fact]
        public void TheSettingsTabHasNoHelp() => Assert.Null(HelpText.ForTab(MainWindowTabs.Settings));

        [Fact]
        public void EveryGuidanceColorHasItsLine()
        {
            foreach (var tier in Enum.GetValues(typeof(GuidanceTier)).Cast<GuidanceTier>().Where(t => t != GuidanceTier.None))
            {
                var guidance = new GuidanceInfo { Tier = tier };
                var mark = Assert.Single(Marks(HelpTopic.Cards), m => m.Kind == HelpText.MarkKind.Line && m.Tier == tier);

                Assert.Equal(IconStyle.LineColor(guidance), mark.Color);

                // A card shows its route icons there, and the word only where it has no route to switch.
                var hasRoute = tier == GuidanceTier.Tagged || tier == GuidanceTier.Route;
                Assert.Equal(hasRoute, mark.HasRouteIcons);
                Assert.Equal(hasRoute ? null : guidance.Label, mark.Text);
            }
        }

        [Fact]
        public void TheLineKeepsTheGuidanceColors()
        {
            Assert.Equal(GuidanceStyle.Tagged, IconStyle.LineColor(new GuidanceInfo { Tier = GuidanceTier.Tagged }));
            Assert.Equal(GuidanceStyle.Coordinate, IconStyle.LineColor(new GuidanceInfo { Tier = GuidanceTier.Coordinate }));
            Assert.Equal(GuidanceStyle.Route, IconStyle.LineColor(new GuidanceInfo { Tier = GuidanceTier.Route }));
            Assert.Equal(GuidanceStyle.Area, IconStyle.LineColor(new GuidanceInfo { Tier = GuidanceTier.Area }));
            Assert.Equal(IconStyle.Border, IconStyle.LineColor(GuidanceInfo.None));
        }

        // A new icon file without an explanation fails here, unless it says itself what it is. So does a kind of mark nothing uses.
        [Fact]
        public void EveryIconIsExplainedOrExplainsItself()
        {
            var files = typeof(IconStyle).GetFields(BindingFlags.Public | BindingFlags.Static)
                .Where(f => f.Name.EndsWith("File", StringComparison.Ordinal))
                .Select(f => (string)f.GetRawConstantValue())
                .ToList();

            Assert.Equal(15, files.Count);
            Assert.Equal(new[] { IconStyle.LockFile, IconStyle.OpenWispFile, IconStyle.ClearFile }, files.Except(AllMarks.Select(m => m.File)));
            Assert.Empty(Enum.GetValues(typeof(HelpText.MarkKind)).Cast<HelpText.MarkKind>().Except(AllMarks.Select(m => m.Kind)));
        }

        [Theory]
        [InlineData(HelpTopic.Cards, IconStyle.EyeOffFile, IconStyle.EyeOnFile, IconStyle.AllEyeOffFile, IconStyle.AllEyeOnFile, IconStyle.RoutePointsFile, IconStyle.RoutePathsFile, IconStyle.BadgeMasteryFile, IconStyle.BadgeTitleFile, IconStyle.BadgeItemFile)]
        [InlineData(HelpTopic.Story, IconStyle.EyeOffFile, IconStyle.EyeOnFile)]
        [InlineData(HelpTopic.TargetList, IconStyle.WaypointFile, IconStyle.OverlayFile, IconStyle.GuideFile, IconStyle.EyeOnFile)]
        [InlineData(HelpTopic.Inspector, IconStyle.OverlayFile, IconStyle.EyeOffFile, IconStyle.EyeOnFile, IconStyle.BadgeMasteryFile, IconStyle.BadgeTitleFile, IconStyle.BadgeItemFile)]
        public void EachWindowsIconsAreOnItsOwnPage(HelpTopic topic, params string[] files)
            => Assert.Equal(files.OrderBy(f => f), Marks(topic).Select(m => m.File).Where(f => f != null).Distinct().OrderBy(f => f));

        [Theory]
        [InlineData(IconStyle.RoutePointsFile)]
        [InlineData(IconStyle.RoutePathsFile)]
        public void ARouteIconIsShownOffAndOn(string file)
        {
            var marks = Marks(HelpTopic.Cards).Where(m => m.File == file).ToList();

            Assert.Equal(new[] { false, true }, marks.Select(m => m.On));
            Assert.Equal(new[] { IconStyle.RouteOff, IconStyle.RouteOn }, marks.Select(m => m.Color));
        }

        // Off is a plain gray that shows on the card (0.33.0), and differs from on in brightness, not only in color.
        [Fact]
        public void RouteOffIsGrayReadableAndUnlikeOn()
        {
            var card = new Color(24, 24, 24);

            Assert.True(IconStyle.RouteOff.R == IconStyle.RouteOff.G && IconStyle.RouteOff.G == IconStyle.RouteOff.B);
            Assert.True(Contrast(IconStyle.RouteOff, card) >= 3);
            Assert.True(Contrast(IconStyle.RouteOn, IconStyle.RouteOnBox) >= 3);
            Assert.True(Contrast(IconStyle.RouteOn, IconStyle.RouteOff) >= 2);
        }

        // 1.1.0: a badge shows on the card, on a finished one's green too, and is brighter than a route icon that's off.
        [Fact]
        public void ABadgeIsReadableAndUnlikeSomethingThatsOff()
        {
            Assert.True(Contrast(IconStyle.Badge, new Color(24, 24, 24)) >= 4.5);
            Assert.True(Contrast(IconStyle.Badge, new Color(66, 92, 62)) >= 4.5);
            Assert.True(Contrast(IconStyle.Badge, IconStyle.RouteOff) >= 2);
        }

        [Theory]
        [InlineData(HelpTopic.Cards)]
        [InlineData(HelpTopic.Inspector)]
        public void TheBadgesShareOneLine(HelpTopic topic)
        {
            var entry = Assert.Single(Entries(topic), e => e.Marks.Any(m => m.File == IconStyle.BadgeTitleFile));

            Assert.Equal(new[] { IconStyle.BadgeMasteryFile, IconStyle.BadgeTitleFile, IconStyle.BadgeItemFile }, entry.Marks.Select(m => m.File));
            Assert.All(entry.Marks, m => Assert.Equal(IconStyle.Badge, m.Color));
        }

        // 0.33.1: a step ticked by hand is solid blue with a readable number: not the green of a confirmed one, nor the route icons' blue.
        [Fact]
        public void ATickedStepIsBlueAndItsNumberReadable()
        {
            var (ticked, done) = (IconStyle.StepTicked, IconStyle.StepDone);

            Assert.Equal(255, ticked.A);
            Assert.True(ticked.B > ticked.G && ticked.G > ticked.R);
            Assert.True(done.G > done.R && done.G > done.B);
            Assert.True(Contrast(IconStyle.StepTickedText, ticked) >= 4.5);
            Assert.True(Contrast(IconStyle.RouteOn, ticked) >= 2);
        }

        [Fact]
        public void TheInspectorPageSaysWhatATickIsFor()
        {
            var texts = Entries(HelpTopic.Inspector).Select(e => e.Text).ToList();

            Assert.Contains("Wisp skips ticked steps and leads to the next closest one.", texts);
            Assert.Contains("Ticked by you. Green once the game confirms it.", texts);
            Assert.Contains("Right-click to tick or untick, if the tooltip offers it.", texts);
            Assert.DoesNotContain(texts, t => t.Contains("cream"));
        }

        // 0.33.2.
        [Fact]
        public void TheInspectorPageSaysHowToStopTheGuiding()
        {
            var entries = Entries(HelpTopic.Inspector).ToList();

            Assert.Contains("Led back to a finished step? Go there and right-click it.", entries.Select(e => e.Text));
            Assert.Contains("Stop guiding to this pin or trail: Undo brings it back.", entries.Select(e => e.Text));
            Assert.Equal("Confirmed, and you stopped the guiding to it.", entries.Single(e => e.Marks.Any(m => m.Kind == HelpText.MarkKind.StepDoneAndStopped)).Text);
        }

        // The bar at the bottom of a step leaves its number free: 10 px of digits in the middle of 24.
        [Fact]
        public void TheBarLeavesTheNumberReadable()
            => Assert.InRange(IconStyle.StepBarHeight, 3, (24 - 10) / 2);

        [Theory]
        [MemberData(nameof(Topics))]
        public void EveryTextFitsOnItsLine(HelpTopic topic)
        {
            foreach (var entry in Entries(topic))
            {
                // A few px spare for the shadow and for what the game rounds.
                Assert.True(Width(entry.Text) <= entry.Width - 4, $"{Width(entry.Text)} px: {entry.Text}");
            }
        }

        [Theory]
        [MemberData(nameof(Topics))]
        public void TheMarksFitInTheirColumn(HelpTopic topic)
        {
            foreach (var entry in Entries(topic).Where(e => e.Marks.Count > 0))
            {
                // A count is bold, a little wider: 2 px a character.
                var width = entry.Marks.Sum(m => m.Size > 0 ? m.Size : Width(m.Text) + (m.Kind == HelpText.MarkKind.Count ? m.Text.Length * 2 : 0)) + ((entry.Marks.Count - 1) * HelpText.MarkGap);

                Assert.True(width <= HelpText.MarkWidth, entry.Text);
                Assert.All(entry.Marks, m => Assert.True(m.Size <= entry.Height || m.Size == HelpText.MarkWidth));
            }
        }

        // The smallest Wisp window is 680 high, and the help never needs to scroll.
        [Theory]
        [MemberData(nameof(Topics))]
        public void ThePageFitsWithoutScrolling(HelpTopic topic)
            => Assert.True(HelpText.For(topic).WindowHeight <= 680, $"{HelpText.For(topic).WindowHeight} px");

        [Theory]
        [MemberData(nameof(Topics))]
        public void TheWordsArePlain(HelpTopic topic)
        {
            var page = HelpText.For(topic);
            var texts = Entries(topic).Select(e => e.Text).Concat(page.Groups.Select(g => g.Heading)).Concat(new[] { page.Title, page.Tooltip }).ToList();

            Assert.Equal(texts.Count, texts.Distinct().Count());

            // ASCII only: no em dashes, and nothing Blish's fonts can't draw.
            Assert.All(texts, t => Assert.All(t, c => Assert.InRange(c, ' ', '~')));
            Assert.All(texts, t => Assert.DoesNotContain("colour", t));
        }

        [Theory]
        [InlineData(100, 1000, 1008 + 100)]
        [InlineData(900, 1000, 900 - 8 - HelpText.WindowWidth)]
        [InlineData(300, 1400, 1920 - HelpText.WindowWidth)]
        public void ItOpensBesideItsWindow(int ownerX, int ownerWidth, int x)
            => Assert.Equal(x, HelpText.Place(ownerX, 50, ownerWidth, 600, 1920, 1080).X);

        [Fact]
        public void ItStaysOnTheScreen()
        {
            Assert.Equal(480, HelpText.Place(0, 900, 300, 600, 1920, 1080).Y);
            Assert.Equal(0, HelpText.Place(0, 300, 300, 600, 1280, 500).Y);
            Assert.Equal(0, HelpText.Place(100, 0, 200, 600, 300, 500).X);
        }

        [Theory]
        [InlineData(GuidanceTier.Tagged, false, false, "These markers disappear as you finish them.")]
        [InlineData(GuidanceTier.Tagged, false, true, "These paths disappear as you finish them.")]
        [InlineData(GuidanceTier.Tagged, true, false, "Some of these markers may stay when you finish a step.")]
        [InlineData(GuidanceTier.Route, true, false, "These markers stay when you finish a step.")]
        [InlineData(GuidanceTier.Route, true, true, "These paths stay when you finish a step.")]
        public void TheRouteIconsTooltipSaysWhatTheMarkersDo(GuidanceTier tier, bool hasRoute, bool paths, string expected)
            => Assert.Equal(expected, new GuidanceInfo { Tier = tier, HasRoute = hasRoute }.DescribeMarkers(paths));

        private static int Width(string text) => text.Sum(c => c >= ' ' && c <= '~' ? Advances[c - ' '] : 8);

        private static double Contrast(Color a, Color b)
        {
            var (x, y) = (Luminance(a), Luminance(b));
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        private static double Luminance(Color c)
        {
            double Linear(byte v) => v / 255.0 <= 0.03928 ? v / 255.0 / 12.92 : Math.Pow(((v / 255.0) + 0.055) / 1.055, 2.4);
            return (0.2126 * Linear(c.R)) + (0.7152 * Linear(c.G)) + (0.0722 * Linear(c.B));
        }
    }
}
