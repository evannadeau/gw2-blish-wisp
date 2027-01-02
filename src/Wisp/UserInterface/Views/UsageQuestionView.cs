using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Microsoft.Xna.Framework;
using System;
using System.Threading.Tasks;
using Wisp.Services;

namespace Wisp.UserInterface.Views
{
    // 0.31.0 (docs/USAGE-STATS.md): a tab of the Wisp window with the usage stats question above it, as WhatsNewView has its note. It goes away
    // when there's an answer, also one given on the Support page, and the tab below isn't built again.
    public class UsageQuestionView : View
    {
        private const int ButtonHeight = 26;
        private const int LineHeight = 20;

        // The same for all three, so neither answer stands out.
        private const int ButtonWidth = 160;

        private readonly IView inner;
        private readonly UsageStats usage;
        private readonly Action seeWhatsSent;
        private Container buildPanel;
        private Note note;
        private Label problem;
        private WhatsNewView.Host host;

        public UsageQuestionView(IView inner, UsageStats usage, Action seeWhatsSent)
        {
            this.inner = inner;
            this.usage = usage;
            this.seeWhatsSent = seeWhatsSent;
        }

        protected override Task<bool> Load(IProgress<string> progress) => this.inner.DoLoad(progress);

        protected override void Build(Container buildPanel)
        {
            this.buildPanel = buildPanel;
            this.note = new Note { Parent = buildPanel, BackgroundColor = UiStyle.CardBackground, Look = this.Follow };
            var top = UiStyle.CardPadding;
            var again = this.usage.Now.AsksAgain;

            var title = new Label
            {
                Parent = this.note,
                Text = again ? UsageText.QuestionAgain : UsageText.Question,
                Font = UiStyle.HeaderFont,
                Location = new Point(UiStyle.CardPadding, top),
                Height = ButtonHeight,
                AutoSizeWidth = true,
            };

            UiStyle.ApplyShadow(title, UiStyle.Accent);
            top += ButtonHeight + 2;

            foreach (var text in again ? UsageText.QuestionAgainLines : UsageText.QuestionLines)
            {
                var line = new Label
                {
                    Parent = this.note,
                    Text = text,
                    Font = UiStyle.BodyFont,
                    Location = new Point(UiStyle.CardPadding, top),
                    Height = LineHeight,
                    AutoSizeWidth = true,
                };

                UiStyle.ApplyTextPrimary(line);
                top += LineHeight;
            }

            top += UiStyle.Gutter;
            this.Button(UsageText.Yes, 0, top, () => this.usage.Answer(true));
            this.Button(UsageText.No, 1, top, () => this.usage.Answer(false));
            this.Button(UsageText.See, 2, top, this.seeWhatsSent);
            this.note.Height = top + ButtonHeight + UiStyle.CardPadding;

            // A yes that couldn't be saved. The note grows for it.
            this.problem = new Label
            {
                Parent = this.note,
                Location = new Point(UiStyle.CardPadding, top + ButtonHeight + UiStyle.Gutter),
                Height = LineHeight,
                AutoSizeWidth = true,
                Font = UiStyle.BodyFont,
                TextColor = UiStyle.Accent,
                Visible = false,
            };

            this.host = new WhatsNewView.Host { Parent = buildPanel };
            this.Layout();
            buildPanel.Resized += this.BuildPanel_Resized;
            this.inner.DoBuild(this.host);
        }

        private void Button(string text, int place, int top, Action click)
        {
            var button = new StandardButton
            {
                Parent = this.note,
                Text = text,
                Location = new Point(UiStyle.CardPadding + (place * (ButtonWidth + UiStyle.Gutter)), top),
                Size = new Point(ButtonWidth, ButtonHeight),
            };

            button.Click += (s, e) => click();
        }

        private void Follow()
        {
            if (!this.note.Visible)
            {
                return;
            }

            var now = this.usage.Now;
            if (!now.Asking)
            {
                this.note.Visible = false;
                this.Layout();
            }
            else if (now.Message == UsageText.YesNotSaved != this.problem.Visible)
            {
                this.problem.Visible = !this.problem.Visible;
                this.problem.Text = this.problem.Visible ? now.Message : string.Empty;
                this.note.Height += (this.problem.Visible ? 1 : -1) * (LineHeight + UiStyle.Gutter);
                this.Layout();
            }
        }

        private void BuildPanel_Resized(object sender, ResizedEventArgs e) => this.Layout();

        private void Layout()
        {
            var region = this.buildPanel.ContentRegion;
            var top = this.note.Visible ? this.note.Height + UiStyle.Gutter : 0;

            this.note.Width = region.Width;
            this.host.Location = new Point(0, top);
            this.host.Size = new Point(region.Width, Math.Max(region.Height - top, 0));
        }

        protected override void Unload()
        {
            if (this.buildPanel != null)
            {
                this.buildPanel.Resized -= this.BuildPanel_Resized;
            }

            // The controls are left to the window, as with the tab's own view.
            this.inner.DoUnload();
            base.Unload();
        }

        private sealed class Note : Panel
        {
            public Action Look { get; set; }

            public override void UpdateContainer(GameTime gameTime)
            {
                base.UpdateContainer(gameTime);
                this.Look?.Invoke();
            }
        }
    }
}
