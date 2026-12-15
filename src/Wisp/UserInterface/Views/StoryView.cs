using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Microsoft.Xna.Framework;
using System;
using System.Linq;
using Wisp.Interfaces;
using Wisp.Models;
using UiStyle = Wisp.UserInterface.UiStyle;

namespace Wisp.UserInterface.Views
{
    // 0.2.0: the current character's story progress, season by season. Read-only: the groundwork for
    // suggesting achievements along the story, built first so we can look at real data.
    public class StoryView : View
    {
        private const int RowHeight = 34;
        private const int BarHeight = 4;
        private const int CountWidth = 140;

        private readonly IStoryService storyService;

        private Label headerLabel;
        private Label guessLabel;
        private StandardButton refreshButton;
        private FlowPanel listPanel;

        public StoryView(IStoryService storyService)
        {
            this.storyService = storyService;
        }

        protected override void Build(Container buildPanel)
        {
            this.headerLabel = new Label()
            {
                Parent = buildPanel,
                Font = UiStyle.HeaderFont,
                Width = buildPanel.ContentRegion.Width - 110,
                Height = 30,
                WrapText = true,
            };

            UiStyle.ApplyTextPrimary(this.headerLabel);

            this.refreshButton = new StandardButton()
            {
                Parent = buildPanel,
                Text = "Refresh",
                Width = 90,
                Location = new Point(buildPanel.ContentRegion.Width - 100, 2),
                BasicTooltipText = "Fetch this character's quests again.",
            };
            this.refreshButton.Click += (s, e) => _ = this.storyService.RequestCharacterProgressAsync(force: true);

            this.guessLabel = new Label()
            {
                Parent = buildPanel,
                Font = UiStyle.BodyFont,
                Location = new Point(0, this.headerLabel.Height),
                Width = buildPanel.ContentRegion.Width,
                Height = 40,
                WrapText = true,
            };

            UiStyle.ApplyShadow(this.guessLabel, UiStyle.Accent);

            this.listPanel = new FlowPanel()
            {
                Parent = buildPanel,
                Location = new Point(0, this.guessLabel.Bottom + 4),
                WidthSizingMode = SizingMode.Fill,
                HeightSizingMode = SizingMode.Fill,
                FlowDirection = ControlFlowDirection.SingleTopToBottom,
                OuterControlPadding = new Vector2(8, 4),
                ControlPadding = new Vector2(0, 2),
                ShowBorder = true,
                CanScroll = true,
            };

            this.storyService.Changed += this.Changed;
            this.Render();
            _ = this.storyService.RequestCharacterProgressAsync();
        }

        protected override void Unload()
        {
            this.storyService.Changed -= this.Changed;
            base.Unload();
        }

        // Changed is raised off the main thread; controls are touched only on it.
        private void Changed() => GameService.Overlay.QueueMainThreadUpdate(gameTime => this.Render());

        private void Render()
        {
            if (this.listPanel is null || this.listPanel.Parent is null)
            {
                return;
            }

            var status = this.storyService.Status;
            var name = this.storyService.CharacterName;
            var snapshot = this.storyService.Snapshot;

            this.refreshButton.Enabled = status == StoryStatus.Ok || status == StoryStatus.CharacterFetchFailed;
            this.headerLabel.Text = name is null ? "Story: no character" : $"Story: {name}";

            var message = StatusMessage(status);
            if (message != null)
            {
                this.guessLabel.Text = message;

                // A list left over from another character would read as this one's, so it goes.
                if (snapshot is null || snapshot.CharacterName != name)
                {
                    this.listPanel.ClearChildren();
                    return;
                }
            }
            else
            {
                this.guessLabel.Text = (snapshot.GuessReason ?? string.Empty)
                    + "\nCounts are quests on record for this character: the API can't tell finished from in progress.";
            }

            this.RenderList(snapshot);
        }

