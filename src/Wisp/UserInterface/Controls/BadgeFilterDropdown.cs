using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Wisp.Services;

namespace Wisp.UserInterface.Controls
{
    // 1.1.0: the badge filter of All achievements and of Here. A pick is in BadgeFilterChoice before ValueChanged reaches the tab.
    public class BadgeFilterDropdown : Dropdown
    {
        public const int BoxWidth = 160;
        public const int BoxHeight = 30;

        private readonly BadgeFilterChoice choice;
        private readonly BadgeFilterPlace place;

        public BadgeFilterDropdown(BadgeFilterChoice choice, BadgeFilterPlace place)
        {
            foreach (var name in BadgeFilterRule.Names)
            {
                this.Items.Add(name);
            }

            this.SelectedItem = BadgeFilterRule.NameOf(choice.Of(place));
            this.BasicTooltipText = BadgeFilterRule.Tooltip;
            this.Size = new Point(BoxWidth, BoxHeight);
            this.choice = choice;
            this.place = place;
        }

        protected override void OnValueChanged(ValueChangedEventArgs e)
        {
            // Null while the constructor puts the last pick back.
            this.choice?.Pick(this.place, BadgeFilterRule.Parse(e.CurrentValue));
            base.OnValueChanged(e);
        }
    }
}
