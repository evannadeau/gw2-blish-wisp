using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using System;
using Wisp.Services;

namespace Wisp.UserInterface.Controls
{
    // 0.30.0 (docs/DIAGNOSTICS-DESIGN.md): the problem report form, on the Support page of the Settings tab. SupportForm has the state, since these controls are
    // gone whenever another page or tab is opened. It's read each frame, as a report can finish on any thread.
    public sealed class ReportForm : Panel
    {
        private const int LabelWidth = 160;
        private const int RowGap = 8;
        private const int LineHeight = 20;
        private const int ButtonHeight = 26;
        private const int MostBoxWidth = 620;

        // A result takes up to three lines.
        private const int ResultHeight = 3 * LineHeight;

        private readonly SupportForm form;
        private readonly Label whatLabel;
        private readonly Label doingLabel;
        private readonly Label contactLabel;
        private readonly WrappingTextBox what;
        private readonly WrappingTextBox doing;
        private readonly TextBox contact;
        private readonly Label sentAlong;
        private readonly Label noNames;
        private readonly StandardButton submit;
        private readonly Label result;

        // What the boxes had when they were last looked at, and which emptying of the form they've followed.
        private SupportAnswers seen;
        private int seenCleared;

        public ReportForm(SupportForm form, int width)
        {
            this.form = form;
            this.Width = width;

            var heading = this.Line(SupportText.Heading, 0, UiStyle.Accent);
            heading.Font = UiStyle.SectionFont;

            this.whatLabel = this.Line(SupportText.WhatLabel, 0, UiStyle.TextPrimary);
            this.what = new WrappingTextBox(4) { Parent = this, MaxLength = SupportText.MaxAnswer };
            this.doingLabel = this.Line(SupportText.DoingLabel, 0, UiStyle.TextPrimary);
            this.doing = new WrappingTextBox(3) { Parent = this, MaxLength = SupportText.MaxAnswer };
            this.contactLabel = this.Line(SupportText.ContactLabel, 0, UiStyle.TextPrimary);
            this.contact = new TextBox { Parent = this, MaxLength = SupportText.MaxContact, PlaceholderText = SupportText.ContactHint };
            this.sentAlong = this.Line(SupportText.SentAlong, 0, UiStyle.TextSecondary);
            this.noNames = this.Line(SupportText.NoNames, 0, UiStyle.TextSecondary);
            this.submit = new StandardButton { Parent = this, Text = SupportText.Submit, Size = new Point(160, ButtonHeight), BasicTooltipText = SupportText.SubmitTooltip };
            this.result = this.Line(string.Empty, 0, UiStyle.TextPrimary);
            this.result.WrapText = true;
            this.result.Height = ResultHeight;

            this.submit.Click += (s, e) => this.Submit();

            this.Fill(this.form.Now);
            this.Refresh();
        }

        private Label Line(string text, int top, Color color) => new Label
        {
            Parent = this,
            Text = text,
            Location = new Point(4, top),
            Size = new Point(LabelWidth, LineHeight),
            VerticalAlignment = VerticalAlignment.Top,
            Font = UiStyle.BodyFont,
            TextColor = color,
        };

        private void Submit()
        {
            this.Take();

            // Its first part runs before it gives the main thread back, so the button is off right away. It doesn't throw.
            _ = this.form.SubmitAsync();
            this.Refresh();
        }

        public override void UpdateContainer(GameTime gameTime)
        {
            base.UpdateContainer(gameTime);
            this.Take();
            this.Refresh();
        }

        // Read here and not in the boxes' TextChanged, which a paste raises on another thread.
        private void Take()
        {
            var (what, doing, contact) = (this.what.Text, this.doing.Text, this.contact.Text);

            if (what == this.seen.What && doing == this.seen.Doing && contact == this.seen.Contact)
            {
                return;
            }

            this.seen = new SupportAnswers(what, doing, contact);
            if (!this.form.Write(this.seen, this.seenCleared))
            {
                this.Fill(this.form.Now);
            }
        }

        private void Fill(SupportForm.State now)
        {
            this.what.Text = now.Answers.What;
            this.doing.Text = now.Answers.Doing;
            this.contact.Text = now.Answers.Contact;
            this.seen = now.Answers;
            this.seenCleared = now.Cleared;
        }

        private void Refresh()
        {
            var now = this.form.Now;

            if (now.Cleared != this.seenCleared)
            {
                this.Fill(now);
            }

            foreach (var box in new TextInputBase[] { this.what, this.doing, this.contact })
            {
                if (now.Sending && box.Focused)
                {
                    box.UnsetFocus();
                }

                box.Enabled = !now.Sending;
            }

            this.submit.Enabled = now.CanSubmit;
            this.result.Text = now.Message;
            this.Arrange();
        }

        protected override void OnResized(ResizedEventArgs e)
        {
            base.OnResized(e);

            // Not yet while it's being built.
            if (this.seen != null)
            {
                this.Arrange();
            }
        }

        // The boxes grow with their text, and what's under them moves down.
        private void Arrange()
        {
            var boxWidth = MathHelper.Clamp(this.Width - LabelWidth - 4, 100, MostBoxWidth);
            var top = LineHeight + RowGap;

            void Row(Label label, TextInputBase box, Func<int> height)
            {
                label.Location = new Point(4, top + 5);
                box.Location = new Point(LabelWidth, top);
                box.Width = boxWidth;
                box.Height = height();
                top += box.Height + RowGap;
            }

            Row(this.whatLabel, this.what, () => this.what.WantedHeight);
            Row(this.doingLabel, this.doing, () => this.doing.WantedHeight);
            Row(this.contactLabel, this.contact, () => this.contact.Height);

            var full = Math.Max(this.Width - 8, 0);
            this.sentAlong.Location = new Point(4, top);
            this.sentAlong.Width = full;
            top += LineHeight;
            this.noNames.Location = new Point(4, top);
            this.noNames.Width = full;
            top += LineHeight + RowGap;
            this.submit.Location = new Point(0, top);
            top += ButtonHeight + RowGap;
            this.result.Location = new Point(4, top);
            this.result.Width = full;
            this.Height = top + ResultHeight;
        }

        protected override void DisposeControl()
        {
            this.Take();
            base.DisposeControl();
        }
    }
}
