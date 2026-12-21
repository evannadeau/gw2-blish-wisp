using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Microsoft.Xna.Framework;
using System;
using Wisp.Services;

namespace Wisp.UserInterface.Views
{
    // What Blish shows under Manage Modules > Wisp > Module Settings: large icon buttons that open
    // Wisp's own windows, the way Pathing's panel opens its settings window (Settings, Story, Here).
    // The settings themselves live in the main window's Guide and Settings tabs.
    public class ModuleSettingsPanelView : View
    {
        private readonly (string Label, AsyncTexture2D Icon, Action OnClick)[] buttons;

        public ModuleSettingsPanelView(params (string Label, AsyncTexture2D Icon, Action OnClick)[] buttons)
        {
            this.buttons = buttons;
        }

        // One full-height cell per button, side by side like Pathing's panel: a large icon over a gold
        // label, and the whole cell darkens on hover. Sizes and positions come from ModuleSettingsLayout (0.12.28, #88).
        protected override void Build(Container buildPanel)
        {
            var gold = new Color(255, 204, 119);
            var font = Blish_HUD.GameService.Content.DefaultFont18;
            var layout = ModuleSettingsLayout.Cell(buildPanel.Height, font.LineHeight);
            var cellHeight = layout.Height;
            var cellWidth = ModuleSettingsLayout.CellWidth(buildPanel.Width, this.buttons.Length);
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
                    Size = new Point(ModuleSettingsLayout.IconSize, ModuleSettingsLayout.IconSize),
                    Location = new Point((cellWidth - ModuleSettingsLayout.IconSize) / 2, layout.IconY),
                    BasicTooltipText = label,
                };
                var text = new Label
                {
                    Parent = cell,
                    Text = label,
                    Size = new Point(cellWidth, layout.LabelHeight),
                    Location = new Point(0, layout.LabelY),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top,
                    TextColor = gold,
                    Font = font,
                };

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
