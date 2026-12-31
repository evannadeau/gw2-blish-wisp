using Blish_HUD;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Interfaces;
using Wisp.Services;

namespace Wisp.UserInterface.Controls
{
    // 0.24.0 (docs/PROFILES-PAGE-DESIGN.md): under "Target List per character" on the Profiles settings page: the question when it's
    // just been turned on, everyone's list with View and Copy, and Untrack all. While the setting is off, only a line saying that the other
    // characters' lists are kept (0.30.1), and no room at all when there are none. Reads the
    // service twice a second, since a character switch or a click elsewhere can change it at any time.
    public class CharacterListsPanel : Panel
    {
        private const string KeepTooltip = "What you track now stays on this character. It does too if you don't answer.";
        private const string ForAllTooltip = "What you track now goes in All characters, the list that shows on every character.";
        private const string AllCharactersTooltip = "Shows on every character, for things any of them can work on. Right-click an item in the Target List to put it here or take it back.";
        private const string ViewTooltip = "Show or hide what's in this list.";
        private const string CopyTooltip = "Track these on the character you're on too. Nothing you track now is lost, and what's done is left out.";
        private const string WaitingText = "Starts with the character you play next.";

        private const string SharedText = "All your characters now share this list. Their own lists are saved, and come back if you tick this again.";

        private const int Indent = 25;
        private const int RowHeight = 27;
        private const int ButtonHeight = 26;
        private const int NameWidth = 190;
        private const int CountWidth = 36;
        private const int ViewWidth = 64;
        private const double RefreshSeconds = 0.5;

        private readonly CharacterSwitchService service;
        private readonly IAchievementTrackerService achievementTrackerService;
        private readonly IAchievementService achievementService;
        private readonly UntrackAllRow untrackAll;
        private readonly List<Control> built = new List<Control>();
        private string shown;
        private string shownCharacter;
        private double sinceRefresh;

        // The list that's open, by its label; one at a time.
        private string open;
        private string result;

        public CharacterListsPanel(CharacterSwitchService service, IAchievementTrackerService achievementTrackerService, IAchievementService achievementService, int width)
        {
            this.service = service;
            this.achievementTrackerService = achievementTrackerService;
            this.achievementService = achievementService;
            this.Width = width;
            this.untrackAll = new UntrackAllRow(service, Math.Max(width - Indent, 0)) { Parent = this };
            this.Refresh();
        }

        public override void UpdateContainer(GameTime gameTime)
        {
            base.UpdateContainer(gameTime);

            this.sinceRefresh += gameTime.ElapsedGameTime.TotalSeconds;
            if (this.sinceRefresh >= RefreshSeconds)
            {
                this.Refresh();
            }
        }

        // Rebuilds what's shown when it differs. Never from a click itself, which would dispose the button that's being clicked.
        private void Refresh()
        {
            this.sinceRefresh = 0;

            if (this.shownCharacter != this.service.LiveCharacter)
            {
                this.open = null;
                this.result = null;
            }

            var rows = this.service.IsOn
                ? CharacterLists.Rows(this.service.LiveCharacter, this.achievementTrackerService.ActiveAchievements, this.service.ForAll, this.service.Others())
                : Array.Empty<CharacterLists.Row>();
            var now = string.Join("|", new[] { this.service.OthersComeBack.ToString(), this.service.IsWaiting.ToString(), this.service.Asking.ToString(), this.open, this.result }
                .Concat(rows.Select(r => r.Label + ":" + string.Join(",", r.Ids))));

            if (now == this.shown)
            {
                return;
            }

            this.shown = now;
            this.shownCharacter = this.service.LiveCharacter;
            this.built.ForEach(c => c.Dispose());
            this.built.Clear();

            var y = 0;

            if (this.service.OthersComeBack)
            {
                y += this.AddWrapped(SharedText, y);
            }

            if (this.service.IsWaiting)
            {
                _ = this.AddLabel(WaitingText, Indent, y, this.Width - Indent, null);
                y += RowHeight;
            }

            if (this.service.Asking)
            {
                _ = this.AddLabel($"You track {this.service.Own.Count}:", Indent, y, 110, null);
                this.AddButton($"Keep on {this.shownCharacter}", Indent + 116, y, 190, KeepTooltip, this.service.KeepOnThisCharacter);
                this.AddButton("For all characters", Indent + 312, y, 150, ForAllTooltip, this.service.MoveAllToForAll);
                y += RowHeight + 6;
            }

            foreach (var row in rows)
            {
                y = this.AddRow(row, y);
            }

            if (this.result != null)
            {
                _ = this.AddLabel(this.result, Indent, y, this.Width - Indent, null);
                y += RowHeight;
            }

            this.untrackAll.Visible = this.service.IsOn;
            this.untrackAll.Location = new Point(Indent, y + 2);
            this.Height = this.service.IsOn ? this.untrackAll.Bottom : y;
        }

