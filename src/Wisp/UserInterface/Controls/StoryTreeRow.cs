using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MonoGame.Extended.BitmapFonts;
using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Services;

namespace Wisp.UserInterface.Controls
{
    // 0.3.0: one row of the Story tab's tree (a season, a story or a quest). Paints itself -- chevron,
    // text, count, bar, done marker -- so a row costs one control, and the tree can hold several hundred
    // of them without a pile of child Labels. Chevrons and markers are painted rectangles, not font
    // glyphs: Menomonia has no triangles.
    public class StoryTreeRow : Control
    {
        public const int SeasonHeight = 28;
        public const int StoryHeight = 32;
        public const int QuestHeight = 38;
        public const int GroupHeight = 26;
        public const int AchievementHeight = 24;
        public const int ItemHeight = 20;

        private const int Indent = 18;
        private const int ChevronSlot = 16;
        private const int CountWidth = 150;
        private const int PinWidth = 74;
        private const int BarHeight = 4;
        private const int EyeSize = 18;
        private const int EyeSlot = EyeSize + 8;
        private const int TrackButtonWidth = 118;
        private const int QuestSideWidth = 170;
        private const int QuestButtonTop = 19;

        private static readonly Color DoneColor = new Color(120, 200, 120);

        // 0.3.2: seasons and stories of an expansion the account doesn't own.
        private static readonly Color NotOwnedColor = new Color(110, 110, 110);

        private readonly StoryTreeContext context;
        private readonly Dictionary<string, string> trimCache = new Dictionary<string, string>(StringComparer.Ordinal);
        private bool hovering;

        public StoryTreeRow(StoryTreeContext context, StoryTreeRowKind kind, int depth)
        {
            this.context = context;
            this.Kind = kind;
            this.Depth = depth;
            this.Height = kind == StoryTreeRowKind.Season ? SeasonHeight
                : kind == StoryTreeRowKind.Story ? StoryHeight
                : kind == StoryTreeRowKind.DoneGroup || kind == StoryTreeRowKind.QuestGroup || kind == StoryTreeRowKind.PathGroup || kind == StoryTreeRowKind.AchievementGroup ? GroupHeight
                : kind == StoryTreeRowKind.Achievement ? AchievementHeight
                : kind == StoryTreeRowKind.AchievementItem ? ItemHeight
                : QuestHeight;
            this.MouseEntered += (s, e) =>
            {
                this.hovering = true;
                this.AddLockToTooltip();
            };
            this.MouseLeft += (s, e) => this.hovering = false;
        }

        // Raised for a click on the row body (expand/collapse) and for a click on the story row's pin area.
        public event Action<StoryTreeRow> Toggled;

        public event Action<StoryTreeRow> PinClicked;

        // 0.4.0: a click on a related achievement row.
        public event Action<StoryTreeRow> AchievementClicked;

        // 0.5.0: a click on an achievement row's eye, and on a group row's "Track unfinished".
        public event Action<StoryTreeRow> EyeClicked;

        public event Action<StoryTreeRow> TrackUnfinishedClicked;

        public StoryTreeRowKind Kind { get; }

        public int Depth { get; set; }

        // Position in the flattened tree; the list panel sorts its rows by this.
        public int Order { get; set; }

        public string Key { get; set; }

        public SeasonProgress Season { get; set; }

        public StoryProgress Story { get; set; }

        public QuestProgress Quest { get; set; }

        // 0.4.0: the achievement an Achievement row shows, and the ids an AchievementGroup or Done row counts
        // (the group's in the order shown).
        public int AchievementId { get; set; }

        public IReadOnlyList<int> RelatedAchievementIds { get; set; }

        // 0.8.0: an AchievementGroup row's name, and whether an Achievement row is a meta progress line.
        public string Label { get; set; }

        public bool IsMeta { get; set; }

        // 0.8.4: an AchievementItem row's item; and, on the other rows of a list, achievement id -> the
        // items found there, where the achievement is spread over instances.
        public StoryItem Item { get; set; }

        public IReadOnlyDictionary<int, IReadOnlyList<StoryItem>> Items { get; set; }

