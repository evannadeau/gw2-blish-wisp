using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Services;
using Wisp.UserInterface.Controls;
using UiStyle = Wisp.UserInterface.UiStyle;

namespace Wisp.UserInterface.Views
{
    // 0.2.0: the current character's story progress. 0.3.0: an explorer tree -- Season > Story > Quests,
    // collapsed except the season holding the story in effect -- with an "I'm here" pin per story.
    //
    // The tree is one flat, scrolling FlowPanel of StoryTreeRow controls. Expanding a node shows its
    // children's rows; collapsing hides them (FlowPanel skips hidden children). Rows are made only the
    // first time they need to show, so a closed season costs one row, and are kept (hidden) after that.
    public class StoryView : View
    {
        private const string CountsHint = "Counts are quests on record for this character: the API can't tell finished from in progress. "
            + "My Story, The Orders of Tyria and Zhaitan branch by race and choices, so they show quests done with no total.";

        private const string SortDefaultText = "Default order";
        private const string SortClosestText = "Closest to done";
        private const string SortStoryText = "Story order";
        private const string SortWikiText = "Wiki order";

        // Shorter filters would match most of 2,000 achievements and make a row for each.
        private const int MinAchievementFilter = 3;

        private static readonly List<Node> NoNodes = new List<Node>();

        private readonly IStoryService storyService;
        private readonly IAchievementService achievementService;
        private readonly IInspectorWindowManager inspectorWindowManager;
        private readonly IAchievementTrackerService achievementTrackerService;
        private readonly IBitAlignmentService bitAlignmentService;
        private readonly IObjectiveHintService objectiveHintService;
        private readonly SettingEntry<StorySortOrder> sortOrder;
        private readonly StoryTreeContext context = new StoryTreeContext();
        private readonly List<Node> roots = new List<Node>();

        // Expand/collapse while a filter is typed: separate from the session state and reset when the
        // filter changes, so clearing the filter puts the tree back as it was.
        private readonly Dictionary<string, bool> filterExpand = new Dictionary<string, bool>(StringComparer.Ordinal);

        private Label headerLabel;
        private Label selectionLabel;
        private StandardButton refreshButton;
        private StandardButton unpinButton;
        private TextBox filterBox;
        private Dropdown sortDropdown;
        private StandardButton expandAllButton;
        private StandardButton collapseAllButton;
        private FlowPanel listPanel;

        private StoryProgressSnapshot renderedSnapshot;
        private IReadOnlyDictionary<int, IReadOnlyList<int>> renderedLinks;
        private string filter = string.Empty;
        private int rowWidth;
        private int expandClicks;
        private int collapseClicks;
        private int? renderedStoryId;

        // 0.3.4: Blish's Scrollbar resets to the top whenever the list's content height changes (its
        // RecalculateLayout zeroes ScrollDistance when the thumb size changes), so every expand,
        // collapse, filter or refresh threw the reader back to the top. The view puts the offset back.
        //
        // 0.3.5: the 0.3.4 restore never took. Setting Scrollbar.ScrollDistance invalidates the bar,
        // and Blish runs Invalidate's layout pass synchronously, so the bar's first RecalculateLayout
        // after the content changed ran *inside* our own setter: it saw the new thumb size, zeroed
        // ScrollDistance, and our PropertyChanged handler ignored that reset because settingScroll was
        // still true. Now the bar is made to recalculate (and reset) first, then the offset is set,
        // then it's checked for ScrollCheckFrames frames and put back if anything moved it.
        private const int ScrollCheckFrames = 10;
        private static readonly Logger ScrollLog = Logger.GetLogger<StoryView>();

        private Scrollbar scrollbar;
        private int? pendingScroll;
        private DateTime pendingScrollUntil;
        private bool settingScroll;
        private int scrollGeneration;

        public StoryView(IStoryService storyService, IAchievementService achievementService, IInspectorWindowManager inspectorWindowManager, IAchievementTrackerService achievementTrackerService, ITextureService textureService, IBitAlignmentService bitAlignmentService, IObjectiveHintService objectiveHintService, SettingEntry<StorySortOrder> sortOrder)
        {
            this.objectiveHintService = objectiveHintService;
            this.bitAlignmentService = bitAlignmentService;
            this.sortOrder = sortOrder;
            this.storyService = storyService;
            this.achievementService = achievementService;
            this.inspectorWindowManager = inspectorWindowManager;
            this.achievementTrackerService = achievementTrackerService;
            this.context.AchievementService = achievementService;
            this.context.TrackedIcon = textureService.GetRefTexture("track_enabled.png");
            this.context.UntrackedIcon = textureService.GetRefTexture("track_disabled.png");
        }

        protected override void Build(Container buildPanel)
        {
            var width = buildPanel.ContentRegion.Width;

            this.headerLabel = new Label()
            {
                Parent = buildPanel,
                Font = UiStyle.HeaderFont,
                Width = width - 110,
                Height = 30,
            };

            UiStyle.ApplyTextPrimary(this.headerLabel);

            this.refreshButton = new StandardButton()
            {
                Parent = buildPanel,
                Text = "Refresh",
                Width = 90,
                Location = new Point(width - 100, 2),
                BasicTooltipText = "Fetch this character's quests again.",
            };
            this.refreshButton.Click += (s, e) => _ = this.storyService.RequestCharacterProgressAsync(force: true);

            this.selectionLabel = new Label()
            {
                Parent = buildPanel,
                Font = UiStyle.BodyFont,
                Location = new Point(0, 32),
                Width = width - 140,
                Height = 40,
                WrapText = true,
                BasicTooltipText = CountsHint,
            };

            UiStyle.ApplyShadow(this.selectionLabel, UiStyle.Accent);

            this.unpinButton = new StandardButton()
            {
                Parent = buildPanel,
                Text = "Use auto guess",
                Width = 130,
                Location = new Point(width - 140, 38),
                BasicTooltipText = "Forget the story you picked and let Wisp guess again.",
                Visible = false,
            };
            this.unpinButton.Click += (s, e) => this.storyService.PinStory(null);

            const int toolbarY = 76;
            const int buttonWidth = 100;
            const int sortWidth = 140;

            this.filterBox = new TextBox()
            {
                Parent = buildPanel,
                PlaceholderText = "Filter stories, quests, achievements...",
                Location = new Point(0, toolbarY),
                Width = width - (2 * buttonWidth) - sortWidth - 25,
                BasicTooltipText = "Shows seasons, stories and quests whose name contains this text,\nand (from 3 letters) achievements.",
            };
            this.filterBox.TextChanged += this.FilterBox_TextChanged;

            this.sortDropdown = new Dropdown()
            {
                Parent = buildPanel,
                Location = new Point(this.filterBox.Right + 5, toolbarY),
                Width = sortWidth,
                BasicTooltipText = "Order of each story's unfinished achievements.",
            };
            this.sortDropdown.Items.Add(SortDefaultText);
            this.sortDropdown.Items.Add(SortClosestText);
            this.sortDropdown.Items.Add(SortStoryText);
            this.sortDropdown.Items.Add(SortWikiText);
            this.sortDropdown.SelectedItem = SortText(this.sortOrder.Value);
            this.sortDropdown.ValueChanged += this.SortDropdown_ValueChanged;

            this.expandAllButton = new StandardButton()
            {
                Parent = buildPanel,
                Text = "Expand all",
                Width = buttonWidth,
                Location = new Point(this.sortDropdown.Right + 5, toolbarY),
            };
            this.expandAllButton.Click += (s, e) => this.SetAll(true);

            this.collapseAllButton = new StandardButton()
            {
                Parent = buildPanel,
                Text = "Collapse all",
                Width = buttonWidth,
                Location = new Point(this.expandAllButton.Right + 5, toolbarY),
            };
            this.collapseAllButton.Click += (s, e) => this.SetAll(false);

            this.listPanel = new FlowPanel()
            {
                Parent = buildPanel,
                Location = new Point(0, toolbarY + Math.Max(this.filterBox.Height, this.expandAllButton.Height) + 6),
                WidthSizingMode = SizingMode.Fill,
                HeightSizingMode = SizingMode.Fill,
                FlowDirection = ControlFlowDirection.SingleTopToBottom,
                OuterControlPadding = new Vector2(6, 4),
                ControlPadding = new Vector2(0, 1),
                ShowBorder = true,
                CanScroll = true,
            };

            this.storyService.Changed += this.Changed;
            this.achievementTrackerService.AchievementTracked += this.Tracker_Changed;
            this.achievementTrackerService.AchievementUntracked += this.Tracker_Changed;
            this.achievementService.PlayerAchievementsLoaded += this.Progress_Changed;
            this.achievementService.ApiStatusChanged += this.Progress_Changed;
            this.sortOrder.SettingChanged += this.SortOrder_SettingChanged;
            this.objectiveHintService.ParentsLoaded += this.Progress_Changed;
            this.achievementService.ApiAchievementsLoaded += this.Progress_Changed;
            this.Render();
            _ = this.storyService.RequestCharacterProgressAsync();
        }

