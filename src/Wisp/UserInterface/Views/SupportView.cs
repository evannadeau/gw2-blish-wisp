using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Microsoft.Xna.Framework;
using System;
using Wisp.Services;
using Wisp.UserInterface.Controls;

namespace Wisp.UserInterface.Views
{
    // 0.30.0 (docs/DIAGNOSTICS-DESIGN.md): the Support tab, one block under the other on a page that scrolls. The usage stats come above
    // the problem report later: a control added to the page before it, with its width set in Layout.
    public class SupportView : View
    {
        // Room kept on the right for the scroll bar.
        private const int ScrollBarReserve = 24;
        private const int PaddingX = 6;

        private readonly SupportForm form;
        private Container buildPanel;
        private FlowPanel page;
        private ReportForm report;

        public SupportView(SupportForm form) => this.form = form;

        protected override void Build(Container buildPanel)
        {
            this.buildPanel = buildPanel;
            _ = new HeadingBar(buildPanel, MainWindowTabs.Support);

            this.page = new FlowPanel
            {
                Parent = buildPanel,
                CanScroll = true,
                FlowDirection = ControlFlowDirection.SingleTopToBottom,
                ControlPadding = new Vector2(0, 16),
                OuterControlPadding = new Vector2(PaddingX, 8),
            };

            this.report = new ReportForm(this.form, this.BlockWidth) { Parent = this.page };
            this.Layout();
            buildPanel.Resized += this.BuildPanel_Resized;
        }

        private int BlockWidth => Math.Max(this.buildPanel.ContentRegion.Width - PaddingX - ScrollBarReserve, 0);

        private void BuildPanel_Resized(object sender, ResizedEventArgs e) => this.Layout();

        private void Layout()
        {
            var region = this.buildPanel.ContentRegion;
            this.page.Location = new Point(0, HeadingBarLayout.BodyTop);
            this.page.Size = new Point(region.Width, Math.Max(region.Height - HeadingBarLayout.BodyTop, 0));
            this.report.Width = this.BlockWidth;
        }

        protected override void Unload()
        {
            if (this.buildPanel != null)
            {
                this.buildPanel.Resized -= this.BuildPanel_Resized;
            }

            base.Unload();
        }
    }
}