        // 0.5.0: the eye's state. The view sets it from the tracker's events; a click never flips it here.
        public bool Tracked { get; set; }

        public bool Expanded { get; set; }

        public bool CanExpand { get; set; }

        private bool IsEffective => this.Kind == StoryTreeRowKind.Story && this.Story != null && this.context.Selection?.StoryId == this.Story.Id;

        // 0.3.5: a collapsed season holding the story in effect takes the in-effect colour, so the
        // active story can be found with everything folded. Open, the story row itself shows it.
        private bool HoldsEffectiveCollapsed => this.Kind == StoryTreeRowKind.Season && !this.Expanded && this.Season != null
            && this.context.Selection?.StoryId is int current && this.Season.Stories.Any(s => s.Id == current);

        private bool IsPinned => this.IsEffective && this.context.Selection.Source == StorySelectionSource.Pinned;

        private bool MouseInPinArea => this.Kind == StoryTreeRowKind.Story && this.RelativeMousePosition.X >= this.Width - PinWidth;

        private bool MouseInEyeArea => this.Kind == StoryTreeRowKind.Achievement && this.RelativeMousePosition.X >= this.Width - EyeSlot;

        // The group row's button, or a quest row's under its count.
        private bool MouseInTrackArea => this.RelativeMousePosition.X >= this.Width - TrackButtonWidth
            && (this.Kind == StoryTreeRowKind.AchievementGroup
                || (this.Kind == StoryTreeRowKind.Quest && this.RelativeMousePosition.Y >= QuestButtonTop && this.TrackableCount() > 0));

        private bool HasQuestAchievements => this.Kind == StoryTreeRowKind.Quest && this.RelatedAchievementIds?.Count > 0;

        // How many of the row's achievements are still to do; all of them until progress is in.
        private int OpenAchievementCount()
        {
            var service = this.context.AchievementService;
            var known = service != null && service.ApiStatus == AchievementApiStatus.Ok;
            var count = 0;
            foreach (var id in this.RelatedAchievementIds ?? Array.Empty<int>())
            {
                count += known && this.context.IsDoneIn(id, this.Items) ? 0 : 1;
            }

            return count;
        }

        // 0.8.0: the open ones "Track these" would add: finish-only ones come with playing the instance.
        private int TrackableCount()
        {
            var service = this.context.AchievementService;
            var known = service != null && service.ApiStatus == AchievementApiStatus.Ok;
            var count = 0;
            foreach (var id in this.RelatedAchievementIds ?? Array.Empty<int>())
            {
                count += this.context.IsFinishOnly(id) || (known && this.context.IsDoneIn(id, this.Items)) ? 0 : 1;
            }

            return count;
        }

        private bool JustPlayIt => this.Kind == StoryTreeRowKind.Achievement && this.context.IsFinishOnly(this.AchievementId);

        // No eye until the achievement is known: the Target List can't make a row without its data. None
        // for a finish-only one, which is never tracked from here, unless it already is and needs a way off.
        private bool HasEye => (this.Tracked || !this.JustPlayIt) && (this.context.AchievementService?.AchievementsById.ContainsKey(this.AchievementId) ?? false);

        protected override void OnRightMouseButtonPressed(Blish_HUD.Input.MouseEventArgs e)
        {
            base.OnRightMouseButtonPressed(e);

            if (this.Kind == StoryTreeRowKind.Achievement && this.HasEye)
            {
                this.context.OpenTrackMenu?.Invoke(this.AchievementId);
            }
        }

        protected override void OnClick(Blish_HUD.Input.MouseEventArgs e)
        {
            base.OnClick(e);

            if (this.MouseInPinArea)
            {
                this.PinClicked?.Invoke(this);
            }
            else if (this.Kind == StoryTreeRowKind.AchievementItem)
            {
                this.AchievementClicked?.Invoke(this);
            }
            else if (this.Kind == StoryTreeRowKind.Achievement)
            {
                if (!this.MouseInEyeArea || (this.JustPlayIt && !this.Tracked))
                {
                    this.AchievementClicked?.Invoke(this);
                }
                else if (this.HasEye)
                {
                    this.EyeClicked?.Invoke(this);
                }
            }
            else if (this.MouseInTrackArea)
            {
                this.TrackUnfinishedClicked?.Invoke(this);
            }
            else if (this.CanExpand)
            {
                this.Toggled?.Invoke(this);
            }
        }