        protected override void Unload()
        {
            this.storyService.Changed -= this.Changed;
            this.achievementTrackerService.AchievementTracked -= this.Tracker_Changed;
            this.achievementTrackerService.AchievementUntracked -= this.Tracker_Changed;
            this.achievementService.PlayerAchievementsLoaded -= this.Progress_Changed;
            this.achievementService.ApiStatusChanged -= this.Progress_Changed;
            this.sortOrder.SettingChanged -= this.SortOrder_SettingChanged;
            this.objectiveHintService.ParentsLoaded -= this.Progress_Changed;
            this.achievementService.ApiAchievementsLoaded -= this.Progress_Changed;
            if (this.sortDropdown != null)
            {
                this.sortDropdown.ValueChanged -= this.SortDropdown_ValueChanged;
            }


            if (this.scrollbar != null)
            {
                this.scrollbar.PropertyChanged -= this.Scrollbar_PropertyChanged;
                this.scrollbar = null;
            }

            if (this.filterBox != null)
            {
                this.filterBox.TextChanged -= this.FilterBox_TextChanged;
            }

            if (this.expandClicks + this.collapseClicks > 0)
            {
                Logger.GetLogger<StoryView>().Info(
                    $"Story tab: {this.expandClicks} expand(s), {this.collapseClicks} collapse(s) this visit; " +
                    $"{this.storyService.SessionExpandState.Count(kv => kv.Value)} node(s) left open for the session.");
            }

            this.DisposeTree();
            base.Unload();
        }

        // Changed is raised off the main thread; controls are touched only on it.
        private void Changed() => GameService.Overlay.QueueMainThreadUpdate(gameTime => this.Render());

        // Untracked can be raised off the main thread too.
        private void Tracker_Changed(int achievementId) => GameService.Overlay.QueueMainThreadUpdate(gameTime => this.SyncEyes(achievementId));

        // One achievement can sit under several stories.
        private void SyncEyes(int achievementId)
        {
            var tracked = this.achievementTrackerService.IsBeingTracked(achievementId);
            foreach (var node in this.AllNodes().Where(n => n.Kind == StoryTreeRowKind.Achievement && n.AchievementId == achievementId && n.Row != null))
            {
                node.Row.Tracked = tracked;
            }
        }

        private static string SortText(StorySortOrder order)
            => order == StorySortOrder.ClosestToDone ? SortClosestText
                : order == StorySortOrder.StoryOrder ? SortStoryText
                : order == StorySortOrder.WikiOrder ? SortWikiText
                : SortDefaultText;

        // Picking from the list only sets the setting; the Settings tab can change it too.
        private void SortDropdown_ValueChanged(object sender, ValueChangedEventArgs e)
            => this.sortOrder.Value = e.CurrentValue == SortClosestText ? StorySortOrder.ClosestToDone
                : e.CurrentValue == SortStoryText ? StorySortOrder.StoryOrder
                : e.CurrentValue == SortWikiText ? StorySortOrder.WikiOrder
                : StorySortOrder.DefaultOrder;

        private void SortOrder_SettingChanged(object sender, ValueChangedEventArgs<StorySortOrder> e)
        {
            this.sortDropdown.SelectedItem = SortText(e.NewValue);

            // Visibility too, even with nothing to move yet: it asks for the text story order goes by.
            GameService.Overlay.QueueMainThreadUpdate(gameTime =>
            {
                this.Rearrange();
                if (this.listPanel?.Parent != null)
                {
                    this.ApplyVisibility();
                }
            });
        }

        // Progress events arrive off the main thread.
        private void Progress_Changed() => GameService.Overlay.QueueMainThreadUpdate(gameTime => this.Rearrange());

        // Moves finished achievements under "Done" and reorders the rest. Does nothing (and leaves the
        // scroll alone) when no row has to move.
        private void Rearrange()
        {
            if (this.listPanel?.Parent is null || this.roots.Count == 0)
            {
                return;
            }

            // Held on a row that doesn't move: following an achievement to its new place would jump.
            var offset = this.listPanel.VerticalScrollOffset;
            var steady = this.listPanel.Children.OfType<StoryTreeRow>()
                .Where(r => r.Visible && r.Bottom > offset && r.Kind != StoryTreeRowKind.Achievement && r.Kind != StoryTreeRowKind.DoneGroup)
                .OrderBy(r => r.Top)
                .FirstOrDefault();
            var anchor = this.CaptureScroll(steady);

            var changed = false;
            foreach (var group in this.AllNodes().Where(n => n.AchievementIds != null).ToList())
            {
                changed |= this.Arrange(group);
            }

            if (!changed)
            {
                return;
            }

            this.LogBefore("progress", anchor);
            this.Renumber();
            this.ApplyVisibility();
            this.listPanel.SortChildren<StoryTreeRow>((a, b) => a.Order.CompareTo(b.Order));
            this.RestoreScroll("progress", anchor);
        }

        // Lays out one achievements group's, or one quest's, achievements from current progress, children
        // under their parents. Returns true when the layout changed.
        private bool Arrange(Node owner)
        {
            var known = this.achievementService.ApiStatus == AchievementApiStatus.Ok;
            var (open, done) = StoryNesting.Layout(
                owner.AchievementIds,
                this.objectiveHintService.ChildIdsOf,
                id => known && this.achievementService.HasFinishedAchievement(id),
                this.SortKey(owner));

            var signature = Signature(open) + "/" + Signature(done);
            if (owner.Signature == signature)
            {
                return false;
            }

            owner.Signature = signature;
            var previous = Descendants(owner).Skip(1).ToList();
            // The top rows first, as shown, then what the list names that sits under one of them: the counts
            // and "Track unfinished" go by everything listed.
            owner.ShownIds = open.Concat(done).Select(n => n.Id).Concat(owner.AchievementIds).Distinct().ToList();
            if (owner.Row != null)
            {
                owner.Row.RelatedAchievementIds = owner.ShownIds;
            }

            var used = new HashSet<Node>();
            this.Attach(owner, owner, string.Empty, open, done, used);

            foreach (var node in previous.Where(n => !used.Contains(n) && n.Row != null))
            {
                this.DisposeRow(node.Row);
                node.Row = null;
            }

            return true;
        }

        private static string Signature(IReadOnlyList<NestedAchievement> level)
            => string.Join(",", level.Select(n => n.IsParent ? $"{n.Id}({Signature(n.Open)}/{Signature(n.Done)})" : n.Id.ToString()));

