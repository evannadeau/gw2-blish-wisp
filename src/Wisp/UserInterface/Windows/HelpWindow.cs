using System;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoGame.Extended.BitmapFonts;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Services;
using Wisp.UserInterface.Controls;

namespace Wisp.UserInterface.Windows
{
    // 0.33.0: what a window's "?" opens: its icons and colors, drawn the way the window draws them, each with a few words (HelpText).
    // One window for all of them. It remembers nothing; Esc and the close button close it like any other.
    public class HelpWindow : WindowBase2
    {
        private static HelpWindow current;

        private readonly HelpTopic topic;

        private HelpWindow(HelpTopic topic, Control owner)
        {
            this.topic = topic;
            var page = HelpText.For(topic);
            var height = page.WindowHeight;
            var body = height - WindowTopLayout.TitleBarHeight;

            // Blish adds the title bar's height to the region's.
            this.ConstructWindow(Textures.GetRefTexture("window_blank.png"), new Rectangle(0, 0, HelpText.WindowWidth, body), new Rectangle(0, 0, HelpText.WindowWidth, body));
            this.ContentRegion = new Rectangle(HelpText.Pad, WindowTopLayout.TitleBarHeight + HelpText.TopPad, HelpText.TipWidth, page.ContentHeight);
            this.Title = page.Title;
            this.Parent = GameService.Graphics.SpriteScreen;
            this.CanClose = true;
            this.Id = "wisp_help";

            var screen = GameService.Graphics.SpriteScreen.Size;
            var place = HelpText.Place(owner.Left, owner.Top, owner.Width, height, screen.X, screen.Y);
            this.Location = new Point(place.X, place.Y);

            _ = new HelpPage(page) { Parent = this, Size = new Point(HelpText.TipWidth, page.ContentHeight) };
            this.BuildSteps(page);
        }

        // Set by the module at load.
        public static ITextureService Textures { get; set; }

        // The same "?" again closes it; another one shows its own.
        public static void Toggle(HelpTopic topic, Control owner)
        {
            var close = current != null && current.Visible && current.topic == topic;
            CloseCurrent();

            if (!close)
            {
                current = new HelpWindow(topic, owner);
                current.Show();
            }
        }

        // Called from Module.Unload too: the static would otherwise keep the window past the module's lifetime.
        public static void CloseCurrent()
        {
            current?.Dispose();
            current = null;
        }

        // The Inspector's steps are panels there too.
        private void BuildSteps(HelpText.Page page)
        {
            foreach (var (entry, y) in Rows(page))
            {
                foreach (var mark in entry.Marks.Where(m => m.IsStep))
                {
                    var state = mark.Kind == HelpText.MarkKind.StepDone ? InspectorWindow.ChipState.Confirmed
                        : mark.Kind == HelpText.MarkKind.StepTicked ? InspectorWindow.ChipState.TickedByYou
                        : InspectorWindow.ChipState.NotDone;
                    _ = InspectorWindow.BuildChip(
                        this,
                        int.Parse(mark.Text),
                        state,
                        mark.Kind == HelpText.MarkKind.StepSelected,
                        UiStyle.BodyFont,
                        new Point((HelpText.MarkWidth - IconStyle.StepSize) / 2, y + ((entry.Height - IconStyle.StepSize) / 2)));
                }
            }
        }

        // Every entry with its top.
        private static System.Collections.Generic.IEnumerable<(HelpText.Entry Entry, int Y)> Rows(HelpText.Page page)
        {
            var y = 0;

            foreach (var group in page.Groups)
            {
                y += HelpText.HeadingHeight;

                foreach (var entry in group.Entries)
                {
                    yield return (entry, y);
                    y += entry.Height;
                }

                y += HelpText.GroupGap;
            }
        }

        public override void PaintBeforeChildren(SpriteBatch spriteBatch, Rectangle bounds)
        {
            WindowBodyPainter.PaintBody(spriteBatch, this, WindowBodyPainter.BodyRegion(this), showLeftAccent: false);
            base.PaintBeforeChildren(spriteBatch, bounds);
        }

        protected override void DisposeControl()
        {
            if (current == this)
            {
                current = null;
            }

            base.DisposeControl();
        }

        // Paints everything but the steps.
        private sealed class HelpPage : Control
        {
            private readonly HelpText.Page page;

            public HelpPage(HelpText.Page page)
            {
                this.page = page;
            }

            protected override CaptureType CapturesInput() => CaptureType.None;

            protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds)
            {
                var y = 0;

                foreach (var group in this.page.Groups)
                {
                    this.DrawText(spriteBatch, group.Heading, UiStyle.SectionFont, new Rectangle(0, y, bounds.Width, HelpText.HeadingHeight), UiStyle.Accent);
                    y += HelpText.HeadingHeight + group.Entries.Sum(e => e.Height) + HelpText.GroupGap;
                }

                foreach (var (entry, top) in Rows(this.page))
                {
                    var x = HelpText.TipWidth - entry.Width;
                    this.DrawText(spriteBatch, entry.Text, UiStyle.BodyFont, new Rectangle(x, top, entry.Width, entry.Height), UiStyle.TextPrimary);
                    this.DrawMarks(spriteBatch, entry, top);
                }
            }