        private int AddRow(CharacterLists.Row row, int y)
        {
            _ = this.AddLabel(row.Label, Indent, y, NameWidth, row.Whose == CharacterLists.Whose.Everyone ? AllCharactersTooltip : null);
            _ = this.AddLabel(row.Ids.Count.ToString(), Indent + NameWidth, y, CountWidth, null);

            var isOpen = this.open == row.Label && row.Ids.Count > 0;
            var x = Indent + NameWidth + CountWidth;
            this.AddButton(isOpen ? "Hide" : "View", x, y, ViewWidth, ViewTooltip, () => this.open = isOpen ? null : row.Label).Enabled = row.Ids.Count > 0;

            if (row.Whose == CharacterLists.Whose.Another)
            {
                x += ViewWidth + 6;
                this.AddButton($"Copy to {this.shownCharacter}", x, y, Math.Max(Math.Min(this.Width - x - 4, 220), 80), CopyTooltip, () => this.Copy(row.Ids)).Enabled = row.Ids.Count > 0;
            }

            y += RowHeight + 2;

            if (isOpen)
            {
                foreach (var item in row.Ids.Select(id => (Id: id, Name: this.NameOf(id))).OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase))
                {
                    this.AddItem(row, item.Id, item.Name, y);
                    y += RowHeight + 2;
                }
            }

            return y;
        }

        private void AddItem(CharacterLists.Row row, int achievementId, string name, int y)
        {
            const int ItemIndent = Indent + 20;
            const int ItemButtonWidth = 80;
            _ = this.AddLabel(name, ItemIndent, y, this.Width - ItemIndent - ItemButtonWidth - 10, null);
            var x = this.Width - ItemButtonWidth - 4;

            if (row.Whose != CharacterLists.Whose.Another)
            {
                this.AddButton(
                    "Untrack",
                    x,
                    y,
                    ItemButtonWidth,
                    row.Whose == CharacterLists.Whose.Everyone ? "Stop tracking it, on every character." : "Stop tracking it on this character.",
                    () => this.achievementTrackerService.RemoveAchievement(achievementId));
                return;
            }

            var there = this.achievementTrackerService.IsBeingTracked(achievementId);
            this.AddButton("Copy", x, y, ItemButtonWidth, there ? "You track it already." : CopyTooltip, () => this.Copy(new[] { achievementId })).Enabled = !there;
        }

        private void Copy(IReadOnlyList<int> achievementIds)
            => this.result = CharacterLists.Copy(achievementIds, this.achievementTrackerService, this.achievementService.HasFinishedAchievement).Describe();

        private string NameOf(int achievementId)
            => this.achievementService.AchievementsById != null && this.achievementService.AchievementsById.TryGetValue(achievementId, out var achievement)
                ? achievement.Name.Trim()
                : $"#{achievementId}";

        // Returns its height, measured here: a label's own comes a frame later.
        private int AddWrapped(string text, int y)
        {
            var width = Math.Max(this.Width - Indent - 8, 100);
            var label = new Label
            {
                Parent = this,
                Text = text,
                Location = new Point(Indent, y),
                Width = width,
                Height = (int)Math.Ceiling(UiStyle.BodyFont.MeasureString(DrawUtil.WrapText(UiStyle.BodyFont, text, width)).Height) + 6,
                WrapText = true,
                VerticalAlignment = VerticalAlignment.Top,
                Font = UiStyle.BodyFont,
                TextColor = UiStyle.TextSecondary,
            };

            this.built.Add(label);
            return label.Height;
        }

        private Label AddLabel(string text, int x, int y, int width, string tooltip)
        {
            var fits = StringUtils.TrimNameToWidth(text, Math.Max(width - 10, 20), UiStyle.BodyFont);
            var label = new Label
            {
                Parent = this,
                Text = fits,
                Location = new Point(x, y),
                Width = Math.Max(width, 0),
                Height = RowHeight,
                Font = UiStyle.BodyFont,
                TextColor = UiStyle.TextPrimary,
                BasicTooltipText = tooltip ?? (fits == text ? null : text),
            };

            this.built.Add(label);
            return label;
        }

        private StandardButton AddButton(string text, int x, int y, int width, string tooltip, Action clicked)
        {
            var fits = StringUtils.TrimNameToWidth(text, Math.Max(width - 12, 20));
            var button = new StandardButton
            {
                Parent = this,
                Text = fits,
                Location = new Point(x, y),
                Width = width,
                Height = ButtonHeight,
                BasicTooltipText = fits == text ? tooltip : $"{text}\n{tooltip}",
            };

            button.Click += (s, e) =>
            {
                // Not when the character changed since the button was made.
                if (button.Enabled && this.shownCharacter == this.service.LiveCharacter)
                {
                    clicked();
                }

                this.sinceRefresh = RefreshSeconds;
            };

            this.built.Add(button);
            return button;
        }
    }
}