        // Hangs one level of the layout under a group, a quest or a parent achievement. Nodes are kept by
        // where they sit, so a row survives a re-sort and an achievement under two parents has two rows.
        private void Attach(Node owner, Node holder, string path, IReadOnlyList<NestedAchievement> open, IReadOnlyList<NestedAchievement> done, HashSet<Node> used)
        {
            holder.Children.Clear();
            foreach (var item in open)
            {
                this.AttachOne(owner, holder, path, item, used);
            }

            if (done.Count == 0)
            {
                return;
            }

            var doneNode = CachedNode(owner, "done:" + owner.Scope + (path.Length == 0 ? string.Empty : ":" + path), StoryTreeRowKind.DoneGroup, 0);
            doneNode.Parent = holder;
            doneNode.ShownIds = done.Select(n => n.Id).ToList();
            doneNode.Children.Clear();
            holder.Children.Add(doneNode);
            used.Add(doneNode);
            if (doneNode.Row != null)
            {
                doneNode.Row.RelatedAchievementIds = doneNode.ShownIds;
            }

            foreach (var item in done)
            {
                this.AttachOne(owner, doneNode, path, item, used);
            }
        }

        private void AttachOne(Node owner, Node holder, string path, NestedAchievement item, HashSet<Node> used)
        {
            var below = path.Length == 0 ? item.Id.ToString() : path + ">" + item.Id;
            var node = CachedNode(owner, "achievement:" + owner.Scope + ":" + below, StoryTreeRowKind.Achievement, item.Id);
            node.Parent = holder;
            holder.Children.Add(node);
            used.Add(node);
            this.Attach(owner, node, below, item.Open, item.Done, used);
            if (node.Row != null)
            {
                node.Row.BasicTooltipText = Tooltip(node);
            }
        }

        private static Node CachedNode(Node owner, string key, StoryTreeRowKind kind, int achievementId)
        {
            if (!owner.Cache.TryGetValue(key, out var node))
            {
                node = new Node { Kind = kind, Key = key, Story = owner.Story, AchievementId = achievementId };
                owner.Cache[key] = node;
            }

            return node;
        }

        // How far along an unfinished achievement is, 0 to 1: current / max, or its steps done (the
        // Inspector's own ticks included) where that says more.
        private double ProgressShare(int achievementId)
        {
            var share = this.achievementService.PlayerAchievementsById.TryGetValue(achievementId, out var record) && record.Max > 0
                ? (double)record.Current / record.Max
                : 0;

            if (this.bitAlignmentService.TryGetCachedAchievement(achievementId, out var api) && api.Bits?.Count > 0)
            {
                var steps = Enumerable.Range(0, api.Bits.Count).Count(bit => this.achievementService.HasFinishedBitIndex(achievementId, bit));
                share = Math.Max(share, (double)steps / api.Bits.Count);
            }

            return share;
        }

        // An open list is laid out afresh, as its text may have arrived since it was last arranged. True
        // when rows moved, so the panel needs sorting.
        private bool LayOutOpened(Node owner)
        {
            var moved = this.Arrange(owner);
            if (moved)
            {
                this.Renumber();
            }

            this.FetchForStoryOrder(owner);
            return moved;
        }

        // Each parent's children in the order its rows are laid out, done ones last.
        private static Dictionary<int, IReadOnlyList<int>> LaidOutChildren(Node owner)
            => Descendants(owner)
                .Where(n => n.Kind == StoryTreeRowKind.Achievement && n.Children.Count > 0)
                .GroupBy(n => n.AchievementId)
                .ToDictionary(
                    g => g.Key,
                    g => (IReadOnlyList<int>)g.First().Children
                        .SelectMany(c => c.Kind == StoryTreeRowKind.DoneGroup ? c.Children : Enumerable.Repeat(c, 1))
                        .Select(c => c.AchievementId)
                        .ToList());

        // What a list's unfinished rows sort by, highest first; null keeps the default order.
        private Func<int, double> SortKey(Node owner)
        {
            if (this.sortOrder.Value == StorySortOrder.StoryOrder)
            {
                return this.StoryShare(owner);
            }

            if (this.sortOrder.Value == StorySortOrder.WikiOrder)
            {
                return StoryOrdering.WikiShare(this.storyService.WikiRanks);
            }

            return this.sortOrder.Value == StorySortOrder.ClosestToDone && this.achievementService.ApiStatus == AchievementApiStatus.Ok
                ? this.ProgressShare
                : (Func<int, double>)null;
        }

        // Story order: the rank negated. Quests are matched by the API's text; until that is fetched the
        // wiki's lists alone decide.
        private Func<int, double> StoryShare(Node owner)
        {
            var achievements = new List<(int Id, string Name, string Description, string Requirement)>();
            foreach (var id in this.WithDescendants(owner.AchievementIds))
            {
                if (this.bitAlignmentService.TryGetCachedAchievement(id, out var api))
                {
                    achievements.Add((id, api.Name, api.Description, api.Requirement));
                }
            }

            // The matching is all regex, so it is redone only when more text has arrived.
            if (owner.QuestIndex != null && owner.QuestIndexFrom == achievements.Count)
            {
                return this.StoryShare(owner, owner.QuestIndex);
            }

            // Quests are in play order.
            var quests = owner.Story.Quests.Select(q => (q.Id, q.Name)).ToList();
            var matches = StoryQuestMatch.Match(quests, achievements);
            var questIndex = new Dictionary<int, int>();
            for (var i = 0; i < quests.Count; i++)
            {
                if (matches.TryGetValue(quests[i].Id, out var ids))
                {
                    foreach (var id in ids.Where(id => !questIndex.ContainsKey(id)))
                    {
                        questIndex[id] = i;
                    }
                }
            }

            owner.QuestIndex = questIndex;
            owner.QuestIndexFrom = achievements.Count;
            return this.StoryShare(owner, questIndex);
        }

        private Func<int, double> StoryShare(Node owner, IReadOnlyDictionary<int, int> questIndex)
        {
            var ranks = StoryOrdering.StoryRanks(owner.AchievementIds, this.objectiveHintService.ChildIdsOf, id => questIndex.TryGetValue(id, out var index) ? index : (int?)null);
            return id => ranks.TryGetValue(id, out var rank) ? -rank : double.MinValue;
        }

        private IReadOnlyList<int> WithDescendants(IReadOnlyList<int> ids)
        {
            var all = ids.Distinct().ToList();
            var seen = new HashSet<int>(all);
            for (var i = 0; i < all.Count; i++)
            {
                all.AddRange((this.objectiveHintService.ChildIdsOf(all[i]) ?? Array.Empty<int>()).Where(seen.Add).ToList());
            }

            return all;
        }

        // Story order needs the API's text for everything in an open list, parents' children included,
        // which nothing else may have fetched.
        private void FetchForStoryOrder(Node group)
        {
            if (this.sortOrder.Value != StorySortOrder.StoryOrder || group.FetchRequested)
            {
                return;
            }

            var ids = this.WithDescendants(group.AchievementIds).Where(id => !this.bitAlignmentService.TryGetCachedAchievement(id, out _)).ToList();
            if (ids.Count == 0)
            {
                return;
            }

            group.FetchRequested = true;
            _ = Task.Run(async () =>
            {
                var fetched = 0;
                try
                {
                    fetched = (await this.bitAlignmentService.GetAchievementsAsync(ids)).Count;
                }
                catch (Exception ex)
                {
                    Logger.GetLogger<StoryView>().Warn(ex, "Story tab: couldn't fetch achievements to put in story order.");
                }

                GameService.Overlay.QueueMainThreadUpdate(gameTime =>
                {
                    // Nothing came back: the next expand or collapse tries again.
                    group.FetchRequested = fetched > 0;
                    if (fetched > 0)
                    {
                        this.Rearrange();
                    }
                });
            });
        }

