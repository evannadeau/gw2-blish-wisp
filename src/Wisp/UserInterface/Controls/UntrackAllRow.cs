using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Services;

namespace Wisp.UserInterface.Controls
{
    // 0.21.0 (docs/PER-CHARACTER-DESIGN.md): Untrack all, under "Target List per character" on the Profiles settings page. Since
    // 0.24.0 only for the character you're on; All characters keeps its items. The first click asks, the second one does it; the
    // question goes away by itself.
    public class UntrackAllRow : Panel
    {
        private const string ButtonTooltip = "Empty the list of the character you're on. All characters and the other characters keep theirs. Routes that tracking turned on go off too.";
        private const int ButtonHeight = 26;
        private const int ButtonWidth = 160;
        private const double AskSeconds = 5;

        private readonly CharacterSwitchService service;
        private readonly StandardButton button;
        private readonly Label count;
        private double askLeft;
        private IReadOnlyList<int> askedAbout = Array.Empty<int>();
        private int shownCount = -1;

        public UntrackAllRow(CharacterSwitchService service, int width)
        {
            this.service = service;
            this.Width = width;
            this.Height = ButtonHeight + 6;

            this.button = new StandardButton
            {
                Parent = this,
                Location = new Point(0, 0),
                Width = ButtonWidth,
                Height = ButtonHeight,
                BasicTooltipText = ButtonTooltip,
            };

            this.count = new Label
            {
                Parent = this,
                Location = new Point(ButtonWidth + 10, 0),
                Width = Math.Max(width - ButtonWidth - 14, 0),
                Height = ButtonHeight,
                Font = UiStyle.BodyFont,
                TextColor = UiStyle.TextSecondary,
            };

            this.button.Click += (s, e) => this.Clicked();
            this.Refresh();
        }

        private void Clicked()
        {
            if (!this.button.Enabled)
            {
                return;
            }

            if (this.askLeft <= 0)
            {
                this.askLeft = AskSeconds;
                this.askedAbout = this.service.Own;
            }
            else
            {
                this.askLeft = 0;
                this.service.UntrackOwn();
            }

            this.Refresh();
        }

        public override void UpdateContainer(GameTime gameTime)
        {
            base.UpdateContainer(gameTime);

            var wasAsking = this.askLeft > 0;
            this.askLeft = Math.Max(0, this.askLeft - gameTime.ElapsedGameTime.TotalSeconds);

            if (wasAsking != this.askLeft > 0)
            {
                this.Refresh();
            }
            else if (this.shownCount != this.service.Own.Count || (this.askLeft > 0 && !this.askedAbout.SequenceEqual(this.service.Own)))
            {
                // Another list than the one asked about.
                this.askLeft = 0;
                this.Refresh();
            }
        }

        private void Refresh()
        {
            this.shownCount = this.service.Own.Count;
            this.button.Enabled = this.shownCount > 0;
            this.button.Text = this.askLeft > 0 ? $"Sure? Untrack {this.shownCount}" : "Untrack all";
            this.count.Text = this.shownCount == 0 ? "Nothing on this character" : $"{this.shownCount} on this character";
        }
    }
}
