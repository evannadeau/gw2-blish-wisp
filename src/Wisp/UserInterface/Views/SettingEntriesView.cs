using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Blish_HUD.Settings;
using Blish_HUD.Settings.UI.Views;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Services;
using Wisp.UserInterface.Controls;

namespace Wisp.UserInterface.Views
{
    // 0.12.5: a settings view over the module's entries, built the way Blish's own SettingsView builds its rows (one
    // SettingView per entry, in order). The entries all stay in the module's single SettingCollection, so their keys and
    // stored values are untouched; this only decides how they are shown.
    //
    // 0.12.16: laid out like Blish's own Settings window: a "Settings" panel on the left holding a Blish Menu of the
    // groups (SettingGroups.Order), and on the right a scrolling page with only the selected group's settings. The last
    // group picked is remembered for the session (a static: the tab's view is rebuilt each time the tab opens).
    public class SettingEntriesView : View
    {
        // Room kept on the right for the scroll bar, so it never sits on top of a row's controls.
        private const int ScrollBarReserve = 24;
        private const double SettleSeconds = 0.3;

        // Tuning: room above the page's first row, and the menu's item height (Blish's Settings menu uses about 40).
        private const int TopPadding = 2;
        private const int MenuItemHeight = 40;

        private static string lastGroup;

        private readonly IReadOnlyList<SettingEntry> entries;
        private readonly Func<string, AsyncTexture2D> groupIcon;
        private readonly Func<string, int, Control> rowAfter;
        private readonly Func<string, int, Control> rowBefore;
        private Panel menuPanel;
        private Menu menu;
        private SettleFlowPanel flow;
        private int builtWidth;
        private string shownGroup;

        // groupIcon (optional): the icon a group's menu item shows, like Blish's own Settings menu.
        // rowAfter (optional, 0.13.0): a control to show right under a setting's row (key, width), or null.
        // rowBefore (optional, 0.20.2): the same, right above it. The No Spoilers buttons sit above Pack items this way.
        public SettingEntriesView(IEnumerable<SettingEntry> entries, Func<string, AsyncTexture2D> groupIcon = null, Func<string, int, Control> rowAfter = null, Func<string, int, Control> rowBefore = null)
        {
            this.rowBefore = rowBefore;
            this.rowAfter = rowAfter;
            // Same filter as Blish's own SettingsView: only settings this version defines, so stored keys no longer
            // defined (AutoSave, the 0.12.3 test settings) do not show as rows.
            this.entries = entries.Where(e => e.SessionDefined).ToList();
            this.groupIcon = groupIcon;
        }

        protected override void Build(Container buildPanel)
        {
            var keys = this.entries.Select(e => e.EntryKey).ToList();
            var groups = SettingGroups.PresentGroups(keys);

            // 0.12.19: the shared heading box, as on the other tabs. It replaces the menu's "Settings" panel title, which
            // would only repeat it.
            _ = new HeadingBar(buildPanel, MainWindowTabs.Settings);

            this.menuPanel = new Panel
            {
                Parent = buildPanel,
                ShowBorder = true,
                Location = new Point(0, HeadingBarLayout.BodyTop),
                CanScroll = true,
            };

            this.menu = new Menu
            {
                Parent = this.menuPanel,
                MenuItemHeight = MenuItemHeight,
                CanSelect = true,
            };

            // The page follows the tab's size, shows Blish's vertical scroll bar whenever the rows are taller than the
            // tab (0.12.12), and keeps a gutter for the bar.
            this.flow = new SettleFlowPanel
            {
                Parent = buildPanel,
                CanScroll = true,
                FlowDirection = ControlFlowDirection.SingleTopToBottom,
                ControlPadding = new Vector2(0, 4),
                OuterControlPadding = new Vector2(6, TopPadding),
            };

            this.LayoutRegions(buildPanel);

            MenuItem toSelect = null;
            var selected = SettingGroups.ResolveSelected(lastGroup, groups);

            foreach (var group in groups)
            {
                var item = new MenuItem(group, this.groupIcon?.Invoke(group))
                {
                    Parent = this.menu,
                };

                var thisGroup = group;
                item.ItemSelected += (s, e) =>
                {
                    lastGroup = thisGroup;
                    this.ShowGroup(thisGroup);
                };

                if (group == selected)
                {
                    toSelect = item;
                }
            }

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
                this.LayoutRegions(buildPanel);
                this.flow.NoteResized();
            };

            if (toSelect != null)
            {
                toSelect.Select();
            }

            // Select() fires ItemSelected, which shows the page; this covers a menu that came up empty.
            if (this.shownGroup is null)
            {
                this.ShowGroup(selected);
            }
        }

        // The menu takes a quarter of the tab (SettingGroups.MenuWidth), the page the rest, both the tab's full height under
        // the heading box.
        private void LayoutRegions(Container buildPanel)
        {
            var region = buildPanel.ContentRegion;
            var top = HeadingBarLayout.BodyTop;
            var height = Math.Max(region.Height - top, 0);
            var menuWidth = SettingGroups.MenuWidth(region.Width);
            this.menuPanel.Size = new Point(menuWidth, height);
            this.menu.Size = this.menuPanel.ContentRegion.Size;
            this.flow.Location = new Point(menuWidth + SettingGroups.MenuGap, top);
            this.flow.Size = new Point(Math.Max(region.Width - menuWidth - SettingGroups.MenuGap, 0), height);
        }

        private void ShowGroup(string group)
        {
            this.shownGroup = group;
            this.Populate();
        }

        private void Populate()
        {
            this.flow.ClearChildren();
            this.builtWidth = this.flow.Width;

            if (this.shownGroup is null)
            {
                return;
            }

            var pageKeys = new HashSet<string>(SettingGroups.KeysIn(this.entries.Select(e => e.EntryKey), this.shownGroup), StringComparer.Ordinal);

            // The entries arrive in display order (the window sorts them by SettingGroups.SortKey).
            foreach (var entry in this.entries.Where(e => pageKeys.Contains(e.EntryKey)))
            {
                var settingView = SettingView.FromType(entry, this.flow.Width - ScrollBarReserve);

                if (settingView == null)
                {
                    continue;
                }

                this.AddExtra(this.rowBefore, entry.EntryKey);

                var container = new ViewContainer
                {
                    Parent = this.flow,
                    WidthSizingMode = SizingMode.Fill,
                    HeightSizingMode = SizingMode.AutoSize,
                };

                container.Show(settingView);

                this.AddExtra(this.rowAfter, entry.EntryKey);
            }
        }

        private void AddExtra(Func<string, int, Control> row, string key)
        {
            var extra = row?.Invoke(key, this.flow.Width - ScrollBarReserve);
            if (extra != null)
            {
                extra.Parent = this.flow;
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