        // The list panel shows rows by Order: tree order, top to bottom.
        private void Renumber()
        {
            var order = 0;
            foreach (var node in this.AllNodes())
            {
                node.Order = order++;
                if (node.Row != null)
                {
                    node.Row.Order = node.Order;
                }
            }
        }

        private void Render()
        {
            if (this.listPanel is null || this.listPanel.Parent is null)
            {
                return;
            }

            var status = this.storyService.Status;
            var name = this.storyService.CharacterName;
            var snapshot = this.storyService.Snapshot;
            var selection = this.storyService.Selection;

            this.refreshButton.Enabled = status == StoryStatus.Ok || status == StoryStatus.CharacterFetchFailed;
            this.headerLabel.Text = name is null ? "Story: no character" : $"Story: {name}";

            var stale = snapshot is null || snapshot.CharacterName != name;
            this.context.Selection = stale ? null : selection;
            this.unpinButton.Visible = !stale && selection.Source == StorySelectionSource.Pinned;

            var message = StatusMessage(status);
            if (message != null)
            {
                this.selectionLabel.Text = message;

                // A tree left over from another character would read as this one's, so it goes.
                if (stale)
                {
                    this.DisposeTree();
                    return;
                }
            }
            else
            {
                this.selectionLabel.Text = selection.Reason ?? "No story quests on record for this character yet.";
            }

            // A refresh rebuilds every row; keep the reader's place unless it's another character's tree.
            var sameCharacter = this.renderedSnapshot != null && snapshot != null && this.renderedSnapshot.CharacterName == snapshot.CharacterName;
            var anchor = sameCharacter ? this.CaptureScroll(null) : null;
            if (anchor != null)
            {
                this.LogBefore("refresh", anchor);
            }

            // The season open by default follows the story in effect. When that story changes while the
            // reader is in the tree (scrolled, or they just picked one), a season open by default stays
            // open instead of folding under them.
            var storyId = this.context.Selection?.StoryId;
            var readerInTree = anchor != null || this.context.Selection?.Source == StorySelectionSource.Pinned;
            if (sameCharacter && readerInTree && storyId != this.renderedStoryId)
            {
                this.KeepDefaultOpenSeasons();
            }

            this.renderedStoryId = storyId;

            // 0.4.0: the story achievement links can land after the snapshot; a new map rebuilds too.
            var links = this.storyService.StoryAchievements;
            if (!ReferenceEquals(snapshot, this.renderedSnapshot) || !ReferenceEquals(links, this.renderedLinks))
            {
                this.BuildModel(snapshot, links);
            }

            this.ApplyVisibility();
            this.RestoreScroll("refresh", anchor);
        }

        private void KeepDefaultOpenSeasons()
        {
            if (this.filter.Length > 0)
            {
                return;
            }

            foreach (var season in this.roots)
            {
                if (season.Row != null && season.Row.Visible && season.Row.Expanded && !this.storyService.SessionExpandState.ContainsKey(season.Key))
                {
                    this.storyService.SessionExpandState[season.Key] = true;
                }
            }
        }

        // Where the reader is: a row on screen (the given one, else the top one showing) and how far it
        // sits below the top of the view. Null when the list is at the top, where the reset is harmless.
        private ScrollAnchor CaptureScroll(StoryTreeRow preferred)
        {
            if (this.listPanel is null)
            {
                return null;
            }

            var offset = this.listPanel.VerticalScrollOffset;
            if (offset <= 0)
            {
                return null;
            }

            var row = preferred;
            if (row is null || !row.Visible)
            {
                row = this.listPanel.Children.OfType<StoryTreeRow>()
                    .Where(r => r.Visible && r.Bottom > offset)
                    .OrderBy(r => r.Top)
                    .FirstOrDefault();
            }

            return new ScrollAnchor { Offset = offset, Key = row?.Key, Delta = row is null ? 0 : row.Top - offset };
        }

        private void LogBefore(string what, ScrollAnchor anchor)
        {
            ScrollLog.Info(anchor is null
                ? $"Story scroll [{what}] before: offset {this.listPanel?.VerticalScrollOffset ?? 0} (at top, nothing to keep)."
                : $"Story scroll [{what}] before: offset {anchor.Offset}, anchor row {anchor.Key ?? "none"} at {anchor.Delta}px from the top of the view.");
        }

        private void RestoreScroll(string what, ScrollAnchor anchor)
        {
            if (anchor is null)
            {
                return;
            }

            var bar = this.FindScrollbar();
            ScrollLog.Info($"Story scroll [{what}] after rebuild: offset {this.listPanel.VerticalScrollOffset}, bar distance {bar?.ScrollDistance.ToString("0.000") ?? "no bar"}, content range {this.ScrollRange()}.");

            var target = anchor.Offset;
            if (anchor.Key != null)
            {
                var row = this.listPanel.Children.OfType<StoryTreeRow>().FirstOrDefault(r => r.Visible && r.Key == anchor.Key);
                if (row != null)
                {
                    target = row.Top - anchor.Delta;
                }
            }

            this.pendingScroll = Math.Max(0, target);
            this.pendingScrollUntil = DateTime.UtcNow.AddMilliseconds(1000);
            var generation = ++this.scrollGeneration;
            this.ApplyPendingScroll(what, "now");

            // Belt and braces: whatever else lays the bar out over the next frames, check the offset
            // each frame and put it back if it moved.
            this.QueueScrollCheck(what, generation, 1);
        }

        private void QueueScrollCheck(string what, int generation, int frame)
        {
            GameService.Overlay.QueueMainThreadUpdate(gameTime =>
            {
                if (generation != this.scrollGeneration || this.listPanel?.Parent is null)
                {
                    return;
                }

                if (this.pendingScroll is null)
                {
                    ScrollLog.Info($"Story scroll [{what}] frame {frame}: offset {this.listPanel.VerticalScrollOffset}, restore dropped (reader scrolled or time up).");
                    return;
                }

                var want = Math.Min(this.pendingScroll.Value, Math.Max(0, this.ScrollRange()));
                var have = this.listPanel.VerticalScrollOffset;
                if (Math.Abs(have - want) > 1)
                {
                    ScrollLog.Info($"Story scroll [{what}] frame {frame}: offset {have}, wanted {want}; putting it back.");
                    this.ApplyPendingScroll(what, $"frame {frame}");
                }
                else
                {
                    ScrollLog.Info($"Story scroll [{what}] frame {frame}: offset {have}, wanted {want}; holds.");
                }

                if (frame < ScrollCheckFrames)
                {
                    this.QueueScrollCheck(what, generation, frame + 1);
                }
                else
                {
                    this.pendingScroll = null;
                }
            });
        }

        // Mirrors Scrollbar: lowest = max(lowest visible child bottom, view height); range = lowest - view.
        private int ScrollRange()
        {
            var view = this.listPanel.ContentRegion.Height;
            var lowest = Math.Max(view, this.listPanel.Children.Where(c => c.Visible).Select(c => c.Bottom).DefaultIfEmpty(0).Max());
            return lowest - view;
        }

        private void ApplyPendingScroll(string what, string attempt)
        {
            var bar = this.FindScrollbar();
            if (bar is null || this.pendingScroll is null)
            {
                ScrollLog.Info($"Story scroll [{what}] restore {attempt}: skipped ({(bar is null ? "no scrollbar found" : "nothing pending")}).");
                return;
            }

            this.settingScroll = true;
            try
            {
                // Let the bar take in the new content height now, under our guard: this is the pass
                // that zeroes ScrollDistance. Afterwards the thumb size is current, so the set below
                // doesn't trigger a second reset.
                bar.Invalidate();

                var range = this.ScrollRange();
                if (range > 0)
                {
                    bar.ScrollDistance = MathHelper.Clamp((this.pendingScroll.Value + 0.5f) / range, 0f, 1f);
                }

                ScrollLog.Info($"Story scroll [{what}] restore {attempt}: target {this.pendingScroll.Value}, range {range}, bar distance {bar.ScrollDistance:0.000}, offset now {this.listPanel.VerticalScrollOffset}.");
            }
            finally
            {
                this.settingScroll = false;
            }
        }

