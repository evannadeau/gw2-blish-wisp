using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using System;
using System.Threading.Tasks;
using Wisp.Interfaces;

namespace Wisp.UserInterface.Controls
{
    // 0.13.0 (docs/NO-SPOILERS-DESIGN.md): the No Spoilers buttons, since 0.22.0 on the Profiles settings page.
    // Three one-shot buttons; since 0.28.0 the page has the one result line. Greyed out while Pathing isn't ready, while Pack items is Leave alone,
    // and while a pass runs; the state is re-read twice a second, since Pathing can finish loading at any time.
    public class PathingHideRow : Panel
    {
        public const string HideAllText = "Hide all";
        public const string RestoreText = "Restore";
        public const string HideStoryText = "Hide story items";

        public const string HideAllTooltip = "Turn off every Pathing category. Wisp remembers what was on, for Restore." + OnlyYou;
        public const string RestoreTooltip = "Turn back on what Wisp's Hide buttons turned off. Never turns anything off." + OnlyYou;
        public const string HideStoryTooltip = "Turn off story categories only: story folders and Story Journal achievements." + OnlyYou;

        private const string OnlyYou = "\nWith Pathing per character on, that's only for the character you're on.";

        private const int ButtonHeight = 26;
        private const double RefreshSeconds = 0.5;

        private readonly IPathingHideService hideService;
        private readonly StandardButton hideAll;
        private readonly StandardButton restore;
        private readonly StandardButton hideStory;
        private readonly Action<string> say;
        private double sinceRefresh = RefreshSeconds;

        // say: takes a click's result. It can come from a background thread.
        public PathingHideRow(IPathingHideService hideService, int width, Action<string> say)
        {
            this.hideService = hideService;
            this.say = say;
            this.Width = width;
            this.Height = ButtonHeight;

            this.hideAll = this.Button(HideAllText, HideAllTooltip, 0, 100, () => this.hideService.HideAllAsync());
            this.hideStory = this.Button(HideStoryText, HideStoryTooltip, 106, 140, () => this.hideService.HideStoryAsync());
            this.restore = this.Button(RestoreText, RestoreTooltip, 252, 100, () => this.hideService.RestoreAsync());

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

                this.SetEnabled(false, null);
                this.say(await run());

                // Not drawn from here: a failed one can end up on a background thread.
                this.sinceRefresh = RefreshSeconds;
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
