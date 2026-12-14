using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Microsoft.Xna.Framework;
using System;

namespace Quarry.UserInterface.Views
{
    // What Blish shows under Manage Modules > Quarry > Module Settings: large icon buttons that open
    // Quarry's own windows, the way Pathing's panel opens its settings window (Open Settings, ...).
    // The settings themselves live in the main window's Settings tab.
    public class ModuleSettingsPanelView : View
    {
        private const int ButtonSize = 96;
        private const int ButtonGap = 90;

        private readonly (string Label, AsyncTexture2D Icon, Action OnClick)[] buttons;

        public ModuleSettingsPanelView(params (string Label, AsyncTexture2D Icon, Action OnClick)[] buttons)
        {
            this.buttons = buttons;
        }

        protected override void Build(Container buildPanel)
        {
            var total = this.buttons.Length * ButtonSize + (this.buttons.Length - 1) * ButtonGap;
            var x = Math.Max(20, (buildPanel.Width - total) / 2);

            foreach (var (label, icon, onClick) in this.buttons)
            {
                var action = onClick;
                var image = new Image(icon)
                {
                    Parent = buildPanel,
                    Size = new Point(ButtonSize, ButtonSize),
                    Location = new Point(x, 30),
                    BasicTooltipText = label,
                };
                var text = new Label
                {
                    Parent = buildPanel,
                    Text = label,
                    AutoSizeWidth = true,
                    AutoSizeHeight = true,
                    TextColor = new Color(255, 204, 119),
                };
                text.Location = new Point(x + (ButtonSize - text.Width) / 2, 30 + ButtonSize + 14);

                image.Click += (s, e) => action();
                text.Click += (s, e) => action();
                text.MouseEntered += (s, e) => text.TextColor = Color.White;
                text.MouseLeft += (s, e) => text.TextColor = new Color(255, 204, 119);

                x += ButtonSize + ButtonGap;
            }
        }
    }
}