        private Scrollbar FindScrollbar()
        {
            if (this.scrollbar != null && this.scrollbar.Parent != null && this.scrollbar.AssociatedContainer == this.listPanel)
            {
                return this.scrollbar;
            }

            if (this.scrollbar != null)
            {
                this.scrollbar.PropertyChanged -= this.Scrollbar_PropertyChanged;
            }

            this.scrollbar = this.listPanel?.Parent?.Children.OfType<Scrollbar>().FirstOrDefault(s => s.AssociatedContainer == this.listPanel);
            if (this.scrollbar != null)
            {
                this.scrollbar.PropertyChanged += this.Scrollbar_PropertyChanged;
            }

            return this.scrollbar;
        }

        private void Scrollbar_PropertyChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (this.settingScroll || this.pendingScroll is null || e.PropertyName != nameof(Scrollbar.ScrollDistance))
            {
                return;
            }

            if (DateTime.UtcNow > this.pendingScrollUntil || ((Scrollbar)sender).ScrollDistance > 0f)
            {
                // Time's up, or the reader scrolled: their scroll wins.
                this.pendingScroll = null;
                return;
            }

            // Scrollbar's reset to the top after the content changed: put the offset back.
            this.ApplyPendingScroll("bar reset", "on reset");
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

        // The node model for the whole tree: plain objects, cheap. Rows (controls) come later, on demand.
        private void BuildModel(StoryProgressSnapshot snapshot, IReadOnlyDictionary<int, IReadOnlyList<int>> links)
        {
            this.DisposeTree();
            this.renderedSnapshot = snapshot;
            this.renderedLinks = links;
            this.rowWidth = Math.Max(240, this.listPanel.ContentRegion.Width - 24);

            foreach (var season in snapshot.Seasons)
            {
                var seasonNode = new Node { Kind = StoryTreeRowKind.Season, Key = "season:" + season.Id, Season = season };

                foreach (var story in season.Stories)
                {
                    var storyNode = new Node { Kind = StoryTreeRowKind.Story, Key = "story:" + story.Id, Story = story, Parent = seasonNode };

                    // 0.4.0: related achievements first, so under the story in effect the group sits
                    // straight below the story row even while its quests are folded.
                    if (links != null && links.TryGetValue(story.Id, out var achievementIds) && achievementIds.Count > 0)
                    {
                        var group = new Node { Kind = StoryTreeRowKind.AchievementGroup, Key = "achievements:" + story.Id, Story = story, Parent = storyNode };
                        SetAchievements(group, achievementIds, story.Id.ToString());
                        this.Arrange(group);
                        storyNode.Children.Add(group);
                    }

                    // 0.5.0: the quests sit under one row, closed by default for My Story (the branching
                    // stories) and open for the rest (0.6.0).
                    var questParent = storyNode;
                    if (story.Quests.Count > 0)
                    {
                        questParent = new Node { Kind = StoryTreeRowKind.QuestGroup, Key = "quests:" + story.Id, Story = story, Parent = storyNode };
                        storyNode.Children.Add(questParent);
                    }

                    // 0.3.3: quests on the character's path in order, then one folded group for the
                    // branches it provably didn't take. NotTaken is only ever set on branching stories.
                    foreach (var quest in story.Quests.Where(q => !q.NotTaken))
                    {
                        questParent.Children.Add(new Node { Kind = StoryTreeRowKind.Quest, Key = "quest:" + quest.Id, Story = story, Quest = quest, Parent = questParent });
                    }

                    if (story.NotTakenCount > 0)
                    {
                        var group = new Node { Kind = StoryTreeRowKind.PathGroup, Key = "paths:" + story.Id, Story = story, Parent = questParent };
                        foreach (var quest in story.Quests.Where(q => q.NotTaken))
                        {
                            group.Children.Add(new Node { Kind = StoryTreeRowKind.Quest, Key = "quest:" + quest.Id, Story = story, Quest = quest, Parent = group });
                        }

                        questParent.Children.Add(group);
                    }

                    seasonNode.Children.Add(storyNode);
                }

                this.roots.Add(seasonNode);
            }

            this.Renumber();
        }

        private void DisposeTree()
        {
            foreach (var row in this.AllNodes().Where(n => n.Row != null).Select(n => n.Row).ToList())
            {
                this.DisposeRow(row);
            }

            this.roots.Clear();
            this.renderedSnapshot = null;
            this.renderedLinks = null;
        }

        private void DisposeRow(StoryTreeRow row)
        {
            row.Toggled -= this.Row_Toggled;
            row.PinClicked -= this.Row_PinClicked;
            row.AchievementClicked -= this.Row_AchievementClicked;
            row.EyeClicked -= this.Row_EyeClicked;
            row.TrackUnfinishedClicked -= this.Row_TrackUnfinishedClicked;
            row.Dispose();
        }

        private IEnumerable<Node> AllNodes() => this.roots.SelectMany(Descendants);

        private static IEnumerable<Node> Descendants(Node node) => new[] { node }.Concat(node.Children.SelectMany(Descendants));

        // A story's quest nodes, those in its "Quests" and "Other paths" groups included.
        private static IEnumerable<Node> QuestNodes(Node story) => Descendants(story).Where(n => n.Kind == StoryTreeRowKind.Quest);

        // Walks the model and shows exactly the rows that should show, making any missing ones.
        private void ApplyVisibility()
        {
            if (this.roots.Count == 0)
            {
                return;
            }

            var filtering = this.filter.Length > 0;
            var created = false;
            var toFetch = new List<Node>();

            this.listPanel.SuspendLayout();
            try
            {
                foreach (var season in this.roots)
                {
                    var seasonSelf = !filtering || this.Matches(season.Season.Name);
                    var storyMatches = season.Children.Select(st => (Node: st, Self: !filtering || this.Matches(st.Story.Name), Quests: filtering ? QuestNodes(st).Where(q => this.Matches(q.Quest.Name)).ToList() : NoNodes, Hits: this.FindHits(AchievementGroup(st)))).ToList();
                    var seasonVisible = seasonSelf || storyMatches.Any(m => m.Self || m.Quests.Count > 0 || m.Hits.Shown.Count > 0);
                    var seasonOpen = seasonVisible && this.IsExpanded(season, filtering && !seasonSelf);

                    created |= this.Show(season, seasonVisible, seasonOpen, canExpand: season.Children.Count > 0);

                    foreach (var (story, storySelf, quests, hits) in storyMatches)
                    {
                        // Under a filter: a season that matched by name shows all its stories; otherwise
                        // only the stories that match, by name, through a quest or through an achievement.
                        var found = quests.Count > 0 || hits.Shown.Count > 0;
                        var storyVisible = seasonOpen && (!filtering || seasonSelf || storySelf || found);
                        var matchOnly = filtering && !storySelf && !seasonSelf && found;
                        var storyOpen = storyVisible && this.IsExpanded(story, matchOnly);

                        created |= this.Show(story, storyVisible, storyOpen, canExpand: story.Children.Count > 0);

                        // 0.6.0: an open story's quests get their achievements, at once if the API text
                        // is already cached, else after a fetch.
                        if (storyOpen && !this.TryMatchQuests(story))
                        {
                            toFetch.Add(story);
                        }

                        foreach (var child in story.Children)
                        {
                            if (child.Kind == StoryTreeRowKind.AchievementGroup)
                            {
                                // 0.4.0: under the story in effect the group shows even with the story
                                // folded; under any other story, once it's opened. Hidden when only a
                                // quest matched the filter.
                                var inEffect = this.context.Selection?.StoryId == story.Story.Id;
                                var achievementsVisible = storyVisible && (storyOpen || inEffect) && (!matchOnly || hits.Shown.Count > 0);
                                var achievementsOpen = achievementsVisible && this.IsExpanded(child, hits.Shown.Count > 0);
                                created |= this.Show(child, achievementsVisible, achievementsOpen, canExpand: true);
                                created |= achievementsOpen && this.LayOutOpened(child);
                                created |= this.ShowAchievements(child, achievementsOpen, matchOnly ? hits.Shown : null, hits.Open);

                                continue;
                            }

                            created |= this.ShowQuests(child, storyOpen, matchOnly, quests);
                        }
                    }
                }

                if (created)
                {
                    this.listPanel.SortChildren<StoryTreeRow>((a, b) => a.Order.CompareTo(b.Order));
                }
            }
            finally
            {
                this.listPanel.ResumeLayout(true);
            }

            this.listPanel.RecalculateLayout();

            if (toFetch.Count > 0)
            {
                this.FetchQuestAchievements(toFetch);
            }
        }