        private static string StatusMessage(StoryStatus status)
        {
            switch (status)
            {
                case StoryStatus.LoadingData:
                    return "Loading story data…";
                case StoryStatus.DataUnavailable:
                    return "Couldn't fetch story data from the GW2 API. Retrying in 5 minutes.";
                case StoryStatus.WaitingForApi:
                    return "Waiting for Blish HUD's API key…";
                case StoryStatus.NoApiKey:
                    return "No API key reached Wisp. Add one in Blish HUD's API settings. Then, under Manage Modules > Wisp, turn Wisp off, tick Characters, and turn Wisp back on.";
                case StoryStatus.NoPermission:
                    return "Story needs the Characters permission. Under Manage Modules > Wisp, turn Wisp off, tick Characters, and turn Wisp back on.";
                case StoryStatus.NoCharacter:
                    return "Log in to a character to see its story progress.";
                case StoryStatus.LoadingCharacter:
                    return "Loading this character's quests…";
                case StoryStatus.CharacterFetchFailed:
                    return "Couldn't fetch this character's quests. Press Refresh to try again.";
                default:
                    return null;
            }
        }

        private void RenderList(StoryProgressSnapshot snapshot)
        {
            this.listPanel.ClearChildren();

            var width = Math.Max(200, this.listPanel.ContentRegion.Width - 24);

            foreach (var season in snapshot.Seasons)
            {
                var seasonLabel = new Label()
                {
                    Parent = this.listPanel,
                    Text = season.HasProgress
                        ? $"{season.Name}  ({season.Stories.Count(s => s.HasProgress)} of {season.Stories.Count} stories started)"
                        : season.Name,
                    Font = UiStyle.SectionFont,
                    Width = width,
                    Height = 26,
                    VerticalAlignment = VerticalAlignment.Bottom,
                };

                UiStyle.ApplyShadow(seasonLabel, season.HasProgress ? UiStyle.Accent : UiStyle.TextMuted);

                foreach (var story in season.Stories)
                {
                    this.AddStoryRow(story, story.Id == snapshot.GuessedStoryId, width);
                }
            }
        }

        private void AddStoryRow(StoryProgress story, bool guessed, int width)
        {
            var row = new Panel()
            {
                Parent = this.listPanel,
                Width = width,
                Height = RowHeight,
                BackgroundColor = guessed ? UiStyle.CardBackground : Color.Transparent,
                BasicTooltipText = guessed ? "Wisp's guess at where this character is in the story." : null,
            };

            var textColor = guessed ? UiStyle.NearDone : story.HasProgress ? UiStyle.TextPrimary : UiStyle.TextMuted;

            _ = new Label()
            {
                Parent = row,
                Text = guessed ? story.Name + "  (current guess)" : story.Name,
                Font = UiStyle.BodyFont,
                TextColor = textColor,
                StrokeText = true,
                Location = new Point(6, 4),
                Width = width - CountWidth - 12,
                Height = 20,
            };

            _ = new Label()
            {
                Parent = row,
                // 29 of 148 stories (all of Visions of Eternity, the back half of Janthir Wilds) have no quests in /v2/quests
                // (checked 2026-12-15), so they can never show progress.
                Text = story.TotalQuests == 0 ? "no quests in API" : $"{story.QuestsWithProgress} of {story.TotalQuests} quests",
                Font = UiStyle.BodyFont,
                TextColor = story.HasProgress ? UiStyle.TextSecondary : UiStyle.TextMuted,
                StrokeText = true,
                HorizontalAlignment = HorizontalAlignment.Right,
                Location = new Point(width - CountWidth - 6, 4),
                Width = CountWidth,
                Height = 20,
            };

            // Thin progress bar: a dim track with a fill sized to the share of quests on record.
            var barWidth = width - 12;
            _ = new Panel()
            {
                Parent = row,
                Location = new Point(6, RowHeight - BarHeight - 4),
                Size = new Point(barWidth, BarHeight),
                BackgroundColor = UiStyle.PipTodo,
            };

            if (story.TotalQuests > 0 && story.QuestsWithProgress > 0)
            {
                var fill = (int)Math.Round(barWidth * Math.Min(1.0, story.QuestsWithProgress / (double)story.TotalQuests));
                _ = new Panel()
                {
                    Parent = row,
                    Location = new Point(6, RowHeight - BarHeight - 4),
                    Size = new Point(Math.Max(2, fill), BarHeight),
                    BackgroundColor = guessed ? UiStyle.NearDone : UiStyle.ProgressFill,
                };
            }
        }
    }
}
