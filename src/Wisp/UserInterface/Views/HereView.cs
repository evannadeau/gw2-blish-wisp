using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Blish_HUD.Settings;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Services;
using Wisp.UserInterface.Controls;
using UiStyle = Wisp.UserInterface.UiStyle;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.UserInterface.Views
{
    public class HereView : View, IHereCardActions
    {
        private static readonly Logger Logger = Logger.GetLogger<HereView>();

        // Width the header row reserves at its right edge for "Target these" and "Show hidden".
        private const int HeaderControlsWidth = 360;

        // Phase 34: how many roaming achievements the "While you're here" line names before it
        // falls back to "(+N more)"; the full list is in its tooltip.
        private const int OpportunisticNamesShown = 5;

        // A full-width line: a category name, the "Also on this map" line, the "Anywhere:" header.
        private const int SectionLabelHeight = 24;

        // "Show hidden" is a management surface, not a bounded suggestion list, so the product rule's
        // small cap doesn't apply -- but something has to stop a pathological set from building
        // thousands of cards.
        private const int HiddenListCap = 60;

        private readonly IHereService hereService;
        private readonly ICurrentMapService currentMapService;
        private readonly IAchievementCardFactory achievementCardFactory;
        private readonly IObjectiveHintService objectiveHintService;
        private readonly IHereExclusionService hereExclusionService;
        private readonly IAchievementTrackerService achievementTrackerService;
        private readonly SettingEntry<int> hereCap;

        // 1.1.0: the filter's row is between the heading and the cards, on Here only.
        private readonly AchievementBadges badges;
        private readonly BadgeFilterChoice filterChoice;
        private BadgeFilterDropdown filterDropdown;

        private readonly CancellationTokenSource cts = new CancellationTokenSource();
        private int requestSequence;

        private Label headerLabel;
        private CardGrid flowPanel;

        // Phase 31: un-hide lives in Here rather than in settings -- a Blish settings panel can't show a
        // list. Load-test 2026-09-11 made it a *mode* rather than a block appended under everything
        // else: buried at the bottom of a scrolling list it was effectively unreachable, and being
        // map-scoped it could never reach something hidden from the Anywhere block at all.
        private Checkbox showHiddenCheckbox;
        private bool showHidden;

        // Phase 32: the last rendered ranked list, kept so the "Track these (N)" label can be
        // recomputed on a track/untrack without re-running the candidates lookup.
        private IReadOnlyList<HereCandidate> lastCandidates = System.Array.Empty<HereCandidate>();
        private StandardButton trackTheseButton;
        // Shown in the header for exactly one refresh after a "Track these" click.
        private string pendingTrackFeedback;

        // 0.8.9: the same view serves two tabs. Here is this map alone; Closest to done is the old
        // "Anywhere" block (the account-wide list, locked ones last) as a tab of its own.
        private readonly bool closestToDone;

        public HereView(IHereService hereService, ICurrentMapService currentMapService, IAchievementCardFactory achievementCardFactory, IHereExclusionService hereExclusionService, IAchievementTrackerService achievementTrackerService, SettingEntry<int> hereCap, IObjectiveHintService objectiveHintService, AchievementBadges badges, BadgeFilterChoice filterChoice, bool closestToDone = false)
        {
            this.badges = badges;
            this.filterChoice = filterChoice;
            this.closestToDone = closestToDone;
            this.hereService = hereService;
            this.currentMapService = currentMapService;
            this.achievementCardFactory = achievementCardFactory;
            this.hereExclusionService = hereExclusionService;
            this.achievementTrackerService = achievementTrackerService;
            this.hereCap = hereCap;
            this.objectiveHintService = objectiveHintService;
        }

        #region IHereCardActions

        bool IHereCardActions.IsHidden(int achievementId) => this.hereExclusionService.IsExcluded(achievementId, System.DateTime.UtcNow);

        void IHereCardActions.SnoozeUntilReset(int achievementId) => this.hereExclusionService.Snooze(achievementId);

        void IHereCardActions.HideIndefinitely(int achievementId) => this.hereExclusionService.Hide(achievementId);

        void IHereCardActions.Unhide(int achievementId) => this.hereExclusionService.Unhide(achievementId);

        string IHereCardActions.DescribeExclusion(int achievementId)
            => this.hereExclusionService.IsSnoozed(achievementId, System.DateTime.UtcNow)
                ? "Hidden until the daily reset (00:00 UTC)."
                : "Hidden until you un-hide it.";

        #endregion

        protected override void Build(Container buildPanel)
        {
            // 0.12.19: the status line sits in the shared heading box. RightReserve leaves room for the Phase 32 button and
            // the Phase 31 toggle over the band's right end.
            var heading = new HeadingBar(buildPanel) { RightReserve = HeaderControlsWidth };
            this.headerLabel = heading.Title;
            this.headerLabel.Text = this.closestToDone ? "Loading your closest-to-done achievements..." : $"Loading achievements for {this.currentMapService.MapName ?? "the current map"}...";
            this.headerLabel.WrapText = true;

            if (!this.closestToDone)
            {
                this.filterDropdown = new BadgeFilterDropdown(this.filterChoice, BadgeFilterPlace.Here)
                {
                    Parent = buildPanel,
                    Location = new Point(0, HeadingBarLayout.BodyTop),
                };

                this.filterDropdown.ValueChanged += (s, e) => this.StartLoadCandidates();
            }

            this.flowPanel = new CardGrid()
            {
                ShowBorder = true,
                Parent = buildPanel,
                Location = new Point(0, HeadingBarLayout.BodyTop + (this.closestToDone ? 0 : BadgeFilterDropdown.BoxHeight)),
                // Phase 42: Fill instead of a fixed pixel Size, so the grid tracks the window's
                // ContentRegion when the user drags the Wisp window's corner (CanResize, Phase 42).
                WidthSizingMode = SizingMode.Fill,
                HeightSizingMode = SizingMode.Fill,
                CanScroll = true,
            };

            this.trackTheseButton = new StandardButton()
            {
                Parent = buildPanel,
                Text = "Target these",
                Width = 130,
                Height = 26,
                Location = new Point(buildPanel.ContentRegion.Width - 134, HeadingBarLayout.CenteredY(26)),
                Visible = false,
            };

            this.trackTheseButton.Click += this.TrackTheseButton_Click;

            this.showHiddenCheckbox = new Checkbox()
            {
                Parent = buildPanel,
                Text = "Show hidden",
                Width = 130,
                Height = 20,
                Location = new Point(buildPanel.ContentRegion.Width - 360, HeadingBarLayout.CenteredY(20)),
                Visible = false,
            };

            this.showHiddenCheckbox.CheckedChanged += this.ShowHiddenCheckbox_CheckedChanged;

            this.achievementTrackerService.AchievementTracked += this.AchievementTracker_Changed;
            this.achievementTrackerService.AchievementUntracked += this.AchievementTracker_Changed;

            if (!this.closestToDone)
            {
                this.currentMapService.Changed += this.CurrentMapService_Changed;
            }

            this.hereExclusionService.Changed += this.HereExclusionService_Changed;
            // Phase 56 (review item 11): a poll, a manual tick, the API categories arriving, an
            // alignment landing or the pack index finishing all change the answer; the view used to
            // keep its stale cards until the next map change.
            this.hereService.CandidatesInvalidated += this.HereService_CandidatesInvalidated;
            // Safe from the Phase 11 leak because a View is unloaded (and this unsubscribed) when the
            // tab or window goes away -- unlike a service, which outlives nothing and would be pinned.
            this.hereCap.SettingChanged += this.HereCap_SettingChanged;
            this.badges.Changed += this.Badges_Changed;

            // Blish runs Build on a pool thread, and the cards are only ever touched on the main thread: 0.12.10 drew a ready closest-to-done
            // list right here, where a refresh could cross it (0.27.0). A list that's ready still shows within a frame or two.
            this.StartLoadCandidates();
        }

        protected override void Unload()
        {
            if (!this.closestToDone)
            {
                this.currentMapService.Changed -= this.CurrentMapService_Changed;
            }

            this.hereExclusionService.Changed -= this.HereExclusionService_Changed;
            this.hereService.CandidatesInvalidated -= this.HereService_CandidatesInvalidated;
            this.hereCap.SettingChanged -= this.HereCap_SettingChanged;
            this.badges.Changed -= this.Badges_Changed;
            this.achievementTrackerService.AchievementTracked -= this.AchievementTracker_Changed;
            this.achievementTrackerService.AchievementUntracked -= this.AchievementTracker_Changed;

            if (this.trackTheseButton != null)
            {
                this.trackTheseButton.Click -= this.TrackTheseButton_Click;
            }

            if (this.showHiddenCheckbox != null)
            {
                this.showHiddenCheckbox.CheckedChanged -= this.ShowHiddenCheckbox_CheckedChanged;
            }

            this.cts.Cancel();
            this.cts.Dispose();

            // Blish only takes the cards off the window, and each listens to the tracker until it's disposed.
            this.flowPanel?.ClearItems();

            base.Unload();
        }

        private BadgeFilter Filter => this.closestToDone ? BadgeFilter.Everything : this.filterChoice.Of(BadgeFilterPlace.Here);

        private void Badges_Changed()
        {
            if (this.Filter != BadgeFilter.Everything)
            {
                this.StartLoadCandidates();
            }
        }

        private void ShowHiddenCheckbox_CheckedChanged(object sender, CheckChangedEvent e)
        {
            this.showHidden = e.Checked;

            // What's hidden has to be found again, whatever it gives.
            if (this.filterDropdown != null)
            {
                this.filterDropdown.Visible = !this.showHidden;
            }

            this.StartLoadCandidates();
        }

        // A hide/snooze/unhide already invalidated HereService's cache, so this is the cheap re-render
        // that makes the card disappear (or come back) immediately.
        private void HereExclusionService_Changed() => this.StartLoadCandidates();

        private void HereCap_SettingChanged(object sender, ValueChangedEventArgs<int> e) => this.StartLoadCandidates();

        // Phase 32: relabel only -- the cards themselves don't need rebuilding for someone else's
        // track/untrack, and a rebuild here would fight the one TrackTheseButton_Click already queues.
        private void AchievementTracker_Changed(int achievementId) => this.UpdateTrackTheseButton();

        // How many of the current candidates a "Track these" click would actually add: everything not
        // already tracked.
        private int CountTrackable()
            => this.lastCandidates.Count(c => !this.achievementTrackerService.IsBeingTracked(c.Achievement.Id));

        private void UpdateTrackTheseButton()
        {
            if (this.trackTheseButton is null)
            {
                return;
            }

            if (this.lastCandidates.Count == 0)
            {
                this.trackTheseButton.Visible = false;
                return;
            }

            var trackable = this.CountTrackable();

            this.trackTheseButton.Visible = true;
            this.trackTheseButton.Enabled = trackable > 0 && this.hereService.ProgressIsOwn;
            this.trackTheseButton.Text = $"Target these ({trackable})";
            this.trackTheseButton.BasicTooltipText = !this.hereService.ProgressIsOwn
                ? "This list is from your last session. You can target all of it once your real progress is in."
                : "Track everything listed here that isn't tracked yet. Nothing is ever untracked.";
        }

        // Counts every hidden and snoozed achievement account-wide, not just this map's -- otherwise
        // something hidden from the Anywhere block has no toggle to bring it back.
        private void UpdateShowHiddenCheckbox()
        {
            if (this.showHiddenCheckbox is null)
            {
                return;
            }

            var total = this.hereExclusionService.TotalExcludedCount;

            this.showHiddenCheckbox.Visible = total > 0 || this.showHidden;
            this.showHiddenCheckbox.Text = $"Show hidden ({total})";

            if (total == 0 && this.showHiddenCheckbox.Checked)
            {
                this.showHiddenCheckbox.Checked = false;
            }
        }

        // Tracks them top-down, never untracking anything -- cross-map tracking set up on
        // purpose survives. Hidden and snoozed achievements are already out of Candidates (Phase 31).
        private void TrackTheseButton_Click(object sender, Blish_HUD.Input.MouseEventArgs e)
        {
            // As "Track unfinished" on the Story tab: from saved progress it could track what was finished since.
            if (!this.hereService.ProgressIsOwn)
            {
                ScreenNotification.ShowNotification("Achievement progress hasn't loaded yet, so nothing was tracked");
                return;
            }

            var tracked = 0;

            foreach (var candidate in this.lastCandidates)
            {
                if (this.achievementTrackerService.IsBeingTracked(candidate.Achievement.Id))
                {
                    continue;
                }

                this.achievementTrackerService.TrackAchievement(candidate.Achievement.Id);
                tracked++;
            }

            this.pendingTrackFeedback = $"Tracked {tracked}";

            // The card's track icon is set once at build from IsBeingTracked and AchievementCard only
            // listens for AchievementUntracked -- so a rebuild is what refreshes the icons. It's cheap:
            // HereService returns the same cached result.
            this.StartLoadCandidates();
        }

        private void CurrentMapService_Changed() => this.StartLoadCandidates();

        private void HereService_CandidatesInvalidated() => this.StartLoadCandidates();

        private void StartLoadCandidates()
        {
            // Closed: Unload has disposed of cts, and its token can't be asked for any more.
            if (this.cts.IsCancellationRequested)
            {
                return;
            }

            var requestId = Interlocked.Increment(ref this.requestSequence);
            var token = this.cts.Token;
            _ = Task.Run(() => this.LoadCandidatesAsync(requestId, token), token);
        }

        private async Task LoadCandidatesAsync(int requestId, CancellationToken cancellationToken)
        {
            var mapIdAtRequest = this.currentMapService.MapId;
            var filter = this.Filter;
            IReadOnlyList<HereCandidate> hidden;
            HereResult result;
            IReadOnlyList<HereCandidate> anywhere;

            try
            {
                // Only fetch what this pass will actually render: the hidden mode replaces the live list
                // outright, and a collapsed Anywhere block doesn't need its (account-wide) lookup at all.
                hidden = this.showHidden
                    ? await this.hereService.GetHiddenAsync(HiddenListCap)
                    : System.Array.Empty<HereCandidate>();

                result = this.showHidden || this.closestToDone ? null : await this.hereService.GetCandidatesAsync(this.hereCap.Value);

                if (result != null && filter != BadgeFilter.Everything)
                {
                    this.badges.LookUp(result.AllIds());
                    result = result.Only(id => this.badges.Of(id).Matches(filter), this.hereCap.Value);
                }

                anywhere = this.showHidden || !this.closestToDone
                    ? System.Array.Empty<HereCandidate>()
                    : await this.hereService.GetNearlyDoneAnywhereAsync(this.hereCap.Value);
            }
            catch (System.OperationCanceledException)
            {
                return;
            }
            catch (System.Exception ex)
            {
                // Phase 56 (review item 17): this ran on a bare Task.Run, so a throw was an unobserved
                // task exception -- nothing logged, and the header sat on "Loading..." until the next map
                // change. Say so instead.
                Logger.Warn(ex, "Here: the candidates lookup failed.");

                GameService.Overlay.QueueMainThreadUpdate(gameTime =>
                {
                    if (!this.IsStale(requestId, mapIdAtRequest, cancellationToken))
                    {
                        this.headerLabel.BasicTooltipText = null;
                        this.headerLabel.Text = $"{this.currentMapService.MapName ?? "This map"}: couldn't load achievements, try again shortly.";
                    }
                });

                return;
            }

            // The view was unloaded, a newer request superseded this one, or the map changed again while
            // the lookup was in flight -- a fresher request will render instead.
            if (this.IsStale(requestId, mapIdAtRequest, cancellationToken))
            {
                return;
            }

            // Phase 56 (review item 1): everything from here down touches controls, and this method runs
            // on a thread-pool thread (StartLoadCandidates is a Task.Run and Blish has no
            // SynchronizationContext, so the awaits above resume on the pool). Hop to the main thread and
            // re-check staleness there, since another request can land in between.
            GameService.Overlay.QueueMainThreadUpdate(gameTime =>
            {
                if (this.IsStale(requestId, mapIdAtRequest, cancellationToken))
                {
                    return;
                }

                this.UpdateShowHiddenCheckbox();

                this.flowPanel.ClearItems();

                if (this.showHidden)
                {
                    this.RenderHiddenMode(hidden);
                    return;
                }

                if (this.closestToDone)
                {
                    this.RenderClosestToDone(anywhere);
                    return;
                }

                this.RenderLiveList(result, filter);
            });
        }

        private bool IsStale(int requestId, int mapIdAtRequest, CancellationToken cancellationToken)
            => cancellationToken.IsCancellationRequested
                || requestId != this.requestSequence
                || (!this.closestToDone && this.currentMapService.MapId != mapIdAtRequest);

        // The whole panel, not a block under the live list: hidden things are reachable at the top with
        // no scrolling, and the set is account-wide so an Anywhere-hidden achievement can be recovered.
        private void RenderHiddenMode(IReadOnlyList<HereCandidate> hidden)
        {
            this.lastCandidates = System.Array.Empty<HereCandidate>();
            this.UpdateTrackTheseButton();

            this.headerLabel.BasicTooltipText = null;
            this.headerLabel.Text = hidden.Count == 0
                ? "Nothing hidden."
                : $"Hidden: {hidden.Count} achievement(s), anywhere. Unhide from a card's + menu.";

            foreach (var candidate in hidden)
            {
                _ = this.CreateCard(candidate);
            }
        }

        private void RenderLiveList(HereResult result, BadgeFilter filter)
        {
            var mapName = this.currentMapService.MapName ?? "This map";
            this.headerLabel.BasicTooltipText = null;

            if (result.Reason == HereResultReason.NoCategoryForMap)
            {
                // 0.12.18: with no path packs installed, say so and point at installing some (HereStatusText).
                var noCategoryText = HereStatusText.NoCategory(mapName, result.IndexReady, result.PacksInstalled);
                this.headerLabel.Text = StringUtils.TrimNameToWidth(noCategoryText, this.headerLabel.Width - 4, UiStyle.HeaderFont);
                this.headerLabel.BasicTooltipText = result.IndexReady && !result.PacksInstalled ? HereStatusText.NoPacksTooltip : null;
            }
            else if (result.Reason == HereResultReason.NoPermission || result.Reason == HereResultReason.ApiUnreachable)
            {
                // One line: trimmed to fit if it must, the whole text in the tooltip.
                var statusText = AchievementApiStatusText.For(result.Reason == HereResultReason.NoPermission ? AchievementApiStatus.NoPermission : AchievementApiStatus.ApiUnreachable);
                this.headerLabel.Text = StringUtils.TrimNameToWidth(statusText, this.headerLabel.Width - 4, UiStyle.HeaderFont);
                this.headerLabel.BasicTooltipText = statusText;
            }
            else if (result.Reason == HereResultReason.NotLoaded)
            {
                this.headerLabel.Text = $"{mapName}: still loading achievement data, try again shortly.";
            }
            else if (result.Candidates.Count == 0 && filter != BadgeFilter.Everything && !result.Partial)
            {
                this.headerLabel.Text = HereStatusText.NoMatch(mapName, filter, result.FilteredByGuidance, result.Opportunistic.Count, result.Locked.Count);
            }
            else if (result.Candidates.Count == 0)
            {
                // Phase 27: an empty list because of the guidance threshold is a different fact from an
                // empty map, and the product rule says say which rather than showing nothing.
                if (result.FilteredByGuidance > 0)
                {
                    this.headerLabel.Text = $"{mapName}: {result.FilteredByGuidance} achievement(s) here, none guided well enough for your filter.";
                }
                else
                {
                    this.headerLabel.Text = result.Partial
                        ? $"{mapName}: some achievements couldn't be fetched, try again shortly."
                        : $"{mapName}: nothing nearly complete here right now.";
                }
            }
            else if (!result.CategorySupported)
            {
                this.headerLabel.Text = result.Partial
                    ? $"{mapName}: {result.Candidates.Count} guided achievement(s) here (some couldn't be fetched, try again shortly)."
                    : $"{mapName}: {result.Candidates.Count} guided achievement(s) here.";
            }
            else
            {
                this.headerLabel.Text = result.Partial
                    ? $"{mapName}: {result.Candidates.Count} achievement(s) close to done (some couldn't be fetched, try again shortly)."
                    : $"{mapName}: {result.Candidates.Count} achievement(s) close to done.";
            }

            // 0.8.8: locked ones are listed below but are not "close to done" and not in the count above.
            if (result.Reason == HereResultReason.Ok && result.Locked.Count > 0)
            {
                this.headerLabel.Text += $" · {result.Locked.Count} locked";
            }

            // Phase 31: say what was withheld rather than just showing less. Per-map, unlike the
            // "Show hidden (N)" toggle, which counts everything hidden anywhere.
            if (result.HiddenCount > 0)
            {
                this.headerLabel.Text += $" · {result.HiddenCount} hidden here";
            }

            this.SayProgressProblem();

            // Phase 32: one refresh's worth of feedback for the last "Track these" click. No toast --
            // the Track window opening/growing is the real feedback.
            if (this.pendingTrackFeedback != null)
            {
                this.headerLabel.Text += $" · {this.pendingTrackFeedback}";
                this.pendingTrackFeedback = null;
            }

            this.lastCandidates = result.Reason == HereResultReason.Ok ? result.Candidates : System.Array.Empty<HereCandidate>();
            this.UpdateTrackTheseButton();

            // Phase 34, moved after the load-test: the roaming line reads as a note on this map, so it
            // belongs above the cards rather than as a footnote under them.
            if (result.Opportunistic.Count > 0)
            {
                this.RenderOpportunisticLine(result.Opportunistic);
            }

            // GroupBy yields groups in first-encounter order, and Candidates is already ranked best-first,
            // so each group's first entry is that category's best candidate -- grouping (rather than just
            // detecting a category change in the flat order) also collapses a category's candidates into
            // one contiguous run even if a better-ranked entry from another category sits between them.
            var categoryGroups = result.Candidates.GroupBy(c => c.Category.Id).ToList();
            var showCategoryHeaders = categoryGroups.Count > 1;

            // Phase 40: the card's rank numeral is the candidate's position in this ranked list --
            // computed here, not per-category, since GroupBy only reorders which achievements sit next to
            // each other, not how well-ranked each one is.
            var rankById = result.Candidates
                .Select((c, index) => (c.Achievement.Id, Rank: index + 1))
                .ToDictionary(x => x.Id, x => x.Rank);

            foreach (var group in categoryGroups)
            {
                if (showCategoryHeaders)
                {
                    _ = this.CreateSectionLabel(group.First().Category.Name);
                }

                foreach (var candidate in group)
                {
                    _ = this.CreateCard(candidate, rankById[candidate.Achievement.Id]);
                }
            }

            // 0.8.8: locked ones last, unranked, no category headers of their own.
            if (result.Reason == HereResultReason.Ok && result.Locked.Count > 0)
            {
                _ = this.CreateSectionLabel("Locked: can't start yet");

                foreach (var candidate in result.Locked)
                {
                    _ = this.CreateCard(candidate);
                }
            }
        }

        // Phase 34: one line, never a card. These complete while you do other things, so they get a
        // mention and nothing more -- the "show me where the enemies are" half is deliberately not
        // promised (11 % coordinate coverage, measured).
        private void RenderOpportunisticLine(IReadOnlyList<HereCandidate> opportunistic)
        {
            var named = opportunistic.Take(OpportunisticNamesShown).Select(c => c.Achievement.Name.Trim()).ToList();
            var text = $"Also on this map, no route known: {string.Join(", ", named)}";

            if (opportunistic.Count > named.Count)
            {
                text += $" (+{opportunistic.Count - named.Count} more)";
            }

            var label = this.CreateSectionLabel(StringUtils.TrimNameToWidth(text, this.flowPanel.ContentRegion.Width - 16));

            label.Font = UiStyle.BodyFont;
            UiStyle.ApplyShadow(label, UiStyle.TextSecondary);
            label.BasicTooltipText = "On this map, but nothing can place them: no checklist steps to tick off, and no marker-pack route or wiki location. You can still track them from the All achievements tab.\n\n"
                + string.Join("\n", opportunistic.Select(c =>
                {
                    var goTo = this.objectiveHintService.InstanceHint(c.Achievement.Id, this.currentMapService.MapId);
                    return $"{c.Achievement.Name.Trim()}{(c.Max == 1 && c.Current == 0 ? string.Empty : $"  {c.Current}/{c.Max}")}{(goTo is null ? string.Empty : $"  · {goTo}")}";
                }));

        }

        // Phase 38: CardGrid understands a section row, so this no longer has to be full-width purely
        // to force a row break -- the grid starts a new row for it and sizes it to the grid's width.
        private Label CreateSectionLabel(string text)
        {
            var label = new Label()
            {
                Text = text,
                Font = UiStyle.SectionFont,
                Height = SectionLabelHeight,
            };

            UiStyle.ApplyShadow(label, UiStyle.TextSecondary);

            this.flowPanel.Add(label, fullWidth: true);
            return label;
        }

        // 0.8.9: the account-wide list, closest to done first and locked ones last, wherever they are.
        private void RenderClosestToDone(IReadOnlyList<HereCandidate> anywhere)
        {
            var startable = anywhere.Where(c => c.LockReason == null).ToList();
            var locked = anywhere.Where(c => c.LockReason != null).ToList();

            this.headerLabel.BasicTooltipText = "Closest to done across your whole account, wherever they are.";
            this.headerLabel.Text = anywhere.Count == 0
                ? "Closest to done: nothing in progress right now."
                : $"Closest to done: {startable.Count} achievement(s), anywhere" + (locked.Count > 0 ? $" · {locked.Count} locked" : string.Empty);

            this.SayProgressProblem();

            this.lastCandidates = startable;
            this.UpdateTrackTheseButton();

            foreach (var candidate in startable)
            {
                _ = this.CreateCard(candidate);
            }

            if (locked.Count > 0)
            {
                _ = this.CreateSectionLabel("Locked: can't start yet");

                foreach (var candidate in locked)
                {
                    _ = this.CreateCard(candidate);
                }
            }
        }

        // 0.27.0: the cards come from saved progress and something is wrong with the key or the API. That goes before the count, which
        // moves to the tooltip.
        private void SayProgressProblem()
        {
            var problem = this.hereService.ProgressProblem;
            if (problem != null)
            {
                this.headerLabel.BasicTooltipText = problem + "\n" + this.headerLabel.Text;
                this.headerLabel.Text = StringUtils.TrimNameToWidth(problem, this.headerLabel.Width - 4, UiStyle.HeaderFont);
            }
        }

        private AchievementCard CreateCard(HereCandidate candidate, int? rank = null)
        {
            var card = this.achievementCardFactory.Create(candidate.Achievement, candidate.Category.Icon, candidate.Guidance, this, rank, candidate.LockReason);
            card.Size = this.flowPanel.CardSize;
            this.flowPanel.Add(card);
            return card;
        }
    }
}
