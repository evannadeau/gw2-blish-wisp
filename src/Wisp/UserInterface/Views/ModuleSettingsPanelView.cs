using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Microsoft.Xna.Framework;
using System;

namespace Wisp.UserInterface.Views
{
    // What Blish shows under Manage Modules > Wisp > Module Settings: large icon buttons that open
    // Wisp's own windows, the way Pathing's panel opens its settings window (Open Settings, ...).
    // The settings themselves live in the main window's Guide and Settings tabs.
    public class ModuleSettingsPanelView : View
    {
        private const int IconSize = 128;

        private readonly (string Label, AsyncTexture2D Icon, Action OnClick)[] buttons;

        public ModuleSettingsPanelView(params (string Label, AsyncTexture2D Icon, Action OnClick)[] buttons)
        {
            this.buttons = buttons;
        }

        // One full-height cell per button, side by side like Pathing's panel: a large icon over a gold
        // label, and the whole cell darkens on hover.
        protected override void Build(Container buildPanel)
        {
            var gold = new Color(255, 204, 119);
            var cellHeight = buildPanel.Height > 150 ? buildPanel.Height : 260;
            var cellWidth = Math.Max(150, buildPanel.Width / this.buttons.Length);
            var x = 0;

            foreach (var (label, icon, onClick) in this.buttons)
            {
                var action = onClick;
                var cell = new Panel
                {
                    Parent = buildPanel,
                    Size = new Point(cellWidth, cellHeight),
                    Location = new Point(x, 0),
                    BasicTooltipText = label,
                };
                var image = new Image(icon)
                {
                    Parent = cell,
                    Size = new Point(IconSize, IconSize),
                    Location = new Point((cellWidth - IconSize) / 2, (cellHeight - IconSize) / 2 - 30),
                    BasicTooltipText = label,
                };
                var text = new Label
                {
                    Parent = cell,
                    Text = label,
                    AutoSizeWidth = true,
                    AutoSizeHeight = true,
                    TextColor = gold,
                    Font = Blish_HUD.GameService.Content.DefaultFont18,
                };
                text.Location = new Point((cellWidth - text.Width) / 2, (cellHeight - IconSize) / 2 + IconSize - 10);

                var dark = Color.Black * 0.3f;
                Action enter = () => { cell.BackgroundColor = dark; text.TextColor = Color.White; };
                Action leave = () => { cell.BackgroundColor = Color.Transparent; text.TextColor = gold; };
                foreach (Control c in new Control[] { cell, image, text })
                {
                    c.MouseEntered += (s, e) => enter();
                    c.MouseLeft += (s, e) => { if (!cell.MouseOver) leave(); };
                    c.Click += (s, e) => action();
                }

                x += cellWidth;
            }
        }
    }
}
