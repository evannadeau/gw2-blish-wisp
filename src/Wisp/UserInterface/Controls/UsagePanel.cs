using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using System;
using Wisp.Services;

namespace Wisp.UserInterface.Controls
{
    // 0.31.0 (docs/USAGE-STATS.md): the usage stats on the Support page of the Settings tab, above the problem report form. UsageStats has the
    // state; it's read each frame, as sending and deleting finish on any thread.
    public sealed class UsagePanel : Panel
    {
        private const int LineHeight = 20;
        private const int ButtonHeight = 26;
        private const int Gap = 8;

        // Room under it, before the form.
        private const int Below = 24;

        private readonly UsageStats usage;
        private readonly Label about;
        private readonly Label keeping;
        private readonly Checkbox share;
        private readonly StandardButton see;
        private readonly ConfirmButton delete;
        private readonly Label message;
        private bool refreshing;

        public UsagePanel(UsageStats usage, Action seeWhatsSent, int width)
        {
            this.usage = usage;

            var heading = this.Text(UsageText.Heading, 0, LineHeight, UiStyle.Accent);
            heading.Font = UiStyle.SectionFont;
            var top = LineHeight + Gap;

            // Two lines at a usual width, three at the smallest.
            this.about = this.Text(UsageText.About, top, 3 * LineHeight, UiStyle.TextSecondary);
            top += (3 * LineHeight) + 2;
            this.keeping = this.Text(UsageText.Keeping, top, LineHeight, UiStyle.TextSecondary);
            top += LineHeight + Gap;

            this.share = new Checkbox { Parent = this, Text = UsageText.Yes, Location = new Point(4, top) };
            this.share.CheckedChanged += (s, e) =>
            {
                if (!this.refreshing)
                {
                    this.usage.Answer(this.share.Checked);
                    this.Refresh();
                }
            };
            top += LineHeight + Gap;

            this.see = new StandardButton { Parent = this, Text = UsageText.See, Location = new Point(0, top), Size = new Point(160, ButtonHeight) };
            this.see.Click += (s, e) => seeWhatsSent();

            // It doesn't throw. The first part runs before it gives the main thread back, so the button is off right away.
            this.delete = new ConfirmButton(UsageText.Delete, UsageText.DeleteAgain, () => _ = this.usage.DeleteAsync())
            {
                Parent = this,
                Location = new Point(160 + Gap, top),
                Size = new Point(180, ButtonHeight),
                BasicTooltipText = UsageText.DeleteTooltip,
            };
            top += ButtonHeight + Gap;

            this.message = this.Text(string.Empty, top, 2 * LineHeight, UiStyle.TextPrimary);
            this.Height = top + (2 * LineHeight) + Below;
            this.Width = width;
            this.Refresh();
        }

        private Label Text(string text, int top, int height, Color color) => new Label
        {
            Parent = this,
            Text = text,
            Location = new Point(4, top),
            Height = height,
            VerticalAlignment = VerticalAlignment.Top,
            Font = UiStyle.BodyFont,
            TextColor = color,
            WrapText = height > LineHeight,
            AutoSizeWidth = height <= LineHeight,
        };

        public override void UpdateContainer(GameTime gameTime)
        {
            base.UpdateContainer(gameTime);
            this.Refresh();
        }

        private void Refresh()
        {
            var now = this.usage.Now;

            // Also back to where it was, when the choice couldn't be saved.
            this.refreshing = true;
            this.share.Checked = now.Sharing;
            this.refreshing = false;

            this.share.Enabled = now.CanAnswer;
            this.delete.Enabled = now.CanDelete;
            this.message.Text = now.Message;
        }

        protected override void OnResized(ResizedEventArgs e)
        {
            base.OnResized(e);

            // Not yet while it's being built.
            if (this.message != null)
            {
                this.about.Width = Math.Max(this.Width - 8, 0);
                this.message.Width = Math.Max(this.Width - 8, 0);
            }
        }
    }
}
