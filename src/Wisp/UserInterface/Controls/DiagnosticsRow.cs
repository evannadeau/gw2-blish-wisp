using System;
using System.Threading.Tasks;
using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Wisp.Services;

namespace Wisp.UserInterface.Controls
{
    // 0.29.0 (docs/DIAGNOSTICS-DESIGN.md): the last row of the General settings page. The state is in the service, since a resize or
    // another page builds this row again while the file is being saved.
    public sealed class DiagnosticsRow : Panel
    {
        public const string ButtonText = "Save diagnostics file";
        public const string About = "Saves one text file for a bug report and opens its folder. Nothing is sent.";
        public const string ButtonTooltip = "The file has Wisp's log and settings, and all warnings and errors in Blish's log.\nCharacter and account names, your home folder and API keys are replaced.\nLook through it before you share it.";

        private const int ButtonHeight = 26;
        private const int LineHeight = 20;
        private const double RefreshSeconds = 0.25;

        private readonly DiagnosticsService service;
        private readonly StandardButton button;
        private readonly Label result;
        private double sinceRefresh;

        public DiagnosticsRow(DiagnosticsService service, int width)
        {
            this.service = service;

            // Measured here: a label's own auto height lands a frame later.
            var aboutHeight = (int)Math.Ceiling(UiStyle.BodyFont.MeasureString(DrawUtil.WrapText(UiStyle.BodyFont, About, width - 8)).Height) + 4;
            this.Size = new Point(width, aboutHeight + ButtonHeight + (2 * LineHeight) + 8);

            _ = this.Line(About, 0, aboutHeight, UiStyle.TextSecondary);

            this.button = new StandardButton
            {
                Parent = this,
                Text = ButtonText,
                Location = new Point(0, aboutHeight),
                Width = 180,
                Height = ButtonHeight,
                BasicTooltipText = ButtonTooltip,
            };
            this.button.Click += (s, e) => _ = this.SaveAsync();

            // Room for two lines: a failure says why.
            this.result = this.Line(string.Empty, aboutHeight + ButtonHeight + 4, 2 * LineHeight, UiStyle.TextPrimary);
            this.Refresh();
        }

        private Label Line(string text, int top, int height, Color color) => new Label
        {
            Parent = this,
            Text = text,
            Location = new Point(4, top),
            Width = Math.Max(this.Width - 8, 0),
            Height = height,
            WrapText = true,
            VerticalAlignment = VerticalAlignment.Top,
            Font = UiStyle.BodyFont,
            TextColor = color,
        };

        // SaveAsync never throws. Its first part runs before it gives the main thread back, so the button is off right away.
        private Task SaveAsync()
        {
            if (!this.button.Enabled)
            {
                return Task.CompletedTask;
            }

            var saving = this.service.SaveAsync();
            this.Refresh();
            return saving;
        }

        public override void UpdateContainer(GameTime gameTime)
        {
            base.UpdateContainer(gameTime);

            this.sinceRefresh += gameTime.ElapsedGameTime.TotalSeconds;
            if (this.sinceRefresh >= RefreshSeconds)
            {
                this.Refresh();
            }
        }

        private void Refresh()
        {
            this.sinceRefresh = 0;
            this.button.Enabled = !this.service.Busy;
            this.result.Text = this.service.Busy ? "Saving..." : this.service.LastResult ?? string.Empty;
        }
    }
}