        private static Node AchievementGroup(Node story) => story.Children.FirstOrDefault(c => c.Kind == StoryTreeRowKind.AchievementGroup);

        private static IReadOnlyList<int> LinkedIds(Node story) => AchievementGroup(story)?.AchievementIds;

        // False when the story's quests still need their achievements' API text.
        private bool TryMatchQuests(Node story)
        {
            var ids = LinkedIds(story);
            if (story.QuestsMatched || story.FetchRequested || ids is null || !QuestNodes(story).Any())
            {
                return true;
            }

            if (!ids.All(id => this.bitAlignmentService.TryGetCachedAchievement(id, out _)))
            {
                return false;
            }

            this.MatchQuests(story);
            return true;
        }

        private void FetchQuestAchievements(List<Node> stories)
        {
            foreach (var story in stories)
            {
                story.FetchRequested = true;
            }

            var ids = stories.SelectMany(LinkedIds).Distinct().ToList();
            _ = Task.Run(async () =>
            {
                var fetched = 0;
                try
                {
                    fetched = (await this.bitAlignmentService.GetAchievementsAsync(ids)).Count;
                }
                catch (Exception ex)
                {
                    Logger.GetLogger<StoryView>().Warn(ex, "Story tab: couldn't fetch achievements to match to quests.");
                }

                GameService.Overlay.QueueMainThreadUpdate(gameTime => this.QuestAchievementsFetched(stories, fetched));
            });
        }

        private void QuestAchievementsFetched(List<Node> stories, int fetched)
        {
            // The tab was closed or the tree rebuilt while the fetch ran.
            var live = stories.Where(s => this.roots.Contains(s.Parent)).ToList();
            if (this.listPanel?.Parent is null || live.Count == 0)
            {
                return;
            }

            // Nothing came back: leave them unmatched, so the next expand or collapse tries again.
            if (fetched == 0)
            {
                foreach (var story in live)
                {
                    story.FetchRequested = false;
                }

                return;
            }

            var anchor = this.CaptureScroll(null);
            this.LogBefore("quest achievements", anchor);
            foreach (var story in live)
            {
                this.MatchQuests(story);
            }

            this.ApplyVisibility();
            this.listPanel.SortChildren<StoryTreeRow>((a, b) => a.Order.CompareTo(b.Order));
            this.RestoreScroll("quest achievements", anchor);
        }

        // Hangs each matching achievement under its quests. An id the API didn't return matches nothing.
        private void MatchQuests(Node story)
        {
            story.QuestsMatched = true;

            var achievements = new List<(int Id, string Name, string Description, string Requirement)>();
            foreach (var id in LinkedIds(story))
            {
                if (this.bitAlignmentService.TryGetCachedAchievement(id, out var api))
                {
                    achievements.Add((id, api.Name, api.Description, api.Requirement));
                }
            }

            var quests = QuestNodes(story).ToList();
            var matches = StoryQuestMatch.Match(quests.Select(q => (q.Quest.Id, q.Quest.Name)), achievements);
            foreach (var quest in quests)
            {
                if (!matches.TryGetValue(quest.Quest.Id, out var ids))
                {
                    continue;
                }

                SetAchievements(quest, ids, "q" + quest.Quest.Id);
                this.Arrange(quest);
                if (quest.Row != null)
                {
                    quest.Row.BasicTooltipText = Tooltip(quest);
                }
            }

            this.Renumber();
        }

        // Marks a group or a quest as a list of achievements; Arrange makes its rows.
        private static void SetAchievements(Node owner, IReadOnlyList<int> ids, string scope)
        {
            owner.AchievementIds = ids;
            owner.Scope = scope;
        }

        // Which rows of a story's achievements group a filter found: those to show (matches, everything
        // above and below them) and those to open (above a match).
        private FilterHits FindHits(Node group)
        {
            var hits = new FilterHits();
            if (group != null && this.filter.Length >= MinAchievementFilter)
            {
                this.FindHits(group, hits);
            }

            return hits;
        }

        private bool FindHits(Node holder, FilterHits hits)
        {
            var found = false;
            foreach (var child in holder.Children)
            {
                var self = child.Kind == StoryTreeRowKind.Achievement
                    && this.achievementService.AchievementsById.TryGetValue(child.AchievementId, out var entry)
                    && this.Matches(entry.Name);
                var below = this.FindHits(child, hits);

                if (below)
                {
                    hits.Open.Add(child);
                }

                if (self)
                {
                    hits.Shown.UnionWith(Descendants(child));
                }

                if (self || below)
                {
                    hits.Shown.Add(child);
                    found = true;
                }
            }

            return found;
        }

        // A quest row, or a "Quests" / "Other paths" group with what's under it. Under a filter that
        // only matched quests, just the matches show, and the groups holding them open.
        private bool ShowQuests(Node node, bool parentOpen, bool questMatchOnly, List<Node> matches)
        {
            if (node.Kind == StoryTreeRowKind.Quest)
            {
                var questVisible = parentOpen && (!questMatchOnly || matches.Contains(node));
                var expandable = node.Children.Count > 0;
                var questOpen = questVisible && expandable && this.IsExpanded(node, false);
                var moved = questOpen && this.LayOutOpened(node);
                return moved
                    | this.Show(node, questVisible, questOpen, canExpand: expandable)
                    | this.ShowAchievements(node, questOpen);
            }

            var groupMatch = questMatchOnly && Descendants(node).Any(matches.Contains);
            var visible = parentOpen && (!questMatchOnly || groupMatch);
            var open = visible && this.IsExpanded(node, groupMatch);
            var created = this.Show(node, visible, open, canExpand: node.Children.Count > 0);

            foreach (var child in node.Children)
            {
                created |= this.ShowQuests(child, open, questMatchOnly, matches);
            }

            return created;
        }

        // The achievement rows under a group, a quest or a parent achievement, the finished ones behind
        // their "Done" row. With "only", rows outside it stay hidden.
        private bool ShowAchievements(Node owner, bool open, HashSet<Node> only = null, HashSet<Node> reveal = null)
        {
            var created = false;
            foreach (var item in owner.Children)
            {
                var visible = open && (only is null || only.Contains(item));
                var expandable = item.Children.Count > 0;
                var itemOpen = visible && expandable && this.IsExpanded(item, reveal?.Contains(item) ?? false);
                created |= this.Show(item, visible, itemOpen, canExpand: expandable);
                created |= this.ShowAchievements(item, itemOpen, only, reveal);
            }

            return created;
        }

