using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Blish_HUD.Settings;
using Blish_HUD.Settings.UI.Views;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.UserInterface.Views
{
    // 0.12.5: a settings view over a chosen list of entries, built the way Blish's own SettingsView builds its
    // rows (one SettingView per entry, in order). The entries all stay in the module's single SettingCollection,
    // so their keys and stored values are untouched; this only decides which ones a tab shows.
    public class SettingEntriesView : View
    {
        private readonly IReadOnlyList<SettingEntry> entries;

        public SettingEntriesView(IEnumerable<SettingEntry> entries)
        {
            // Same filter as Blish's own SettingsView: only settings this version defines, so stored keys no longer
            // defined (AutoSave, the 0.12.3 test settings) do not show as rows.
            this.entries = entries.Where(e => e.SessionDefined).ToList();
        }

        protected override void Build(Container buildPanel)
        {
            var flow = new FlowPanel
            {
                Parent = buildPanel,
                Size = buildPanel.Size,
                CanScroll = true,
                FlowDirection = ControlFlowDirection.SingleTopToBottom,
                ControlPadding = new Vector2(0, 4),
                OuterControlPadding = new Vector2(6, 6),
            };

            foreach (var entry in this.entries)
            {
                var settingView = SettingView.FromType(entry, flow.Width - 24);

                if (settingView == null)
                {
                    continue;
                }

                var container = new ViewContainer
                {
                    Parent = flow,
                    WidthSizingMode = SizingMode.Fill,
                    HeightSizingMode = SizingMode.AutoSize,
                };

                container.Show(settingView);
            }
        }
    }
}
