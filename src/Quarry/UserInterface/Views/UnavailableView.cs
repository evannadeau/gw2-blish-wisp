using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Quarry.Interfaces;
using UiStyle = Quarry.UserInterface.UiStyle;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace Quarry.UserInterface.Views
{
    // Achievements Here and the Target List leave out because the account doesn't own their expansion.
    public class UnavailableView : View
    {
        private const string NoAccessMessage = "Needs the account permission to tell which expansions you own.";

        private readonly IAchievementService achievementService;

        private Label headerLabel;
        private FlowPanel listPanel;

        public UnavailableView(IAchievementService achievementService)
        {
            this.achievementService = achievementService;
        }

        protected override void Build(Container buildPanel)
        {
            this.headerLabel = new Label()
            {
                Parent = buildPanel,
                Font = UiStyle.HeaderFont,
                Width = buildPanel.ContentRegion.Width,
                Height = 30,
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
                ControlPadding = new Vector2(0, 2),
                ShowBorder = true,
                CanScroll = true,
            };

            this.achievementService.ApiAchievementsLoaded += this.AchievementService_Changed;
            this.achievementService.PlayerAchievementsLoaded += this.AchievementService_Changed;

            this.Refresh();
        }

        protected override void Unload()
        {
            this.achievementService.ApiAchievementsLoaded -= this.AchievementService_Changed;
            this.achievementService.PlayerAchievementsLoaded -= this.AchievementService_Changed;

            base.Unload();
        }

        private void AchievementService_Changed()
            => GameService.Overlay.QueueMainThreadUpdate(gameTime => this.Refresh());

        private void Refresh()
        {
            if (this.listPanel is null || this.listPanel.Parent is null)
            {
                return;
            }

            this.listPanel.ClearChildren();

            if (!this.achievementService.ExpansionAccessKnown)
            {
                this.headerLabel.Text = NoAccessMessage;
                return;
            }

            var byId = this.achievementService.AchievementsById;
            var groups = this.achievementService.UnavailableAchievements()
                .Select(u => (u.Expansion, Name: byId.TryGetValue(u.AchievementId, out var entry) && !string.IsNullOrEmpty(entry.Name) ? entry.Name : $"Achievement {u.AchievementId}"))
                .GroupBy(u => u.Expansion)
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var total = groups.Sum(g => g.Count());
            this.headerLabel.Text = total == 0
                ? "Nothing unavailable: you own every expansion with achievements."
                : $"{total} unavailable, hidden from Here and the Target List";

            var width = Math.Max(100, this.listPanel.ContentRegion.Width - 24);

            // One label per expansion rather than per achievement: the list runs to thousands of names
            // with no expansions owned.
            foreach (var group in groups)
            {
                _ = new Label()
                {
                    Parent = this.listPanel,
                    Text = $"Requires {group.Key} ({group.Count()})",
                    Font = UiStyle.SectionFont,
                    TextColor = UiStyle.Accent,
                    Width = width,
                    Height = 24,
                };

                _ = new Label()
                {
                    Parent = this.listPanel,
                    Text = string.Join("\n", group.Select(u => u.Name).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)),
                    Font = UiStyle.BodyFont,
                    TextColor = UiStyle.TextSecondary,
                    Width = width,
                    AutoSizeHeight = true,
                    WrapText = true,
                };
            }
        }
    }
}