            // Centered in the column in front of the text.
            private void DrawMarks(SpriteBatch spriteBatch, HelpText.Entry entry, int top)
            {
                var x = (HelpText.MarkWidth - (entry.Marks.Sum(WidthOf) + (Math.Max(entry.Marks.Count - 1, 0) * HelpText.MarkGap))) / 2;

                foreach (var mark in entry.Marks)
                {
                    var width = WidthOf(mark);
                    this.DrawMark(spriteBatch, mark, new Rectangle(x, top, width, entry.Height));
                    x += width + HelpText.MarkGap;
                }
            }

            private static BitmapFont FontOf(HelpText.Mark mark) => mark.Kind == HelpText.MarkKind.Count ? UiStyle.NumeralFont : UiStyle.BodyFont;

            private static int WidthOf(HelpText.Mark mark)
                => mark.Size > 0 ? mark.Size : (int)Math.Ceiling(FontOf(mark).MeasureString(mark.Text).Width);

            private void DrawMark(SpriteBatch spriteBatch, HelpText.Mark mark, Rectangle row)
            {
                // The square it's drawn in, in the middle of the row.
                var box = new Rectangle(row.X, row.Y + ((row.Height - mark.Size) / 2), mark.Size, mark.Size);
                var band = new Rectangle(row.X, row.Y + 2, row.Width, row.Height - 4);

                switch (mark.Kind)
                {
                    case HelpText.MarkKind.Icon:
                        var icon = Textures?.GetRefTexture(mark.File);
                        if (icon != null && icon.HasTexture)
                        {
                            spriteBatch.DrawOnCtrl(this, icon, box, mark.Color);
                        }

                        break;
                    case HelpText.MarkKind.Route:
                        RoutePartButton.Draw(spriteBatch, this, Textures?.GetRefTexture(mark.File), box, mark.On, false);
                        break;
                    case HelpText.MarkKind.Lock:
                        AchievementLock.Draw(spriteBatch, this, box);
                        break;
                    case HelpText.MarkKind.Word:
                    case HelpText.MarkKind.Count:
                        this.DrawText(spriteBatch, mark.Text, FontOf(mark), row, mark.Color);
                        break;
                    case HelpText.MarkKind.Line:
                        // The top of a card, with the word it shows.
                        spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, band, UiStyle.CardBackground);
                        spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(band.X, band.Y, band.Width, IconStyle.LineHeight), mark.Color);
                        this.DrawText(spriteBatch, mark.Text, UiStyle.BodyFont, new Rectangle(band.X, band.Y + IconStyle.LineHeight, band.Width, band.Height - IconStyle.LineHeight), mark.Color, HorizontalAlignment.Center);
                        break;
                    case HelpText.MarkKind.Arrow:
                        this.DrawArrow(spriteBatch, box, 0.8f, 1f);
                        break;
                    case HelpText.MarkKind.FaintArrow:
                        this.DrawArrow(spriteBatch, box, 0.8f, BearingArrow.FaintStrength);
                        break;
                    case HelpText.MarkKind.Arrived:
                        this.DrawArrow(spriteBatch, box, null, 1f);
                        break;
                    case HelpText.MarkKind.Nearby:
                        AchievementTrackWindow.DrawNearby(spriteBatch, this, row.Center, mark.Text, false);
                        break;
                    case HelpText.MarkKind.Strip:
                        spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, band, UiStyle.GuideStrip);
                        this.DrawArrow(spriteBatch, new Rectangle(band.X + 4, row.Y + ((row.Height - BearingArrow.Side) / 2), BearingArrow.Side, BearingArrow.Side), 0.8f, 1f);
                        break;
                    case HelpText.MarkKind.InEffect:
                        StoryTreeRow.DrawInEffect(spriteBatch, this, band);
                        this.DrawText(spriteBatch, mark.Text, UiStyle.BodyFont, band, mark.Color, HorizontalAlignment.Center);
                        break;
                    case HelpText.MarkKind.SquareDone:
                    case HelpText.MarkKind.SquareStarted:
                    case HelpText.MarkKind.SquareTodo:
                        StoryTreeRow.DrawSquare(spriteBatch, this, box, mark.Kind == HelpText.MarkKind.SquareDone, mark.Kind == HelpText.MarkKind.SquareStarted);
                        break;
                    case HelpText.MarkKind.Bar:
                        var bar = new Rectangle(row.X, row.Y + (row.Height / 2) - 2, row.Width, 4);
                        spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, bar, UiStyle.PipTodo);
                        spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(bar.X, bar.Y, bar.Width * 2 / 3, bar.Height), mark.Color);
                        break;
                }
            }

            private void DrawArrow(SpriteBatch spriteBatch, Rectangle box, float? radians, float strength)
            {
                var origin = this.AbsoluteBounds.Location;
                BearingArrow.Draw(spriteBatch, new Rectangle(origin.X + box.X, origin.Y + box.Y, box.Width, box.Height), radians, this.AbsoluteOpacity() * strength);
            }

            private void DrawText(SpriteBatch spriteBatch, string text, BitmapFont font, Rectangle box, Color color, HorizontalAlignment align = HorizontalAlignment.Left)
            {
                if (string.IsNullOrEmpty(text))
                {
                    return;
                }

                spriteBatch.DrawStringOnCtrl(this, text, font, new Rectangle(box.X + 1, box.Y + 1, box.Width, box.Height), UiStyle.ShadowColor, false, align);
                spriteBatch.DrawStringOnCtrl(this, text, font, box, color, false, align);
            }
        }
    }
}
