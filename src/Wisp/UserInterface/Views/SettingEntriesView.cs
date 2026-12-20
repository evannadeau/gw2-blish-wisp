using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Blish_HUD.Settings;
using Blish_HUD.Settings.UI.Views;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.UserInterface.Views
{
    // 0.12.5: a settings view over a chosen list of entries, built the way Blish's own SettingsView builds its
    // rows (one SettingView per entry, in order). The entries all stay in the module's single SettingCollection,
    // so their keys and stored values are untouched; this only decides which ones a tab shows.
    public class SettingEntriesView : View
    {
        // Room kept on the right for the scroll bar, so it never sits on top of a row's controls.
        private const int ScrollBarReserve = 24;
        private const double SettleSeconds = 0.3;

        // 0.12.15: tuning for the one Settings tab: room above the first section, and the small section headings.
        private const int TopPadding = 2;
        private const int HeadingHeight = 24;

        private readonly IReadOnlyList<SettingEntry> entries;
        private readonly Func<string, string> groupOf;
        private SettleFlowPanel flow;
        private int builtWidth;

        // groupOf (0.12.12, optional): the heading an entry sits under; a heading label is added whenever it changes.
        public SettingEntriesView(IEnumerable<SettingEntry> entries, Func<string, string> groupOf = null)
        {
            // Same filter as Blish's own SettingsView: only settings this version defines, so stored keys no longer
            // defined (AutoSave, the 0.12.3 test settings) do not show as rows.
            this.entries = entries.Where(e => e.SessionDefined).ToList();
            this.groupOf = groupOf;
        }

        protected override void Build(Container buildPanel)
        {
            // 0.12.12: the list scrolls. It used to be sized once to the tab, so shrinking the window left it taller
            // than the tab with the overflow clipped and no scroll bar. It now follows the tab's size, shows Blish's
            // vertical scroll bar whenever the rows are taller than the tab, and keeps a gutter for the bar.
            this.flow = new SettleFlowPanel
            {
                Parent = buildPanel,
                Size = buildPanel.ContentRegion.Size,
                CanScroll = true,
                FlowDirection = ControlFlowDirection.SingleTopToBottom,
                ControlPadding = new Vector2(0, 4),
                OuterControlPadding = new Vector2(6, TopPadding),
            };

            this.flow.Settled = () =>
            {
                // Rows are built at a fixed width, so a real width change rebuilds them (values live in the settings).
                if (Math.Abs(this.flow.Width - this.builtWidth) >= 8)
                {
                    this.Populate();
                }
            };

            buildPanel.Resized += (s, e) =>
            {
                this.flow.Size = buildPanel.ContentRegion.Size;
                this.flow.NoteResized();
            };

            this.Populate();
        }

        private void Populate()
        {
            this.flow.ClearChildren();
            this.builtWidth = this.flow.Width;
            string lastGroup = null;

            foreach (var entry in this.entries)
            {
                var group = this.groupOf?.Invoke(entry.EntryKey);

                if (group != null && group != lastGroup)
                {
                    new Label
                    {
                        Parent = this.flow,
                        Text = group,
                        Font = GameService.Content.DefaultFont16,
                        TextColor = new Color(255, 214, 110),
                        Width = this.flow.Width - ScrollBarReserve,
                        Height = HeadingHeight,
                        VerticalAlignment = VerticalAlignment.Bottom,
                    };
                }

                lastGroup = group ?? lastGroup;

                var settingView = SettingView.FromType(entry, this.flow.Width - ScrollBarReserve);

                if (settingView == null)
                {
                    continue;
                }

                var container = new ViewContainer
                {
                    Parent = this.flow,
                    WidthSizingMode = SizingMode.Fill,
                    HeightSizingMode = SizingMode.AutoSize,
                };

                container.Show(settingView);
            }
        }

        // A FlowPanel that tells its owner once its size has stopped changing for a moment.
        private sealed class SettleFlowPanel : FlowPanel
        {
            private double sinceResize = -1;

            public Action Settled;

            public void NoteResized() => this.sinceResize = 0;

            public override void UpdateContainer(GameTime gameTime)
            {
                base.UpdateContainer(gameTime);

                if (this.sinceResize >= 0)
                {
                    this.sinceResize += gameTime.ElapsedGameTime.TotalSeconds;

                    if (this.sinceResize >= SettleSeconds)
                    {
                        this.sinceResize = -1;
                        this.Settled?.Invoke();
                    }
                }
            }
        }
    }
}
