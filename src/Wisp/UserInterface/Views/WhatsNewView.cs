using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Wisp.Services;

namespace Wisp.UserInterface.Views
{
    // 0.23.0 (docs/WHATS-NEW-DESIGN.md): a tab of the Wisp window with the "What's new" note above it. Only used while there's a
    // note to show; without one the window shows the tab's own view, as before.
    public class WhatsNewView : View
    {
        private const int ButtonHeight = 26;
        private const int LineHeight = 20;
        private const int DismissWidth = 90;
        private const int OpenWidth = 150;

        private readonly IView inner;
        private readonly IReadOnlyList<string> lines;
        private readonly string settingsGroup;
        private readonly Action openPage;
        private readonly Action dismiss;
        private Container buildPanel;
        private Panel note;
        private StandardButton openButton;
        private StandardButton dismissButton;
        private Host host;

        public WhatsNewView(IView inner, IReadOnlyList<string> lines, string settingsGroup, Action openPage, Action dismiss)
        {
            this.inner = inner;
            this.lines = lines;
            this.settingsGroup = settingsGroup;
            this.openPage = openPage;
            this.dismiss = dismiss;
        }

        protected override Task<bool> Load(IProgress<string> progress) => this.inner.DoLoad(progress);

        protected override void Build(Container buildPanel)
        {
            this.buildPanel = buildPanel;

            this.note = new Panel
            {
                Parent = buildPanel,
                BackgroundColor = UiStyle.CardBackground,
                Height = (UiStyle.CardPadding * 2) + ButtonHeight + 2 + (this.lines.Count * LineHeight),
            };

            var title = new Label
            {
                Parent = this.note,
                Text = "What's new in Wisp",
                Font = UiStyle.HeaderFont,
                Location = new Point(UiStyle.CardPadding, UiStyle.CardPadding),
                Height = ButtonHeight,
                AutoSizeWidth = true,
            };

            UiStyle.ApplyShadow(title, UiStyle.Accent);

            for (var i = 0; i < this.lines.Count; i++)
            {
                var line = new Label
                {
                    Parent = this.note,
                    Text = this.lines[i],
                    Font = UiStyle.BodyFont,
                    Location = new Point(UiStyle.CardPadding, UiStyle.CardPadding + ButtonHeight + 2 + (i * LineHeight)),
                    Height = LineHeight,
                    AutoSizeWidth = true,
                };

                UiStyle.ApplyTextPrimary(line);
            }

            if (this.settingsGroup != null)
            {
                this.openButton = new StandardButton
                {
                    Parent = this.note,
                    Text = $"Open {this.settingsGroup}",
                    Size = new Point(OpenWidth, ButtonHeight),
                };

                this.openButton.Click += (s, e) => this.openPage();
            }

            this.dismissButton = new StandardButton
            {
                Parent = this.note,
                Text = "Got it",
                Size = new Point(DismissWidth, ButtonHeight),
            };

            this.dismissButton.Click += (s, e) => this.dismiss();

            this.host = new Host { Parent = buildPanel };
            this.Layout();
            buildPanel.Resized += this.BuildPanel_Resized;
            this.inner.DoBuild(this.host);
        }

        private void BuildPanel_Resized(object sender, ResizedEventArgs e) => this.Layout();

        private void Layout()
        {
            var region = this.buildPanel.ContentRegion;
            var top = this.note.Height + UiStyle.Gutter;

            this.note.Width = region.Width;
            this.dismissButton.Location = new Point(region.Width - UiStyle.CardPadding - DismissWidth, UiStyle.CardPadding);

            if (this.openButton != null)
            {
                this.openButton.Location = new Point(this.dismissButton.Left - UiStyle.Gutter - OpenWidth, UiStyle.CardPadding);
            }

            this.host.Location = new Point(0, top);
            this.host.Size = new Point(region.Width, Math.Max(region.Height - top, 0));
        }

        protected override void Unload()
        {
            if (this.buildPanel != null)
            {
                this.buildPanel.Resized -= this.BuildPanel_Resized;
            }

            // The controls are left to the window, as with the tab's own view.
            this.inner.DoUnload();
            base.Unload();
        }

        // Not a Panel: that updates its ContentRegion only after Resized is raised, and the tabs lay themselves out from it in that
        // event. Not a ViewContainer either: when the window is disposed it would take the tab's controls off without disposing
        // them.
        internal sealed class Host : Container
        {
        }
    }
}