        protected override void Paint(SpriteBatch spriteBatch, Rectangle bounds)
        {
            var x = this.Depth * Indent;

            if (this.IsEffective)
            {
                // 0.3.2: a cyan-tinted band and a wider edge, so the row reads apart at a glance.
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(x, 0, bounds.Width - x, bounds.Height), UiStyle.CardBackground);
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(x, 0, bounds.Width - x, bounds.Height), UiStyle.InEffect * 0.14f);
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(x, 0, 3, bounds.Height), UiStyle.InEffect);
            }
            else if (this.hovering && (this.CanExpand || this.Kind == StoryTreeRowKind.Story || this.Kind == StoryTreeRowKind.Achievement || this.Kind == StoryTreeRowKind.AchievementItem))
            {
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(x, 0, bounds.Width - x, bounds.Height), UiStyle.CardBackgroundHover * 0.5f);
            }

            switch (this.Kind)
            {
                case StoryTreeRowKind.Season:
                    this.PaintSeason(spriteBatch, bounds, x);
                    break;
                case StoryTreeRowKind.Story:
                    this.PaintStory(spriteBatch, bounds, x);
                    break;
                case StoryTreeRowKind.QuestGroup:
                    this.PaintGroup(spriteBatch, bounds, x, "Quests (this character)", CountOfQuests(this.Story?.Quests.Count ?? 0));
                    break;
                case StoryTreeRowKind.PathGroup:
                    this.PaintGroup(spriteBatch, bounds, x, "Other paths (not taken)", CountOfQuests(this.Story?.NotTakenCount ?? 0));
                    break;
                case StoryTreeRowKind.DoneGroup:
                    this.PaintGroup(spriteBatch, bounds, x, $"Done ({this.RelatedAchievementIds?.Count ?? 0})", null);
                    break;
                case StoryTreeRowKind.AchievementGroup:
                    this.PaintAchievementGroup(spriteBatch, bounds, x);
                    break;
                case StoryTreeRowKind.Achievement:
                    this.PaintAchievement(spriteBatch, bounds, x);
                    break;
                case StoryTreeRowKind.AchievementItem:
                    this.PaintItem(spriteBatch, bounds, x);
                    break;
                default:
                    this.PaintQuest(spriteBatch, bounds, x);
                    break;
            }
        }

        private void PaintSeason(SpriteBatch spriteBatch, Rectangle bounds, int x)
        {
            var season = this.Season;
            var holdsEffective = this.HoldsEffectiveCollapsed;
            var color = holdsEffective ? UiStyle.InEffect : season.NotOwned ? NotOwnedColor : season.HasProgress ? UiStyle.Accent : UiStyle.TextMuted;
            if (holdsEffective)
            {
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(x, 0, 3, bounds.Height), UiStyle.InEffect);
            }

            this.PaintChevron(spriteBatch, x + 4, (bounds.Height - 9) / 2, color);

            var started = 0;
            foreach (var story in season.Stories)
            {
                started += story.HasProgress ? 1 : 0;
            }

            var count = started > 0 ? $"{started} of {season.Stories.Count} stories started" : $"{season.Stories.Count} stories";
            var seasonName = season.NotOwned ? season.Name + "  (not owned)" : season.Name;
            var textX = x + ChevronSlot + 4;
            var nameWidth = Math.Max(40, bounds.Width - textX - CountWidth - 8);
            this.DrawShadowed(spriteBatch, this.Trim(seasonName, nameWidth, UiStyle.SectionFont), UiStyle.SectionFont, new Rectangle(textX, 0, nameWidth, bounds.Height), color);
            this.DrawShadowed(spriteBatch, count, UiStyle.BodyFont, new Rectangle(bounds.Width - CountWidth - 6, 0, CountWidth, bounds.Height), UiStyle.TextSecondary, HorizontalAlignment.Right);
        }

        private void PaintStory(SpriteBatch spriteBatch, Rectangle bounds, int x)
        {
            var story = this.Story;
            var effective = this.IsEffective;
            var pinned = this.IsPinned;
            var color = effective ? UiStyle.InEffect : story.NotOwned ? NotOwnedColor : story.HasProgress ? UiStyle.TextPrimary : UiStyle.TextMuted;

            if (this.CanExpand)
            {
                this.PaintChevron(spriteBatch, x + 4, 6, color);
            }

            var name = story.Name;
            if (effective)
            {
                name += pinned ? "  (you picked)" : "  (auto guess)";
            }

            var textX = x + ChevronSlot + 4;
            var countX = bounds.Width - PinWidth - CountWidth - 4;
            var nameWidth = Math.Max(40, countX - textX - 6);
            this.DrawShadowed(spriteBatch, this.Trim(name, nameWidth, UiStyle.BodyFont), UiStyle.BodyFont, new Rectangle(textX, 2, nameWidth, 20), color);
            this.DrawShadowed(spriteBatch, CountText(story), UiStyle.BodyFont, new Rectangle(countX, 2, CountWidth, 20), story.HasProgress ? UiStyle.TextSecondary : UiStyle.TextMuted, HorizontalAlignment.Right);

            // The pin control: always shown on the pinned row, on hover elsewhere, so the list stays quiet.
            if (pinned || this.hovering)
            {
                var inArea = this.hovering && this.MouseInPinArea;
                var pinText = pinned ? (inArea ? "Unpin" : "Pinned") : "I'm here";
                var pinColor = pinned ? UiStyle.InEffect : inArea ? UiStyle.TextPrimary : UiStyle.TextMuted;
                this.DrawShadowed(spriteBatch, pinText, UiStyle.BodyFont, new Rectangle(bounds.Width - PinWidth, 2, PinWidth - 6, 20), pinColor, HorizontalAlignment.Right);
            }

            // Thin progress bar. Branching stories get none: their total adds every branch together, so
            // a share of it would understate a finished story.
            if (!story.IsBranching && story.TotalQuests > 0)
            {
                var barX = textX;
                var barWidth = Math.Max(10, bounds.Width - PinWidth - barX - 4);
                var barY = bounds.Height - BarHeight - 3;
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(barX, barY, barWidth, BarHeight), UiStyle.PipTodo);

                if (story.QuestsWithProgress > 0)
                {
                    var fill = (int)Math.Round(barWidth * Math.Min(1.0, story.QuestsWithProgress / (double)story.TotalQuests));
                    spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(barX, barY, Math.Max(2, fill), BarHeight), effective ? UiStyle.InEffect : UiStyle.ProgressFill);
                }
            }
        }

        // 0.3.3: the folded "Other paths (not taken)" row under a branching story.
        private static string CountOfQuests(int count) => count == 1 ? "1 quest" : $"{count} quests";

        // 0.5.0: also a story's "Quests" row, and (0.6.0) an achievements group's "Done" row.
        private void PaintGroup(SpriteBatch spriteBatch, Rectangle bounds, int x, string label, string count)
        {
            var color = UiStyle.TextMuted;
            this.PaintChevron(spriteBatch, x + 4, (bounds.Height - 9) / 2, color);

            var textX = x + ChevronSlot + 4;
            var nameWidth = Math.Max(40, bounds.Width - textX - CountWidth - 8);
            this.DrawShadowed(spriteBatch, this.Trim(label, nameWidth, UiStyle.BodyFont), UiStyle.BodyFont, new Rectangle(textX, 0, nameWidth, bounds.Height), color);
            this.DrawShadowed(spriteBatch, count, UiStyle.BodyFont, new Rectangle(bounds.Width - CountWidth - 6, 0, CountWidth, bounds.Height), color, HorizontalAlignment.Right);
        }

        // 0.4.0: "Achievements (account)" and its counts. Counted at paint time, so it updates when the
        // account's progress lands without a rebuild.
        private void PaintAchievementGroup(SpriteBatch spriteBatch, Rectangle bounds, int x)
        {
            var color = UiStyle.Accent;
            this.PaintChevron(spriteBatch, x + 4, (bounds.Height - 9) / 2, color);

            var ids = this.RelatedAchievementIds ?? Array.Empty<int>();
            var service = this.context.AchievementService;
            var progressKnown = service != null && service.ApiStatus == AchievementApiStatus.Ok;
            var label = $"{this.Label} · {ids.Count}";
            if (progressKnown)
            {
                var done = 0;
                foreach (var id in ids)
                {
                    done += this.context.IsDoneIn(id, this.Items) ? 1 : 0;
                }

                label = $"{this.Label} · {done} of {ids.Count} done";
            }

            var textX = x + ChevronSlot + 4;
            var nameWidth = Math.Max(40, bounds.Width - textX - TrackButtonWidth - 8);
            this.DrawShadowed(spriteBatch, this.Trim(label, nameWidth, UiStyle.BodyFont), UiStyle.BodyFont, new Rectangle(textX, 0, nameWidth, bounds.Height), color);

            this.PaintTrackButton(spriteBatch, new Rectangle(bounds.Width - TrackButtonWidth, 3, TrackButtonWidth - 6, bounds.Height - 6), "Track unfinished", progressKnown);
        }

        // 0.8.7: a locked achievement says so in its tooltip, with the game's "To unlock" text. Read on
        // each hover from the cached API record, over the tooltip the view set, so a record that arrives
        // later (or an unlock) is picked up.
        private string baseTooltip;

        private void AddLockToTooltip()
        {
            if (this.Kind != StoryTreeRowKind.Achievement || this.context.AchievementService is null)
            {
                return;
            }

            this.baseTooltip = this.baseTooltip ?? this.BasicTooltipText;
            this.BasicTooltipText = this.context.AchievementService.IsLocked(this.AchievementId, out var lockedText)
                ? AchievementLock.TooltipLine(lockedText) + "\n" + this.baseTooltip
                : this.baseTooltip;
        }

        // 0.4.0: one related achievement: done/partial/to-do marker (only once the account's progress is
        // in), name, and "current / max" for one in progress. Read at paint time, like the group count.
        private void PaintAchievement(SpriteBatch spriteBatch, Rectangle bounds, int x)
        {
            var service = this.context.AchievementService;
            string name = null;
            if (service != null && service.AchievementsById.TryGetValue(this.AchievementId, out var entry))
            {
                name = entry.Name?.Trim();
            }

            var progressKnown = service != null && service.ApiStatus == AchievementApiStatus.Ok;
            var done = progressKnown && service.HasFinishedAchievement(this.AchievementId);
            Gw2Sharp.WebApi.V2.Models.AccountAchievement record = null;
            var partial = progressKnown && !done && service.PlayerAchievementsById.TryGetValue(this.AchievementId, out record) && record.Current > 0;

            var markerX = x + 4;
            var markerY = (bounds.Height - 9) / 2;
            const int size = 9;
            if (progressKnown)
            {
                if (done)
                {
                    spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(markerX, markerY, size, size), DoneColor);
                }
                else
                {
                    var outline = partial ? UiStyle.Accent : UiStyle.TextMuted;
                    spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(markerX, markerY, size, 1), outline);
                    spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(markerX, markerY + size - 1, size, 1), outline);
                    spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(markerX, markerY, 1, size), outline);
                    spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(markerX + size - 1, markerY, 1, size), outline);
                    if (partial)
                    {
                        // Partial: the lower half filled.
                        spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(markerX, markerY + (size / 2), size, size - (size / 2)), UiStyle.Accent);
                    }
                }
            }

            var progressText = this.IsMeta && progressKnown ? this.MetaProgress(done)
                : this.JustPlayIt ? "just play it"
                : this.Items?.ContainsKey(this.AchievementId) == true ? this.ItemProgress(progressKnown)
                : partial && record.Max > 0 ? $"{record.Current} / {record.Max}" : null;
            var textX = x + ChevronSlot + 4;
            var locked = service != null && service.IsLocked(this.AchievementId, out _);
            if (locked)
            {
                AchievementLock.Draw(spriteBatch, this, new Rectangle(textX, (bounds.Height - AchievementLock.RowSize) / 2, AchievementLock.RowSize, AchievementLock.RowSize));
                textX += AchievementLock.RowSize + 4;
            }

            var progressWidth = progressText is null ? 0 : 90;
            var width = Math.Max(40, bounds.Width - textX - progressWidth - EyeSlot - 8);
            var color = name is null ? UiStyle.TextMuted : done ? UiStyle.TextSecondary : UiStyle.TextPrimary;
            this.DrawShadowed(spriteBatch, this.Trim(name ?? $"Achievement {this.AchievementId} (loading name…)", width, UiStyle.BodyFont), UiStyle.BodyFont, new Rectangle(textX, 0, width, bounds.Height), color);
            if (progressText != null)
            {
                this.DrawShadowed(spriteBatch, progressText, UiStyle.BodyFont, new Rectangle(bounds.Width - EyeSlot - progressWidth - 6, 0, progressWidth, bounds.Height), UiStyle.TextSecondary, HorizontalAlignment.Right);
            }

            if (this.HasEye)
            {
                var icon = this.Tracked ? this.context.TrackedIcon : this.context.UntrackedIcon;
                var opacity = this.Tracked || (this.hovering && this.MouseInEyeArea) ? 1f : 0.7f;
                spriteBatch.DrawOnCtrl(this, icon, new Rectangle(bounds.Width - EyeSlot + 2, (bounds.Height - EyeSize) / 2, EyeSize, EyeSize), Color.White * opacity);
            }
        }

        // 0.8.4: "1 / 3 here": the items found in this instance, and how many the account has.
        private string ItemProgress(bool progressKnown)
        {
            var items = this.Items[this.AchievementId];
            return progressKnown ? $"{items.Count(i => this.context.IsItemDone(this.AchievementId, i))} / {items.Count} here"
                : $"{items.Count} here";
        }

        // 0.8.4: one item under its achievement: a filled square once the account has it.
        private void PaintItem(SpriteBatch spriteBatch, Rectangle bounds, int x)
        {
            var service = this.context.AchievementService;
            var progressKnown = service != null && service.ApiStatus == AchievementApiStatus.Ok;
            var done = progressKnown && this.context.IsItemDone(this.AchievementId, this.Item);

            const int size = 7;
            var markerX = x + 5;
            var markerY = (bounds.Height - size) / 2;
            if (done)
            {
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(markerX, markerY, size, size), DoneColor);
            }
            else if (progressKnown)
            {
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(markerX, markerY, size, 1), UiStyle.TextMuted);
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(markerX, markerY + size - 1, size, 1), UiStyle.TextMuted);
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(markerX, markerY, 1, size), UiStyle.TextMuted);
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(markerX + size - 1, markerY, 1, size), UiStyle.TextMuted);
            }

            var textX = x + ChevronSlot + 4;
            var width = Math.Max(40, bounds.Width - textX - 8);
            this.DrawShadowed(spriteBatch, this.Trim(this.Item.Name, width, UiStyle.BodyFont), UiStyle.BodyFont, new Rectangle(textX, 0, width, bounds.Height), done ? UiStyle.TextMuted : UiStyle.TextSecondary);
        }

        // "4 / 13" on a meta line: what the account has counted of what the meta asks for.
        private string MetaProgress(bool done)
        {
            this.context.AchievementService.PlayerAchievementsById.TryGetValue(this.AchievementId, out var record);
            var needed = record?.Max > 0 ? record.Max : this.context.TargetOf(this.AchievementId);
            return needed > 0 ? $"{(done ? needed : Math.Min(needed, record?.Current ?? 0))} / {needed}" : null;
        }

        private void PaintQuest(SpriteBatch spriteBatch, Rectangle bounds, int x)
        {
            var quest = this.Quest;

            // 0.3.3: quests on a branch not taken are drawn dimmed.
            var dim = quest.NotTaken ? 0.55f : 1f;

            // Done marker: a filled square for on record, an outline for not.
            var markerX = x + 4;
            var markerY = 6;
            const int size = 9;
            if (quest.Done)
            {
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(markerX, markerY, size, size), DoneColor);
            }
            else
            {
                var outline = UiStyle.TextMuted * dim;
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(markerX, markerY, size, 1), outline);
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(markerX, markerY + size - 1, size, 1), outline);
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(markerX, markerY, 1, size), outline);
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(markerX + size - 1, markerY, 1, size), outline);
            }

            var textX = x + ChevronSlot + 4;
            var sideWidth = this.HasQuestAchievements ? QuestSideWidth : 0;
            var width = Math.Max(40, bounds.Width - textX - sideWidth - 8);
            if (this.HasQuestAchievements)
            {
                this.PaintQuestAchievements(spriteBatch, bounds, x);
            }

            var title = $"Lv {quest.Level}  {quest.Name}";
            this.DrawShadowed(spriteBatch, this.Trim(title, width, UiStyle.BodyFont), UiStyle.BodyFont, new Rectangle(textX, 0, width, 19), (quest.Done ? UiStyle.TextPrimary : UiStyle.TextSecondary) * dim);

            var goal = GoalLine(quest);
            if (!string.IsNullOrEmpty(goal))
            {
                this.DrawShadowed(spriteBatch, this.Trim(goal, width, UiStyle.BodyFont), UiStyle.BodyFont, new Rectangle(textX, 18, width, 18), UiStyle.TextMuted * dim);
            }
        }

        // 0.6.0: a quest with achievements: a chevron in the indent, "N achievements to do" and, while
        // there are any, "Track these".
        private void PaintQuestAchievements(SpriteBatch spriteBatch, Rectangle bounds, int x)
        {
            this.PaintChevron(spriteBatch, x - 12, 6, UiStyle.Accent);

            var open = this.OpenAchievementCount();
            var service = this.context.AchievementService;
            var known = service != null && service.ApiStatus == AchievementApiStatus.Ok;
            var total = this.RelatedAchievementIds.Count;
            var label = !known ? (total == 1 ? "1 achievement" : $"{total} achievements")
                : open == 0 ? "achievements done"
                : $"{total - open} of {total} done";
            this.DrawShadowed(spriteBatch, label, UiStyle.BodyFont, new Rectangle(bounds.Width - QuestSideWidth - 6, 0, QuestSideWidth, 19), known && open == 0 ? UiStyle.TextMuted : UiStyle.Accent, HorizontalAlignment.Right);

            if (this.TrackableCount() > 0)
            {
                this.PaintTrackButton(spriteBatch, new Rectangle(bounds.Width - TrackButtonWidth, QuestButtonTop + 1, TrackButtonWidth - 6, bounds.Height - QuestButtonTop - 2), "Track these", known);
            }
        }

        // Muted until progress is in: without it, finished ones can't be told from unfinished.
        private void PaintTrackButton(SpriteBatch spriteBatch, Rectangle button, string text, bool progressKnown)
        {
            var over = progressKnown && this.hovering && this.MouseInTrackArea;
            var color = !progressKnown ? UiStyle.TextMuted : over ? UiStyle.TextPrimary : UiStyle.TextSecondary;
            spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, button, over ? UiStyle.CardBackgroundHover : UiStyle.CardBackground);
            this.DrawShadowed(spriteBatch, text, UiStyle.BodyFont, button, color, HorizontalAlignment.Center);
        }

        // Right-pointing when collapsed, down when expanded: rows of a 9px-tall triangle.
        private void PaintChevron(SpriteBatch spriteBatch, int x, int y, Color color)
        {
            if (this.Expanded)
            {
                for (var r = 0; r < 5; r++)
                {
                    spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(x + r, y + 2 + r, 9 - (2 * r), 1), color);
                }
            }
            else
            {
                for (var r = 0; r < 9; r++)
                {
                    spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(x + 2, y + r, 5 - Math.Abs(r - 4), 1), color);
                }
            }
        }

        private void DrawShadowed(SpriteBatch spriteBatch, string text, BitmapFont font, Rectangle rect, Color color, HorizontalAlignment align = HorizontalAlignment.Left)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            spriteBatch.DrawStringOnCtrl(this, text, font, new Rectangle(rect.X + 1, rect.Y + 1, rect.Width, rect.Height), UiStyle.ShadowColor, false, align);
            spriteBatch.DrawStringOnCtrl(this, text, font, rect, color, false, align);
        }

        // Trimming measures character by character, so the result is cached rather than redone each frame.
        private string Trim(string text, int width, BitmapFont font)
        {
            var key = text + "\u0001" + width;
            if (!this.trimCache.TryGetValue(key, out var trimmed))
            {
                trimmed = StringUtils.TrimNameToWidth(text ?? string.Empty, width, font);
                this.trimCache[key] = trimmed;
            }

            return trimmed;
        }

        public static string CountText(StoryProgress story)
        {
            if (story.TotalQuests == 0)
            {
                // 29 of 148 stories (all of Visions of Eternity, the back half of Janthir Wilds) have no
                // quests in /v2/quests (checked 2026-12-15), so they can never show progress.
                return "no quests in API";
            }

            if (story.IsBranching)
            {
                return story.QuestsWithProgress == 1 ? "1 quest done" : $"{story.QuestsWithProgress} quests done";
            }

            return $"{story.QuestsWithProgress} of {story.TotalQuests} quests";
        }

        // The journal line: what it says once done for a quest on record, what to do for one that isn't.
        public static string GoalLine(QuestProgress quest)
        {
            if (quest.Goals is null || quest.Goals.Count == 0)
            {
                return null;
            }

            var goal = quest.Done ? quest.Goals[quest.Goals.Count - 1] : quest.Goals[0];
            var text = quest.Done ? goal.Complete : goal.Active;
            return string.IsNullOrWhiteSpace(text) ? null : text.Replace('\n', ' ').Trim();
        }
    }

    public enum StoryTreeRowKind
    {
        Season,
        Story,
        Quest,

        // 0.3.3: groups a branching story's quests on branches the character didn't take.
        PathGroup,

        // 0.4.0: a story's "Achievements (account)" group and its rows.
        AchievementGroup,
        Achievement,

        // 0.5.0: a story's "Quests (this character)" row.
        QuestGroup,

        // 0.6.0: the completed ones inside an achievements group.
        DoneGroup,

        // 0.8.4: one item of an achievement spread over instances, under that achievement's row.
        AchievementItem,
    }

    // Shared by every row of one tree: what's selected right now, read at paint time so a pin change
    // repaints without rebuilding rows.
    public class StoryTreeContext
    {
        public StorySelection Selection { get; set; }

        // 0.4.0: names and account progress for the related achievement rows, read at paint time.
        public IAchievementService AchievementService { get; set; }

        // 0.5.0: the achievement rows' eye, the same art as AchievementCard's.
        public AsyncTexture2D TrackedIcon { get; set; }

        public AsyncTexture2D UntrackedIcon { get; set; }

        // 0.24.1: a right-click on a row with an eye.
        public Action<int> OpenTrackMenu { get; set; }

        // 0.8.0: from story_instances.json, and a meta's own count before the account has a record of it.
        public Func<int, bool> IsFinishOnly { get; set; }

        public Func<int, int> TargetOf { get; set; }

        public bool IsItemDone(int achievementId, StoryItem item)
            => this.AchievementService.HasFinishedAchievement(achievementId) || this.AchievementService.HasFinishedBitIndex(achievementId, item.Bit);

        // 0.8.4: done as far as one list is concerned: the achievement is, or every item of it found there.
        public bool IsDoneIn(int achievementId, IReadOnlyDictionary<int, IReadOnlyList<StoryItem>> items)
            => this.AchievementService.HasFinishedAchievement(achievementId)
                || (items != null && items.TryGetValue(achievementId, out var here) && here.All(i => this.IsItemDone(achievementId, i)));
    }
}