        // Returns true when a row had to be made.
        private bool Show(Node node, bool visible, bool expanded, bool canExpand)
        {
            if (!visible)
            {
                if (node.Row != null)
                {
                    node.Row.Visible = false;
                }

                return false;
            }

            var created = false;
            if (node.Row is null)
            {
                node.Row = new StoryTreeRow(this.context, node.Kind, Depth(node))
                {
                    Width = this.rowWidth,
                    Order = node.Order,
                    Key = node.Key,
                    Season = node.Season,
                    Story = node.Story,
                    Quest = node.Quest,
                    AchievementId = node.AchievementId,
                    RelatedAchievementIds = node.ShownIds,
                    BasicTooltipText = Tooltip(node),
                    Tracked = node.Kind == StoryTreeRowKind.Achievement && this.achievementTrackerService.IsBeingTracked(node.AchievementId),
                    Parent = this.listPanel,
                };
                node.Row.Toggled += this.Row_Toggled;
                node.Row.PinClicked += this.Row_PinClicked;
                node.Row.AchievementClicked += this.Row_AchievementClicked;
                node.Row.EyeClicked += this.Row_EyeClicked;
                node.Row.TrackUnfinishedClicked += this.Row_TrackUnfinishedClicked;
                created = true;
            }

            // An achievement moving into or out of "Done" changes depth.
            node.Row.Depth = Depth(node);
            node.Row.CanExpand = canExpand;
            node.Row.Expanded = expanded && canExpand;
            node.Row.Visible = true;
            return created;
        }

        private static int Depth(Node node) => node.Parent is null ? 0 : 1 + Depth(node.Parent);

        // Session state first; with none, a season starts open only if it holds the story in effect, and
        // a story starts closed. Under a filter, a node whose match is only below it opens by itself.
        private bool IsExpanded(Node node, bool openForFilter)
        {
            if (this.filter.Length > 0 && this.filterExpand.TryGetValue(node.Key, out var filtered))
            {
                return filtered;
            }

            if (this.storyService.SessionExpandState.TryGetValue(node.Key, out var expanded))
            {
                return expanded || openForFilter;
            }

            if (openForFilter)
            {
                return true;
            }

            // 0.6.0: quests show by default, My Story's excepted.
            if (node.Kind == StoryTreeRowKind.QuestGroup)
            {
                return !node.Story.IsBranching;
            }

            // 0.3.2: an expansion the account doesn't own starts collapsed.
            return node.Kind == StoryTreeRowKind.Season
                && !node.Season.NotOwned
                && this.context.Selection?.StoryId is int current
                && node.Children.Any(c => c.Story.Id == current);
        }

        private void Row_Toggled(StoryTreeRow row)
        {
            var open = !row.Expanded;

            if (this.filter.Length > 0)
            {
                this.filterExpand[row.Key] = open;
            }
            else
            {
                this.storyService.SessionExpandState[row.Key] = open;
            }

            if (open)
            {
                this.expandClicks++;
            }
            else
            {
                this.collapseClicks++;
            }

            var what = (open ? "expand " : "collapse ") + row.Key;
            var anchor = this.CaptureScroll(row);
            this.LogBefore(what, anchor);
            this.ApplyVisibility();
            this.RestoreScroll(what, anchor);
        }

        private void Row_PinClicked(StoryTreeRow row)
        {
            if (row.Story is null)
            {
                return;
            }

            var pinnedHere = this.context.Selection?.Source == StorySelectionSource.Pinned && this.context.Selection.StoryId == row.Story.Id;
            this.storyService.PinStory(pinnedHere ? (int?)null : row.Story.Id);
        }

        // 0.4.0: opens the same story's achievement row in the Inspector, as the Target List's rows do.
        private void Row_AchievementClicked(StoryTreeRow row)
        {
            if (this.achievementService.AchievementsById.TryGetValue(row.AchievementId, out var achievement))
            {
                this.inspectorWindowManager.ShowAchievement(achievement);
            }
        }

        // 0.5.0: only asks the tracker; the eye changes when the tracker's event comes back.
        private void Row_EyeClicked(StoryTreeRow row)
        {
            if (this.achievementTrackerService.IsBeingTracked(row.AchievementId))
            {
                this.achievementTrackerService.RemoveAchievement(row.AchievementId);
            }
            else if (!this.achievementTrackerService.TrackAchievement(row.AchievementId))
            {
                ScreenNotification.ShowNotification("You can have a maximum of 15 achievements tracked concurrently.\n Untrack one to add a new one.");
            }
        }

        private void Row_TrackUnfinishedClicked(StoryTreeRow row)
        {
            if (this.achievementService.ApiStatus != AchievementApiStatus.Ok)
            {
                ScreenNotification.ShowNotification("Achievement progress hasn't loaded yet, so nothing was tracked");
                return;
            }

            var owner = this.AllNodes().FirstOrDefault(n => n.Row == row);
            if (owner is null || owner.TrackPending)
            {
                return;
            }

            // Story order goes by the API's text: fetched first where it's missing, as the order without it
            // isn't the one the list will show.
            var missing = this.sortOrder.Value == StorySortOrder.StoryOrder && !owner.TrackAsShown
                ? this.WithDescendants(owner.AchievementIds).Where(id => !this.bitAlignmentService.TryGetCachedAchievement(id, out _)).ToList()
                : new List<int>();
            if (missing.Count == 0)
            {
                this.TrackList(owner);
                return;
            }

            owner.TrackPending = true;
            _ = Task.Run(async () =>
            {
                var fetched = 0;
                try
                {
                    fetched = (await this.bitAlignmentService.GetAchievementsAsync(missing)).Count;
                }
                catch (Exception ex)
                {
                    Logger.GetLogger<StoryView>().Warn(ex, "Story tab: couldn't fetch achievements before tracking.");
                }

                GameService.Overlay.QueueMainThreadUpdate(gameTime =>
                {
                    owner.TrackPending = false;

                    // The tab was closed or the tree rebuilt while the fetch ran.
                    if (this.listPanel?.Parent is null || !this.AllNodes().Contains(owner))
                    {
                        return;
                    }

                    if (fetched == 0)
                    {
                        // Not held back for good: some of it may never come.
                        owner.TrackAsShown = true;
                        ScreenNotification.ShowNotification("Couldn't load the story order, so nothing was tracked.\nClick again to track in the order shown.");
                        return;
                    }

                    this.TrackList(owner);
                });
            });
        }

        private void TrackList(Node owner)
        {
            // A folded list can be out of date: lay it out first, so what's tracked is what opening it shows.
            if (this.Arrange(owner))
            {
                var anchor = this.CaptureScroll(owner.Row);
                this.Renumber();
                this.ApplyVisibility();
                this.listPanel.SortChildren<StoryTreeRow>((a, b) => a.Order.CompareTo(b.Order));
                this.RestoreScroll("track unfinished", anchor);
            }

            // A parent stands for its children, taken in the order of the rows, so the cap keeps the top ones.
            var laidOut = LaidOutChildren(owner);
            var ids = StoryNesting.TrackIds(
                owner.ShownIds,
                id => laidOut.TryGetValue(id, out var children) ? children : this.objectiveHintService.ChildIdsOf(id),
                this.achievementService.HasFinishedAchievement);

            var result = StoryTracking.TrackUnfinished(
                ids,
                id => this.achievementService.AchievementsById.ContainsKey(id) && !this.achievementService.HasFinishedAchievement(id),
                this.achievementTrackerService);

            Logger.GetLogger<StoryView>().Info($"Story tab: track unfinished for {owner.Key}: {result.Tracked} tracked, {result.LeftOut} left out by the cap.");
            ScreenNotification.ShowNotification(StoryTracking.Describe(result));
        }

