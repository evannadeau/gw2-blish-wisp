using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Blish_HUD.Settings;
using Blish_HUD.Settings.UI.Views;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Guide;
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
    //
    // 0.30.2: the menu's last item is Support. Its page has the problem report form (docs/DIAGNOSTICS-DESIGN.md) and no
    // settings. 0.31.0: the usage stats (docs/USAGE-STATS.md) are above the form.
    //
    // 0.32.0: the Guide wisp page shows only the options of the wisp in use (GuideOptions). Every row is built; the others are
    // hidden, so a change keeps the page, its scroll position and the focus.
    public class SettingEntriesView : View
    {
        // Room kept on the right for the scroll bar, so it never sits on top of a row's controls.
        private const int ScrollBarReserve = 24;
        private const double SettleSeconds = 0.3;

        // Tuning: room above the page's first row, and the menu's item height (Blish's Settings menu uses about 40).
        private const int PaddingX = 6;
        private const int TopPadding = 2;
        private const int MenuItemHeight = 40;

        private static string lastGroup;

        // The page the tab shows when it's opened next.
        public static void OpenAt(string group) => lastGroup = group;

        private readonly IReadOnlyList<SettingEntry> entries;
        private readonly Func<string, AsyncTexture2D> groupIcon;
        private readonly Func<string, int, Control> rowAfter;
        private readonly SupportForm supportForm;
        private readonly Func<int, Control> usagePanel;
        private readonly GuideOptions guideOptions;
        private readonly PlayerActions playerActions;
        private WindowBase2 window;
        private Panel menuPanel;
        private Menu menu;
        private SettleFlowPanel flow;
        private int builtWidth;
        private string shownGroup;

        // Only while the Support page shows.
        private ReportForm report;
        private Control usage;

        // groupIcon (optional): the icon a group's menu item shows, like Blish's own Settings menu.
        // rowAfter (optional, 0.13.0): a control to show right under a setting's row (key, width), or null.
        // supportForm (optional, 0.30.2): the state of the problem report form; without it there's no Support page.
        // usagePanel (optional, 0.31.0): makes the usage stats for that page (width).
        // guideOptions (optional, 0.32.0): which wisp's options the Guide wisp page shows; without it, all.
        // playerActions (optional, 1.1.0): hears which page the player opens.
        public SettingEntriesView(IEnumerable<SettingEntry> entries, Func<string, AsyncTexture2D> groupIcon = null, Func<string, int, Control> rowAfter = null, SupportForm supportForm = null, Func<int, Control> usagePanel = null, GuideOptions guideOptions = null, PlayerActions playerActions = null)
        {
            this.playerActions = playerActions;
            this.guideOptions = guideOptions;
            this.usagePanel = usagePanel;
            this.supportForm = supportForm;
            this.rowAfter = rowAfter;
            // Same filter as Blish's own SettingsView: only settings this version defines, so stored keys no longer
            // defined (AutoSave, the 0.12.3 test settings) do not show as rows.
            this.entries = entries.Where(e => e.SessionDefined).ToList();
            this.groupIcon = groupIcon;
        }

        protected override void Build(Container buildPanel)
        {
            var keys = this.entries.Select(e => e.EntryKey).ToList();
            var groups = SettingGroups.MenuItems(keys, this.supportForm != null);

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
                OuterControlPadding = new Vector2(PaddingX, TopPadding),
            };

            this.LayoutRegions(buildPanel);

            if (this.guideOptions != null)
            {
                this.flow.Updating = this.UpdateGuideOptions;

                // The tab's view stays while the window is closed, so opening the window again opens the page again.
                this.window = FindWindow(buildPanel);
                if (this.window != null)
                {
                    this.window.Shown += this.Window_Shown;
                }
            }

            MenuItem toSelect = null;
            var built = false;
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
                    // The page the tab opens with isn't the player's pick.
                    if (built)
                    {
                        this.playerActions?.OpenedSettings(thisGroup);
                    }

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
                // Rows are built at a fixed width, so a real width change rebuilds them (values live in the settings). The
                // report form isn't rebuilt: it would lose the box the player is typing in. LayoutRegions sets its width.
                if (this.report == null && Math.Abs(this.flow.Width - this.builtWidth) >= 8)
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

            built = true;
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

            if (this.report != null)
            {
                this.report.Width = this.ReportWidth;

                if (this.usage != null)
                {
                    this.usage.Width = this.ReportWidth;
                }
            }
        }

        private int ReportWidth => Math.Max(this.flow.Width - PaddingX - ScrollBarReserve, 0);

        private void ShowGroup(string group)
        {
            this.shownGroup = group;
            this.guideOptions?.Look();
            this.Populate();
        }

        private static WindowBase2 FindWindow(Control control)
        {
            while (control != null && !(control is WindowBase2))
            {
                control = control.Parent;
            }

            return (WindowBase2)control;
        }

        private void Window_Shown(object sender, EventArgs e)
        {
            this.guideOptions.Look();
            this.ApplyGuideOptions();
        }

        private void UpdateGuideOptions()
        {
            this.guideOptions.Update();
            this.ApplyGuideOptions();
        }

        // Shows and hides rows so that the page is right before it's next drawn.
        private void ApplyGuideOptions()
        {
            var children = this.flow.Children.ToArray();
            var changed = children.OfType<SettingRow>().Where(r => r.Visible != this.guideOptions.Shows(r.Key)).ToList();
            var dots = children.OfType<StatusDotsRow>().FirstOrDefault(d => d.NoteRoomChanged);
            if (changed.Count == 0 && dots == null)
            {
                return;
            }

            var offset = this.flow.VerticalScrollOffset;

            foreach (var row in changed)
            {
                row.Visible = !row.Visible;
            }

            dots?.Refresh();
            this.flow.Invalidate();
            this.RestoreScroll(offset);
        }

        // Blish's scroll bar goes to the top when the height of the rows changes. It has to do that first, or it does it after
        // the offset is put back (as in StoryView).
        private void RestoreScroll(int offset)
        {
            var bar = this.flow.Parent?.Children.ToArray().OfType<Scrollbar>().FirstOrDefault(b => b.AssociatedContainer == this.flow);
            if (bar == null)
            {
                return;
            }

            bar.Invalidate();

            var range = this.flow.Children.ToArray().Where(c => c.Visible).Select(c => c.Bottom).DefaultIfEmpty(0).Max() - this.flow.ContentRegion.Height;
            if (offset > 0 && range > 0)
            {
                bar.ScrollDistance = MathHelper.Clamp((offset + 0.5f) / range, 0f, 1f);
            }
        }

        private void Populate()
        {
            this.CloseSupport();
            this.CloseRows();
            this.flow.ClearChildren();
            this.builtWidth = this.flow.Width;

            if (this.shownGroup is null)
            {
                return;
            }

            if (this.shownGroup == SettingGroups.SupportGroup)
            {
                this.usage = this.usagePanel?.Invoke(this.ReportWidth);
                if (this.usage != null)
                {
                    this.usage.Parent = this.flow;
                }

                this.report = new ReportForm(this.supportForm, this.ReportWidth) { Parent = this.flow };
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

                var container = new SettingRow(entry.EntryKey)
                {
                    Parent = this.flow,
                    WidthSizingMode = SizingMode.Fill,
                    HeightSizingMode = SizingMode.AutoSize,
                };

                // Show also makes the row visible.
                container.Show(settingView);
                container.Visible = this.guideOptions?.Shows(entry.EntryKey) ?? true;

                this.AddExtra(this.rowAfter, entry.EntryKey);
            }
        }

        // Blish only takes a page's controls off it. Disposed, the form hands its text to SupportForm and its boxes let go of
        // the keyboard.
        private void CloseSupport()
        {
            this.usage?.Dispose();
            this.usage = null;
            this.report?.Dispose();
            this.report = null;
        }

        // The same for the rows: each listens to its setting, which outlives the window.
        private void CloseRows()
        {
            foreach (var row in this.flow?.Children.OfType<SettingRow>().ToList() ?? new List<SettingRow>())
            {
                row.Dispose();
            }
        }

        protected override void Unload()
        {
            if (this.window != null)
            {
                this.window.Shown -= this.Window_Shown;
                this.window = null;
            }

            this.CloseSupport();
            this.CloseRows();
            base.Unload();
        }

        private void AddExtra(Func<string, int, Control> row, string key)
        {
            var extra = row?.Invoke(key, this.flow.Width - ScrollBarReserve);
            if (extra != null)
            {
                extra.Parent = this.flow;
            }
        }

        private sealed class SettingRow : ViewContainer
        {
            public SettingRow(string key)
            {
                this.Key = key;
            }

            public string Key { get; }
        }

        // A FlowPanel that tells its owner once its size has stopped changing for a moment, and each frame before its rows
        // update.
        private sealed class SettleFlowPanel : FlowPanel
        {
            private double sinceResize = -1;

            public Action Settled;

            public Action Updating;

            public void NoteResized() => this.sinceResize = 0;

            public override void UpdateContainer(GameTime gameTime)
            {
                base.UpdateContainer(gameTime);
                this.Updating?.Invoke();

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
