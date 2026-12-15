using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Quarry.Interfaces;
using UiStyle = Quarry.UserInterface.UiStyle;
using Microsoft.Xna.Framework;
using System;
using Quarry.Models;
using Blish_HUD.Settings;
using System.Linq;
using System.Threading.Tasks;

namespace Quarry.UserInterface.Views
{
    // Achievements Here and the Target List leave out because the account doesn't own their expansion.
    public class UnavailableView : View
    {
        private readonly IHereService hereService;
        private readonly ICurrentMapService currentMapService;
        private readonly IAchievementService achievementService;
        private readonly SettingEntry<int> hereCap;
        private int requestSequence;

        private Label headerLabel;
        private FlowPanel listPanel;

        public UnavailableView(IHereService hereService, ICurrentMapService currentMapService, IAchievementService achievementService, SettingEntry<int> hereCap)
        {
            this.hereService = hereService;
            this.currentMapService = currentMapService;
            this.achievementService = achievementService;
            this.hereCap = hereCap;
        }

        protected override void Build(Container buildPanel)
        {
            this.headerLabel = new Label()
            {
                Parent = buildPanel,
                Font = UiStyle.HeaderFont,
                Width = buildPanel.ContentRegion.Width,
                Height = 30,
                WrapText = true,
            };

            UiStyle.ApplyTextPrimary(this.headerLabel);

            this.listPanel = new FlowPanel()
            {
                Parent = buildPanel,
                Location = new Point(0, this.headerLabel.Height),
                WidthSizingMode = SizingMode.Fill,
                HeightSizingMode = SizingMode.Fill,
                FlowDirection = ControlFlowDirection.SingleTopToBottom,
                OuterControlPadding = new Vector2(8, 4),
                ControlPadding = new Vector2(0, 4),
                ShowBorder = true,
                CanScroll = true,
            };

            this.currentMapService.Changed += this.Changed;
            this.hereService.CandidatesInvalidated += this.Changed;
            this.achievementService.PlayerAchievementsLoaded += this.Changed;

            this.Refresh();
        }

        protected override void Unload()
        {
            this.currentMapService.Changed -= this.Changed;
            this.hereService.CandidatesInvalidated -= this.Changed;
            this.achievementService.PlayerAchievementsLoaded -= this.Changed;

            base.Unload();
        }

        private void Changed() => this.Refresh();

        private void Refresh()
        {
            var id = System.Threading.Interlocked.Increment(ref this.requestSequence);
            _ = Task.Run(async () =>
            {
                HereResult result;
                try
                {
                    result = await this.hereService.GetCandidatesAsync(this.hereCap.Value);
                }
                catch
                {
                    result = null;
                }

                if (id != this.requestSequence)
                {
                    return;
                }

                GameService.Overlay.QueueMainThreadUpdate(gameTime => this.Render(result));
            });
        }

        private void Render(HereResult result)
        {
            if (this.listPanel is null || this.listPanel.Parent is null)
            {
                return;
            }

            this.listPanel.ClearChildren();
            var map = this.currentMapService.MapName ?? "this map";

            if (!this.achievementService.ExpansionAccessKnown)
            {
                this.headerLabel.Text = "Needs the account permission to tell which expansions you own.";
                return;
            }

            var list = result?.Unavailable;
            this.headerLabel.Text = list == null || list.Count == 0
                ? $"{map}: nothing is blocked by an expansion you don't own."
                : $"{map}: {list.Count} not available to you";

            if (list == null)
            {
                return;
            }

            var width = System.Math.Max(100, this.listPanel.ContentRegion.Width - 24);
            foreach (var item in list)
            {
                _ = new Label()
                {
                    Parent = this.listPanel,
                    Text = item.Name,
                    Font = UiStyle.BodyFont,
                    TextColor = UiStyle.TextPrimary,
                    StrokeText = true,
                    Width = width,
                    AutoSizeHeight = true,
                    WrapText = true,
                };

                _ = new Label()
                {
                    Parent = this.listPanel,
                    Text = "Requires " + item.Expansion,
                    Font = UiStyle.BodyFont,
                    TextColor = UiStyle.Accent,
                    Width = width,
                    AutoSizeHeight = true,
                };
            }
        }
    }
}