        private void SetAll(bool open)
        {
            // 0.4.0: related achievement groups are left out: expand all would make close to 2,000 rows.
            // 0.5.0: so are My Story's quest groups, which stay hidden until opened one by one.
            // 0.6.0: and "Done" groups. Collapse all puts quest groups back to their default, so a story
            // opened afterwards still shows its quests.
            var nodes = this.AllNodes().Where(n => (!open || n.Kind != StoryTreeRowKind.Quest) && n.Kind != StoryTreeRowKind.Achievement && n.Kind != StoryTreeRowKind.AchievementGroup && n.Children.Count > 0).ToList();
            if (open)
            {
                nodes.RemoveAll(n => n.Kind == StoryTreeRowKind.DoneGroup || (n.Kind == StoryTreeRowKind.QuestGroup && n.Story.IsBranching));
            }
            foreach (var node in nodes)
            {
                if (!open && node.Kind == StoryTreeRowKind.QuestGroup)
                {
                    this.storyService.SessionExpandState.Remove(node.Key);
                }
                else
                {
                    this.storyService.SessionExpandState[node.Key] = open;
                }
            }

            this.filterExpand.Clear();
            Logger.GetLogger<StoryView>().Info($"Story tab: {(open ? "expand" : "collapse")} all ({nodes.Count} seasons and stories).");
            var what = open ? "expand all" : "collapse all";
            var anchor = this.CaptureScroll(null);
            this.LogBefore(what, anchor);
            this.ApplyVisibility();
            this.RestoreScroll(what, anchor);
        }

        private void FilterBox_TextChanged(object sender, EventArgs e)
        {
            var text = (this.filterBox.Text ?? string.Empty).Trim();
            if (text == this.filter)
            {
                return;
            }

            this.filter = text;
            this.filterExpand.Clear();
            var anchor = this.CaptureScroll(null);
            this.LogBefore("filter", anchor);
            this.ApplyVisibility();
            this.RestoreScroll("filter", anchor);
        }

        private bool Matches(string name) => name != null && name.IndexOf(this.filter, StringComparison.OrdinalIgnoreCase) >= 0;

        private static string Tooltip(Node node)
        {
            switch (node.Kind)
            {
                case StoryTreeRowKind.Season:
                    return node.Season.NotOwned
                        ? "Click to expand or collapse.\nYour account doesn't own this expansion (from the API's account access list), so the auto guess skips it."
                        : "Click to expand or collapse.";
                case StoryTreeRowKind.Story:
                    var story = node.Story;
                    var lines = new StringBuilder();
                    lines.AppendLine(story.TotalQuests > 0 ? "Click to show its quests. Click \"I'm here\" (right) to pick this as the story you're on."
                        : node.Children.Count > 0 ? "Click to show its related achievements. Click \"I'm here\" (right) to pick this as the story you're on."
                        : "Click \"I'm here\" (right) to pick this as the story you're on.");
                    if (story.IsBranching)
                    {
                        lines.AppendLine(Wrap($"This story branches by race and choices: the API lists all {story.TotalQuests} quests across every branch, with nothing saying which ones a character gets, so Wisp shows no total."));
                    }

                    if (story.NotTakenCount > 0)
                    {
                        lines.AppendLine(Wrap($"{story.NotTakenCount} quests sit on branches this character didn't take (a done quest is on another branch of the same choice); they're folded under \"Other paths\"."));
                    }

                    lines.Append(Wrap("Counts are quests on record: the API can't tell finished from in progress."));
                    return lines.ToString();
                case StoryTreeRowKind.QuestGroup:
                    return "Click to expand or collapse.\n" + Wrap("This story's quests, with what this character has on record.");
                case StoryTreeRowKind.DoneGroup:
                    return "Click to expand or collapse.\n" + Wrap("Achievements your account has completed.");
                case StoryTreeRowKind.AchievementGroup:
                    return "Click to expand or collapse.\n" + Wrap("\"Track unfinished\" adds the ones you haven't completed to the Target List, in order, as far as there's room.") + "\n" + Wrap("Achievements tied to this story, matched by name to the GW2 API's achievement categories (the API has no direct link). "
                        + "Ticks come from your account's achievement progress.");
                case StoryTreeRowKind.Achievement when node.Children.Count > 0:
                    return "Click to show its achievements; \"Open\" shows it in the Inspector. Click the eye to track or untrack it.\n" + Wrap("A filled square is done, a half-filled one is in progress (from your account's achievement progress).");
                case StoryTreeRowKind.Achievement:
                    return "Click to open it in the Inspector. Click the eye to track or untrack it.\n" + Wrap("A filled square is done, a half-filled one is in progress (from your account's achievement progress).");
                case StoryTreeRowKind.PathGroup:
                    return "Click to expand or collapse.\n" + Wrap("Quests on branches this character didn't take: at a choice, a quest on another branch is on record and none on these.");
                default:
                    var quest = node.Quest;
                    var text = new StringBuilder();
                    text.AppendLine($"{quest.Name} (level {quest.Level}) - {(quest.Done ? "on record for this character" : quest.NotTaken ? "on a branch this character didn't take" : "not on record")}");
                    foreach (var goal in quest.Goals ?? Array.Empty<QuestGoalInfo>())
                    {
                        if (!string.IsNullOrWhiteSpace(goal.Active))
                        {
                            text.AppendLine(Wrap("To do: " + goal.Active.Trim()));
                        }

                        if (!string.IsNullOrWhiteSpace(goal.Complete))
                        {
                            text.AppendLine(Wrap("Done: " + goal.Complete.Trim()));
                        }
                    }

                    if (node.Children.Count > 0)
                    {
                        text.AppendLine(Wrap("Click to show the achievements that mention this quest (matched by name, so it can miss some). \"Track these\" adds the unfinished ones to the Target List."));
                    }

                    return text.ToString().TrimEnd();
            }
        }

        // Blish's basic tooltip doesn't wrap, and goal text runs to a paragraph.
        private static string Wrap(string text, int maxChars = 80)
        {
            var result = new StringBuilder();
            var line = 0;
            foreach (var word in text.Split(new[] { ' ', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (line > 0 && line + 1 + word.Length > maxChars)
                {
                    result.Append('\n');
                    line = 0;
                }
                else if (line > 0)
                {
                    result.Append(' ');
                    line++;
                }

                result.Append(word);
                line += word.Length;
            }

            return result.ToString();
        }

        private sealed class FilterHits
        {
            public HashSet<Node> Shown { get; } = new HashSet<Node>();

            public HashSet<Node> Open { get; } = new HashSet<Node>();
        }

        private sealed class ScrollAnchor
        {
            public int Offset { get; set; }

            public string Key { get; set; }

            public int Delta { get; set; }
        }

        private sealed class Node
        {
            public StoryTreeRowKind Kind { get; set; }

            public string Key { get; set; }

            public int Order { get; set; }

            public SeasonProgress Season { get; set; }

            public StoryProgress Story { get; set; }

            public QuestProgress Quest { get; set; }

            public int AchievementId { get; set; }

            public IReadOnlyList<int> AchievementIds { get; set; }

            // 0.6.0: on an achievements group or a quest, the top-level ids as laid out; on a "Done" node,
            // the ids in it. 0.7.1: and the owner's rows by key, its scope and what it last laid out.
            public Dictionary<string, Node> Cache { get; } = new Dictionary<string, Node>(StringComparer.Ordinal);

            public string Scope { get; set; }

            public string Signature { get; set; }

            // 0.7.1: for story order, achievement id -> earliest quest, and how many texts it came from.
            public Dictionary<int, int> QuestIndex { get; set; }

            public int QuestIndexFrom { get; set; }

            // 0.7.1: on a list, "Track unfinished" waiting on a fetch, and one that came back empty.
            public bool TrackPending { get; set; }

            public bool TrackAsShown { get; set; }

            public IReadOnlyList<int> ShownIds { get; set; }

            // 0.6.0: on a story node, whether its quests have their achievements yet. FetchRequested is
            // also set on an achievements list while (or once) story order has fetched for it.
            public bool QuestsMatched { get; set; }

            public bool FetchRequested { get; set; }

            public Node Parent { get; set; }

            public List<Node> Children { get; } = new List<Node>();

            public StoryTreeRow Row { get; set; }
        }
    }
}
