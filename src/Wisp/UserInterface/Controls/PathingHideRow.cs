using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using System;
using System.Threading.Tasks;
using Wisp.Interfaces;

namespace Wisp.UserInterface.Controls
{
    // 0.13.0 (docs/NO-SPOILERS-DESIGN.md): the No Spoilers buttons, since 0.22.0 under the loaded
    // Pathing profile on the Profiles settings page.
    // Three one-shot buttons and a result line. Greyed out while Pathing isn't ready, while Pack items is Leave alone,
    // and while a pass runs; the state is re-read twice a second, since Pathing can finish loading at any time.
    public class PathingHideRow : Panel
    {
        public const string HideAllText = "Hide all";
        public const string RestoreText = "Restore";
        public const string HideStoryText = "Hide story items";

        public const string HideAllTooltip = "Turn off every Pathing category. Wisp remembers what was on, for Restore.";
        public const string RestoreTooltip = "Turn back on what Wisp's Hide buttons turned off. Never turns anything off.";
        public const string HideStoryTooltip = "Turn off story categories only: story folders and Story Journal achievements.";

        private const int ButtonHeight = 26;
        private const double RefreshSeconds = 0.5;

        private readonly IPathingHideService hideService;
        private readonly StandardButton hideAll;
        private readonly StandardButton restore;
        private readonly StandardButton hideStory;
        private readonly Label result;
        private double sinceRefresh = RefreshSeconds;

        public PathingHideRow(IPathingHideService hideService, int width)
        {
            this.hideService = hideService;
            this.Width = width;
            this.Height = ButtonHeight + 26;

            this.hideAll = this.Button(HideAllText, HideAllTooltip, 0, 100, () => this.hideService.HideAllAsync());
            this.restore = this.Button(RestoreText, RestoreTooltip, 106, 100, () => this.hideService.RestoreAsync());
            this.hideStory = this.Button(HideStoryText, HideStoryTooltip, 212, 140, () => this.hideService.HideStoryAsync());

            this.result = new Label
            {
                Parent = this,
                Location = new Point(4, ButtonHeight + 4),
                Width = Math.Max(width - 8, 0),
                Height = 20,
                Font = UiStyle.BodyFont,
                TextColor = UiStyle.TextSecondary,
            };

            this.Refresh();
        }

        private StandardButton Button(string text, string tooltip, int x, int width, Func<Task<string>> run)
        {
            var button = new StandardButton
            {
                Parent = this,
                Text = text,
                Location = new Point(x, 0),
                Width = width,
                Height = ButtonHeight,
                BasicTooltipText = tooltip,
            };

            button.Click += async (s, e) =>
            {
                if (!button.Enabled)
                {
                    return;
                }

                this.result.Text = "Working...";
                this.SetEnabled(false, null);
                _ = await run();
                this.Refresh();
            };

            return button;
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
            var why = this.hideService.Unavailable;
            this.SetEnabled(why is null, why);

            if (why is null && !this.hideService.HasSnapshot)
            {
                this.restore.Enabled = false;
                this.restore.BasicTooltipText = RestoreTooltip + "\nNothing to restore yet.";
            }

            this.result.Text = this.hideService.Busy ? "Working..." : this.hideService.LastResult ?? why ?? string.Empty;
        }

        private void SetEnabled(bool enabled, string why)
        {
            foreach (var (button, tooltip) in new[] { (this.hideAll, HideAllTooltip), (this.restore, RestoreTooltip), (this.hideStory, HideStoryTooltip) })
            {
                button.Enabled = enabled;
                button.BasicTooltipText = why is null ? tooltip : $"{tooltip}\n{why}";
            }
        }
    }
}
