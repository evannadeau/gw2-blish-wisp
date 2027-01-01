using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Modules.Managers;
using Blish_HUD.Settings;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Services;
using Wisp.UserInterface.Controls;
using UiStyle = Wisp.UserInterface.UiStyle;
using MonoGame.Extended.BitmapFonts;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.UserInterface.Windows
{
    // Phase 43. UI-DESIGN.md §6: the compact window is now *the* window -- full mode's panels, the
    // compact/full toggle, "Collapse All" and "Close all Subpages" are gone. Every feature they carried
    // survives: wiki text/objectives/notes now live in the Inspector (Phase 45), reached by clicking a
    // row; the wiki/link buttons moved there too. What's left of the old button stack is the "⋯" menu.
    public class AchievementTrackWindow : WindowBase2
    {
        private int RowHeight => this.S(40);
        // Phase 35: 22 -> 28, to give the now-20px icons (was 16) room to re-centre at y=4.
        // 0.10.0: the NEAREST strip is gone; the menu glyph keeps its band, the list starts just under it.
        private const int MenuGlyphHeight = 22;
        // 0.12.13: the list starts just under the title bar (2 px), or under the guide heading while it shows.
        private int StripHeight => this.headingPanel != null && this.headingPanel.Visible ? this.HeadingHeight + 3 : 0;
        private int HeadingHeight => TextSize.Scale(24, this.textStep) + 2;
        // One-line rows (0.12.14): tall enough for the 16 px wisp icon with 4 px above and below.
        private int OneLineRowHeight => Math.Max(this.S(24), GuideIconSize + 8);
        // 0.12.14: every row has the same height in a layout: one line, or two.
        private bool SingleLineRows => this.rowLayoutSetting is null || this.rowLayoutSetting.Value == TargetListRowLayout.SingleLine;
        private int CurrentRowHeight => this.SingleLineRows ? this.OneLineRowHeight : this.RowHeight;
        // 0.10.0: the row's wisp icon (click to have the in-world wisp guide to this item), at the row's right
        // edge on the Next line; the Next label leaves room for it.
        private const int GuideIconSize = IconStyle.GuideIconSize;
        private const int GuideIconReserve = GuideIconSize + 4;
        private int SummaryRowHeight => this.S(18);
        private int SectionHeadingHeight => this.S(20);
        private const int RowGap = 4;
        private const int CompactMinRows = WindowFit.MinRows;
        // Phase 33c: the session line's tooltip lists what was completed; capped so a long session
        // doesn't produce a tooltip taller than the screen.
        private const int SessionSummaryTooltipLines = 15;
        private const int DefaultWindowWidth = 300;
        private const int DropEyeSize = IconStyle.ListEyeSize;
        private const int WaypointIconSize = IconStyle.TitleIconSize;
        // Refresh cadence of the Next lines and the nearest-waypoint icon: four times a second while the player
        // is moving (more than half a metre since the last refresh), every two seconds while standing still.
        private const double NearestRefreshMovingSeconds = 0.25;
        private const double NearestRefreshIdleSeconds = 2.0;
        private const float MovedMetres = 0.5f;
        // The Next label's left edge when a bearing arrow sits before it (4 + arrow + 4).
        private const int NextArrowIndent = 4 + BearingArrow.Side + 4;
        // Phase 35: the Here strip -- top 3 candidates for the current map, always on (Phase 36's
        // ShowHereStrip toggle was retired before it existed). One 24px header line plus up to three
        // 24px rows, above the session-summary line.
        private const int HereStripCap = 3;
        private int HereHeaderHeight => this.S(24);
        private int HereRowHeight => this.S(24);
        private const int HereDividerHeight = 1;
        private const int HereStripPadding = 4;
        // ArranPell, 2026-09-14, after the Phase 35 load-test: the "+" read as too tiny at 16px/SectionFont.
        private int HereAddButtonWidth => this.S(22);
        // Mirrors WindowBase2's own private STANDARD_TITLEBAR_HEIGHT -- ConstructWindow's 3-arg overload
        // adds this to the windowRegion height to get the resulting Size.Y, and since Size is now set
        // directly (see ApplyWindowFrame) rather than through ConstructWindow, it has to be added here too.
        private const int WindowTitleBarHeight = WindowTopLayout.TitleBarHeight;
        private static readonly Point ParkedChildLocation = new Point(0, -10000);

        private readonly ContentsManager contentsManager;
        private readonly IAchievementTrackerService achievementTrackerService;
        private readonly IAchievementService achievementService;
        private readonly IInspectorWindowManager inspectorWindowManager;
        private readonly IHuntService huntService;
        private readonly IRoutePartsService routeParts;
        private readonly IPersistenceService persistenceService;
        private readonly ISessionSummaryService sessionSummaryService;
        private readonly INearestObjectiveService nearestObjectiveService;
        private readonly IObjectiveHintService objectiveHintService;
        private readonly IWispGuideService guideService;
        private readonly IMarkerPackIndexService markerPackIndexService;
        private readonly ICurrentMapService currentMapService;
        private readonly IHereService hereService;
        private readonly IHereExclusionService hereExclusionService;
        private readonly SettingEntry<int> hereCap;
        private readonly CharacterSwitchService characterSwitchService;

        // 0.24.0: which rows are in the All characters section, and whether it's folded. A folded row is still there, not visible,
        // so the wisp, the guide heading and the waypoint keep counting it.
        private readonly TargetListSections sections = new TargetListSections();
        private readonly Action sectionsChangedHandler;
        private Panel sectionHeading;
        private Label sectionLabel;
        private int forAllOnThisMap;
        private readonly RefreshTimer refreshTimer = new RefreshTimer();

        // Every row's texts as cut to its width, so a refresh that changes nothing measures nothing.
        private readonly TextTrimmer trimmer = new TextTrimmer();

        // The menus say different things for a row that's for all; what each row's says now.
        private readonly Dictionary<int, (bool IsOn, bool ForAll)> menuStates = new Dictionary<int, (bool, bool)>();
        private readonly Logger logger;
        private readonly Action openOverview;
        private readonly Texture2D texture;
        // 0.12.8: the body is the main window's textured panel (like the Inspector's) or the flat black body, and the
        // height either stays as set or follows the content.
        private readonly Blish_HUD.Content.AsyncTexture2D panelBackground = Blish_HUD.Content.AsyncTexture2D.FromAssetId(WindowChrome.PanelAssetId);
        private SettingEntry<WindowBackgroundStyle> backgroundStyle;
        private SettingEntry<WindowHeightMode> heightMode;
        private readonly Dictionary<int, Panel> trackedAchievements = new Dictionary<int, Panel>();
        private readonly Dictionary<int, (Panel Row, Label NameLabel, Label ProgressLabel, Label NextLabel, ContextMenuStrip Menu, Image DropEye)> rowControlsById = new Dictionary<int, (Panel, Label, Label, Label, ContextMenuStrip, Image)>();
        private readonly List<(Panel Row, Label NameLabel, Label ProgressLabel, Label AddLabel, ContextMenuStrip Menu)> hereStripRows = new List<(Panel, Label, Label, Label, ContextMenuStrip)>();
        private readonly CancellationTokenSource hereStripCts = new CancellationTokenSource();
        private double nearestRefreshAccumulator;
        private Vector3 lastRefreshPosition;
        // The waypoint suggestion walks every waypoint on the map, so it keeps the idle cadence even
        // while the rest refreshes at four a second.
        private double waypointRefreshAccumulator = NearestRefreshIdleSeconds;
        private int waypointAchievementId;
        private int waypointMapId;
        // 0.12.10: the untrimmed text of every name label, so a resize or text size change trims again from the full
        // name (the trim used to happen once, against the width at build time, and never again).
        private readonly Dictionary<Label, string> fullNames = new Dictionary<Label, string>();
        // Re-fit when what was measured last pass differs from what is true now (the frame and content regions can lag a
        // layout pass behind a size change); settles by itself once nothing changes.
        private bool refitPending;
        private (int Content, int Height, int Region, int Width) lastFitSignature;
        private bool nextLinesStale;
        private readonly Dictionary<int, BearingArrow> rowArrows = new Dictionary<int, BearingArrow>();
        private readonly Dictionary<int, Image> guideIcons = new Dictionary<int, Image>();
        private readonly Action guideChangedHandler;
        private SettingEntry<bool> headingArrowSetting;
        private SettingEntry<bool> headingDistanceSetting;
        private SettingEntry<bool> showDistanceSetting;
        private SettingEntry<bool> listArrowSetting;
        private SettingEntry<TargetListRowLayout> rowLayoutSetting;
        private int distanceColumnWidth;
        private SettingEntry<bool> headingSetting;
        private SettingEntry<bool> guideToNearestSetting;
        private Panel headingPanel;
        private BearingArrow headingArrow;
        private Label headingLabel;
        private readonly Dictionary<Panel, RowInfo> rowInfos = new Dictionary<Panel, RowInfo>();
        private readonly Dictionary<int, Label> inlineLabels = new Dictionary<int, Label>();
        // The objective the wisp can lead to for each tracked achievement (unlocked, a spot, not replaced by a hint).
        private readonly Dictionary<int, RemainingObjective> guideTops = new Dictionary<int, RemainingObjective>();

        // What a tracked row shows under or beside its name (0.12.13); the layout pass places it from the real width.
        private sealed class RowInfo
        {
            public int Id;
            public bool Arrow;
            public string Distance;
            public string ObjectiveName;
            public string HintText;
            public string Tooltip;
        }
        private int hereStripRequestSequence;
        private int hereStripDividerY;
        private bool hereStripDividerVisible;

        private FlowPanel flowPanel;
        private Label noAchievementsLabel;
        private Label sessionSummaryLabel;
        // What that label says instead while the progress is last session's, else null.
        private string savedProgressText;
        private Image nearestWaypointIcon;
        private Image openWispIcon;
        private Label menuGlyph;
        private Image overlayGlyph;
        private SettingEntry<bool> overlayMode;
        private SettingEntry<int> overlayOpacity;
        private bool hiddenByCombat;
        private SettingEntry<bool> showHereInList;
        private Label hereStripHeaderLabel;
        // The status text the strip is showing (NoPermission/ApiUnreachable), else null.
        private string hereStripStatusText;
        private string hereStripStatusPrefix = string.Empty;
        private ContextMenuStrip windowMenu;

        // 0.13.0: set by the module after construction; the window menu's No Spoilers items read it on open and click.
        public IPathingHideService PathingHideService { get; set; }
        private Point windowSize;
        private EventHandler<Blish_HUD.Input.MouseEventArgs> currentNearestWaypointHandler;

        private volatile bool pendingRebuild;

        // Phase 56 (review item 4): SessionSummaryService.Changed is raised inside a Task.Run; the
        // label is a control, so the handler hops to the main thread and re-lays out (the line was
        // last positioned while invisible, so it would otherwise sit clipped until an unrelated relayout).
        private readonly Action sessionSummaryChangedHandler;

        public Point CompactSize => this.windowSize;

        // 0.12.4: the "Target List text size" setting. Fonts and the row/line measurements that go with them
        // follow it (S scales a 14 px-body measurement); a change rebuilds the rows at once.
        private SettingEntry<TextSizeStep> textSizeSetting;
        private TextSizeStep textStep = TextSize.TargetListDefault;

        private BitmapFont BodyFont => UiStyle.BodyFontFor(this.textStep);

        private BitmapFont HeadingFont => UiStyle.HeadingFontFor(this.textStep);

        private BitmapFont SectionFont => UiStyle.SectionFontFor(this.textStep);

        private BitmapFont NumeralFont => UiStyle.NumeralFontFor(this.textStep);

        private int S(int px) => TextSize.Scale(px, this.textStep);

        private void TextSize_SettingChanged(object sender, ValueChangedEventArgs<TextSizeStep> e) => this.ApplyTextSize();

        private void ApplyTextSize()
        {
            var step = TextSize.Normalize(this.textSizeSetting?.Value ?? TextSize.TargetListDefault);

            if (step == this.textStep)
            {
                return;
            }

            this.textStep = step;
            this.Invalidate(); // the title is drawn at a size from the step

            if (this.flowPanel is null)
            {
                return;
            }

            this.sessionSummaryLabel.Font = this.BodyFont;
            this.sessionSummaryLabel.Height = SummaryRowHeight;
            this.noAchievementsLabel.Font = this.BodyFont;
            this.sectionLabel.Font = this.BodyFont;
            this.hereStripHeaderLabel.Font = this.SectionFont;
            this.hereStripHeaderLabel.Height = HereHeaderHeight;
            this.RecreateEntries(this.TearDownAllEntries());
            this.RefreshHereStrip();
            this.RelayoutChildren();
        }

        public AchievementTrackWindow(
            ContentsManager contentsManager,
            IAchievementTrackerService achievementTrackerService,
            IAchievementService achievementService,
            IInspectorWindowManager inspectorWindowManager,
            IHuntService huntService,
            IRoutePartsService routeParts,
            IPersistenceService persistenceService,
            ISessionSummaryService sessionSummaryService,
            INearestObjectiveService nearestObjectiveService,
            IMarkerPackIndexService markerPackIndexService,
            ICurrentMapService currentMapService,
            IHereService hereService,
            IHereExclusionService hereExclusionService,
            IObjectiveHintService objectiveHintService,
            IWispGuideService guideService,
            SettingEntry<int> hereCap,
            CharacterSwitchService characterSwitchService,
            Logger logger,
            Action openOverview)
        {
            this.contentsManager = contentsManager;
            this.achievementTrackerService = achievementTrackerService;
            this.achievementService = achievementService;
            this.inspectorWindowManager = inspectorWindowManager;
            this.huntService = huntService;
            this.routeParts = routeParts;
            this.persistenceService = persistenceService;
            this.sessionSummaryService = sessionSummaryService;
            this.nearestObjectiveService = nearestObjectiveService;
            this.markerPackIndexService = markerPackIndexService;
            this.currentMapService = currentMapService;
            this.hereService = hereService;
            this.hereExclusionService = hereExclusionService;
            this.objectiveHintService = objectiveHintService;
            this.guideService = guideService;
            this.hereCap = hereCap;
            this.characterSwitchService = characterSwitchService;
            this.logger = logger;
            this.openOverview = openOverview;
            this.Id = "wisp_targets";
            // Phase 41: window_blank.png (transparent) replaces background.png -- the stretched draw is
            // now invisible, and WindowBodyPainter paints the real content in PaintBeforeChildren.
            // (the "Black" background: a transparent texture, the flat body is painted over it)
            this.texture = this.contentsManager.GetTexture("window_blank.png");
            this.achievementTrackerService.AchievementTracked += this.AchievementTrackerService_AchievementTracked;
            this.achievementTrackerService.AchievementUntracked += this.AchievementTrackerService_AchievementUntracked;
            this.sessionSummaryChangedHandler = () => GameService.Overlay.QueueMainThreadUpdate(gameTime =>
            {
                this.UpdateSessionSummaryLabel();
                this.RelayoutChildren();
            });
            this.sessionSummaryService.Changed += this.sessionSummaryChangedHandler;
            this.guideChangedHandler = () => GameService.Overlay.QueueMainThreadUpdate(gameTime => this.RefreshNearestObjectives());
            this.guideService.Changed += this.guideChangedHandler;
            this.achievementService.PlayerAchievementsLoaded += this.AchievementService_PlayerAchievementsLoaded;
            this.achievementService.TargetCountsLoaded += this.AchievementService_PlayerAchievementsLoaded;
            this.achievementService.ApiStatusChanged += this.sessionSummaryChangedHandler;
            this.achievementService.ApiAchievementsLoaded += this.AchievementService_ApiAchievementsLoaded;
            this.currentMapService.Changed += this.CurrentMapService_Changed;
            this.markerPackIndexService.Changed += this.MarkerPackIndexService_Changed;
            this.hereExclusionService.Changed += this.HereExclusionService_Changed;
            // Phase 56 (review item 11): everything that changes the strip's answer without a map change
            // or a hide/snooze -- a poll, a tick, the API categories, an alignment, the pack index.
            this.hereService.CandidatesInvalidated += this.RefreshHereStrip;

            // A switch, and an item that moves between the lists. Either can come from a background thread.
            this.sectionsChangedHandler = () => GameService.Overlay.QueueMainThreadUpdate(gameTime => this.RefreshSections());
            this.characterSwitchService.Changed += this.sectionsChangedHandler;
            this.characterSwitchService.ForAllChanged += this.sectionsChangedHandler;
            this.sections.Folded = this.persistenceService.Get().AllCharactersFolded;
            this.sections.Update(this.characterSwitchService.IsOn, this.characterSwitchService.ForAll);
            this.maxRows = WindowFit.ValidMaxRows(this.persistenceService.Get().TargetListMaxRows);

            this.BuildWindow();

            // Phase 56 (review item 2): the restored rows are built right here, on the main thread -- the
            // window is only ever constructed from OnModuleLoaded or a click now -- instead of on a
            // Task.Run that raced the draw loop and enumerated the live tracked list unguarded.
            foreach (var item in this.achievementTrackerService.ActiveAchievements.ToList())
            {
                this.AchievementTrackerService_AchievementTracked(item);
            }
        }

        // Solid = today's black body. Overlay = no title bar or border, only an optional see-through
        // backdrop (opacity 0-100, default 0 = fully transparent) so the rows float over the game.
        public void ConfigureLook(SettingEntry<bool> overlay, SettingEntry<int> opacity, SettingEntry<bool> showHere, SettingEntry<TextSizeStep> textSize = null, SettingEntry<WindowBackgroundStyle> background = null, SettingEntry<WindowHeightMode> height = null, SettingEntry<bool> showDistance = null, SettingEntry<bool> guideHeading = null, SettingEntry<bool> guideToNearest = null, SettingEntry<TargetListRowLayout> rowLayout = null, SettingEntry<bool> showArrowOnListItems = null, SettingEntry<bool> showArrowOnHeading = null, SettingEntry<bool> showDistanceOnHeading = null)
        {
            // Every setting the rows depend on is assigned before anything can rebuild them (the text size below rebuilds
            // the rows), so a saved "Two lines" is in force from the first row.
            this.headingArrowSetting = showArrowOnHeading;
            this.headingDistanceSetting = showDistanceOnHeading;
            this.showDistanceSetting = showDistance;
            this.listArrowSetting = showArrowOnListItems;
            this.rowLayoutSetting = rowLayout;
            this.headingSetting = guideHeading;
            this.guideToNearestSetting = guideToNearest;

            if (this.textSizeSetting != null)
            {
                this.textSizeSetting.SettingChanged -= this.TextSize_SettingChanged;
            }

            this.textSizeSetting = textSize;
            if (textSize != null)
            {
                textSize.SettingChanged += this.TextSize_SettingChanged;
                this.ApplyTextSize();
            }

            if (showArrowOnHeading != null)
            {
                showArrowOnHeading.SettingChanged += (s, e) => this.RefreshNearestObjectives();
            }

            if (showDistanceOnHeading != null)
            {
                showDistanceOnHeading.SettingChanged += (s, e) => this.RefreshNearestObjectives();
            }

            if (rowLayout != null)
            {
                rowLayout.SettingChanged += (s, e) =>
                {
                    this.RefreshNearestObjectives();
                    this.RelayoutChildren();
                };
            }

            if (showArrowOnListItems != null)
            {
                showArrowOnListItems.SettingChanged += (s, e) => { this.RefreshNearestObjectives(); this.RelayoutChildren(); };
            }

            if (showDistance != null)
            {
                showDistance.SettingChanged += (s, e) => this.RefreshNearestObjectives();
            }

            if (guideHeading != null)
            {
                guideHeading.SettingChanged += (s, e) => this.RefreshNearestObjectives();
            }

            if (guideToNearest != null)
            {
                guideToNearest.SettingChanged += (s, e) => this.RefreshNearestObjectives();
            }

            this.showHereInList = showHere;
            if (showHere != null)
            {
                showHere.SettingChanged += (s, e) => this.RefreshHereStrip();
            }

            this.overlayMode = overlay;
            this.overlayOpacity = opacity;

            if (overlay != null)
            {
                // The overlay has no body, but the frame the height is fitted around stays: re-fit when it flips.
                overlay.SettingChanged += (s, e) =>
                {
                    this.Invalidate();
                    this.RelayoutChildren();
                };
            }

            this.backgroundStyle = background;
            if (background != null)
            {
                background.SettingChanged += (s, e) => this.ApplyBackgroundStyle();
            }

            this.heightMode = height;
            if (height != null)
            {
                height.SettingChanged += (s, e) => this.ApplyHeightMode();
            }

            this.ApplyBackgroundStyle();
            this.RefreshHereStrip();
        }

        private bool DistanceOn => this.showDistanceSetting is null || this.showDistanceSetting.Value;

        private bool IsOverlay => this.overlayMode != null && this.overlayMode.Value;

        private bool UseTexture => this.backgroundStyle is null || this.backgroundStyle.Value == WindowBackgroundStyle.Textured;

        private bool IsFit => this.heightMode != null && this.heightMode.Value == WindowHeightMode.FitToContent;

        // Same regions either way, so the layout never moves; only what paints the body changes.
        private void ApplyBackgroundStyle()
        {
            this.WindowBackground = this.UseTexture ? this.panelBackground : (Blish_HUD.Content.AsyncTexture2D)this.texture;
            this.Invalidate();
        }

        private void ApplyHeightMode()
        {
            if (this.IsFit)
            {
                this.RelayoutChildren();
                return;
            }

            // Back to Fixed: the height the user had set (kept all along in the placement intent) comes back.
            var screen = GameService.Graphics.SpriteScreen.Size;

            if (!this.placementIntent.IsValid || !WindowPlacement.IsUsableScreen(screen.X, screen.Y))
            {
                return;
            }

            var height = Math.Min(Math.Max(WindowPlacement.FromFraction(this.placementIntent.H, screen.Y), MinWindowHeight), screen.Y);
            this.SetOwnHeight(height);
        }

        // The width a tracked row has: the list's own width less the margin. Not ContentRegion.Width, which lags a layout
        // pass behind a width change and left names trimmed against the old (usually narrower) width.
        private int TrackRowWidth() => Math.Max(this.flowPanel.Width - WindowTopLayout.TargetListRowScrollReserve, 60);

        // Lays one tracked row out from the real width (0.12.14). Single line: [arrow][name][distance] ... [count][eye][wisp];
        // the name gets everything left over and is trimmed from its full text, never the arrow, distance or icons. Two
        // lines: the name on line 1 at full width; line 2 is [arrow][objective · distance] ... [count][eye][wisp].
        private void LayoutTrackRow((Panel Row, Label NameLabel, Label ProgressLabel, Label NextLabel, ContextMenuStrip Menu, Image DropEye) c)
        {
            // Folded away; it's laid out when it opens.
            if (!c.Row.Visible)
            {
                return;
            }

            var rowWidth = this.TrackRowWidth();
            c.Row.Width = rowWidth;
            var single = this.SingleLineRows;
            c.Row.Height = this.CurrentRowHeight;

            var progressWidth = RowLayout.ProgressColumnWidth((int)this.BodyFont.MeasureString(c.ProgressLabel.Text ?? string.Empty).Width, this.S(24), this.S(76));
            this.rowInfos.TryGetValue(c.Row, out var info);
            var id = info?.Id ?? 0;
            this.guideIcons.TryGetValue(id, out var icon);
            this.rowArrows.TryGetValue(id, out var arrow);
            this.inlineLabels.TryGetValue(id, out var distanceLabel);

            // 0.12.16: reserved even with the arrow hidden, so the name keeps a fixed indent.
            var arrowSlot = RowLayout.ArrowSlot(BearingArrow.Side);
            var lineH = this.S(16);
            var cols = single
                ? RowLayout.SingleLine(rowWidth, arrowSlot, this.distanceColumnWidth, progressWidth, DropEyeSize, GuideIconSize)
                : RowLayout.TwoLines(rowWidth, arrowSlot, progressWidth, DropEyeSize, GuideIconSize);

            var y1 = single ? (c.Row.Height - lineH) / 2 : 2;
            var y2 = single ? y1 : this.S(20);

            c.ProgressLabel.Width = progressWidth;
            c.ProgressLabel.Location = new Point(cols.ProgressX, y2);
            c.DropEye.Location = new Point(cols.EyeX, y2 + ((lineH - DropEyeSize) / 2));

            if (icon != null)
            {
                icon.Location = new Point(cols.IconX, y2 + ((lineH - GuideIconSize) / 2));
            }

            c.NameLabel.Location = new Point(cols.NameX, y1);
            c.NameLabel.Width = cols.NameWidth;

            if (this.fullNames.TryGetValue(c.NameLabel, out var full))
            {
                c.NameLabel.Text = this.Trim(full, RowLayout.TrimWidth(cols.NameWidth, 2), this.BodyFont);
            }

            var arrowVisible = arrow != null && arrow.Visible;

            if (arrow != null)
            {
                arrow.Location = new Point(cols.ArrowX, y2 + 1);
            }

            // Single line has no second line, so what it said (the objective, the hint or status) is the row's hover text.
            // A locked item keeps its own lock tooltip on the name.
            if (!this.achievementService.IsLocked(id, out _))
            {
                c.NameLabel.BasicTooltipText = single ? info?.Tooltip : null;
            }

            if (single)
            {
                c.NextLabel.Visible = false;
                c.NextLabel.Text = string.Empty;

                if (distanceLabel != null)
                {
                    var text = info?.Distance;
                    distanceLabel.BasicTooltipText = info?.Tooltip;
                    distanceLabel.Visible = text != null;
                    distanceLabel.Text = text ?? string.Empty;
                    distanceLabel.Width = cols.DistanceWidth;
                    distanceLabel.Location = new Point(cols.DistanceX, y1);
                    distanceLabel.HorizontalAlignment = HorizontalAlignment.Right;
                    UiStyle.ApplyTextPrimary(distanceLabel);
                }

                return;
            }

            if (distanceLabel != null)
            {
                distanceLabel.Visible = false;
            }

            c.NextLabel.Location = new Point(cols.DistanceX, y2);
            c.NextLabel.Width = cols.DistanceWidth;

            if (info?.HintText != null)
            {
                c.NextLabel.Visible = true;
                c.NextLabel.Text = this.Trim(info.HintText, Math.Max(cols.DistanceWidth - 10, 20), this.BodyFont);
            }
            else if (info?.ObjectiveName != null)
            {
                var suffix = GuideLineText.DistanceSuffix(info.Distance);
                var achievementName = full ?? string.Empty;
                var objective = GuideLineText.SecondLineName(info.ObjectiveName, achievementName);
                c.NextLabel.Visible = true;
                c.NextLabel.Text = objective is null
                    ? (info.Distance ?? string.Empty)
                    : this.Trim(objective, Math.Max(cols.DistanceWidth - (int)this.BodyFont.MeasureString(suffix).Width - 10, 20), this.BodyFont) + suffix;
            }
            else
            {
                c.NextLabel.Visible = false;
                c.NextLabel.Text = string.Empty;
            }
        }

        // 0.14.0: the row arrow (and its slot) follows the list-items switch alone (the old master switch is gone).
        private bool ArrowsOn => this.listArrowSetting is null || this.listArrowSetting.Value;

        // The distance column is as wide as the widest distance any row shows, never narrower than "9999 m", so the columns
        // line up and nothing shifts when a number gains a digit. Between full layouts it only grows (reset = true, on a
        // full layout, measures afresh), so names are not re-trimmed as distances change.
        private void UpdateDistanceColumn(bool reset)
        {
            var widest = 0;

            foreach (var info in this.rowInfos.Values)
            {
                if (this.sections.IsShown(info.Id) && !string.IsNullOrEmpty(info.Distance))
                {
                    widest = Math.Max(widest, (int)this.BodyFont.MeasureString(info.Distance).Width + 4);
                }
            }

            if (widest > 0)
            {
                widest = Math.Max(widest, (int)this.BodyFont.MeasureString("9999 m").Width + 4);
            }

            this.distanceColumnWidth = reset ? widest : Math.Max(widest, this.distanceColumnWidth);
        }

        private string Trim(string text, int maxWidth, BitmapFont font)
            => this.trimmer.Trim(font, text, maxWidth, t => (int)Math.Ceiling(font.MeasureString(t).Width));

        // Sizes a name label to the room left of the column at rightEdge and trims its full text to it.
        private void TrimNameLabel(Label nameLabel, int rightEdge)
        {
            var nameWidth = RowLayout.NameWidth(rightEdge - 4, 0, 4);
            nameLabel.Width = nameWidth;

            if (this.fullNames.TryGetValue(nameLabel, out var full))
            {
                nameLabel.Text = this.Trim(full, RowLayout.TrimWidth(nameWidth, 2), this.BodyFont);
            }
        }

        // The content the window shows, as a height: what ComputeDefaultContentHeight does for the very first size, but
        // from the rows that exist now.
        private int FitContentHeight()
        {
            var summary = this.sessionSummaryLabel != null && this.sessionSummaryLabel.Visible ? SummaryRowHeight : 0;
            return StripHeight + this.RowsBlockHeight() + this.HereStripContentHeight() + summary + WindowFit.SafetyMargin(this.S(16));
        }

        // The tracked rows' own height (what the list must show without scrolling).
        private int RowsHeight() => Math.Max(this.ShownHeight(this.trackedAchievements.Keys) - RowGap, 0);

        // The rows that show, and the All characters heading, each with the gap under it.
        private int ShownHeight(IReadOnlyCollection<int> achievementIds)
            => this.sections.Height(achievementIds, this.CurrentRowHeight, this.SectionHeadingHeight, RowGap);

        // The All characters heading's part of ShownHeight; 0 when it doesn't show.
        private int HeadingBlockHeight()
            => this.sections.CountForAll(this.trackedAchievements.Keys) > 0 ? this.SectionHeadingHeight + RowGap : 0;

        private int RowPitch => this.CurrentRowHeight + RowGap;

        // The room a fitted window has for the rows and the heading: at least the compact minimum, at most the player's maximum.
        private int RowsBlockHeight()
            => WindowFit.RowsHeight(this.ShownHeight(this.trackedAchievements.Keys), this.HeadingBlockHeight(), this.RowPitch, this.maxRows);

        // Fit mode: the most rows the window grows to before it scrolls. The player sets it by dragging the bottom corner.
        private int maxRows = WindowFit.DefaultMaxRows;

        // A drag of the resize corner in Fit mode: the height and the rows that had room when it began. Null without one. The window
        // doesn't fit itself meanwhile.
        private (int Height, double Rows)? fitDrag;

        private int FitMinHeight(int frame)
            => Math.Max(MinWindowHeight, frame + StripHeight + (CompactMinRows * this.RowPitch));

        private void SetMaxRows(int rows)
        {
            if (rows == this.maxRows)
            {
                return;
            }

            this.maxRows = rows;
            this.persistenceService.Get().TargetListMaxRows = rows;
            this.PlacementSettled?.Invoke();
        }

        // The mouse was let go: what was dragged sets the maximum, and the window fits itself again.
        private void EndFitDrag()
        {
            var (height, rows) = this.fitDrag.Value;
            this.fitDrag = null;

            if (this.IsFit && WindowFit.DraggedMaxRows(rows, this.Size.Y - height, this.RowPitch) is int dragged)
            {
                this.SetMaxRows(dragged);
            }

            this.RelayoutChildren();
        }

        // A double-click on the resize corner resets the height and leaves the width alone (0.25.1). Not passed on to Blish, which
        // would set the size of the background art: 913 px wide, where this window starts at 300. Fit mode: the maximum goes back.
        protected override void OnClick(Blish_HUD.Input.MouseEventArgs e)
        {
            if (!this.MouseOverResizeHandle || !e.IsDoubleClick)
            {
                base.OnClick(e);
                return;
            }

            if (!this.IsFit)
            {
                this.Size = new Point(this.Size.X, this.WindowRegion.Height + WindowTitleBarHeight);
                return;
            }

            this.fitDrag = null;
            this.SetMaxRows(WindowFit.DefaultMaxRows);
            this.RelayoutChildren();
        }

        // Fit mode: the height follows the content (rows up to the maximum, Here strip, session line), at least a minimum and at
        // most 85% of the screen, the top edge kept. True when the size changed (the resize re-lays everything out).
        private bool TryFitHeight()
        {
            if (!this.IsFit || this.applyingSizeClamp || this.fitDrag != null)
            {
                return false;
            }

            var screen = GameService.Graphics.SpriteScreen.Size;

            if (!WindowPlacement.IsUsableScreen(screen.X, screen.Y))
            {
                return false;
            }

            var frame = this.Size.Y - this.ContentRegion.Height;
            var target = WindowFit.FitHeight(this.FitContentHeight(), frame, this.FitMinHeight(frame), screen.Y);
            return this.SetOwnHeight(target);
        }

        // Our own height change: never counted as the user resizing (so it is not saved as theirs), the top edge kept
        // unless the window would run off the bottom of the screen.
        private bool SetOwnHeight(int height)
        {
            var screen = GameService.Graphics.SpriteScreen.Size;
            var changed = height != this.Size.Y;
            var was = this.applyingPlacement;
            this.applyingPlacement = true;

            try
            {
                if (changed)
                {
                    this.Size = new Point(this.Size.X, height);
                }

                this.ClampTopOnScreen(screen);
            }
            finally
            {
                this.applyingPlacement = was;
            }

            return changed;
        }

        private void ClampTopOnScreen(Point screen)
        {
            if (!WindowPlacement.IsUsableScreen(screen.X, screen.Y))
            {
                return;
            }

            var top = WindowFit.ClampTop(this.Location.Y, this.Size.Y, screen.Y);

            if (top != this.Location.Y)
            {
                this.Location = new Point(this.Location.X, top);
            }
        }

        // Blish asks this every frame while the resize corner is dragged. Fit mode: the height follows the mouse up to the screen cap,
        // not Blish's 1024 px, since a fitted window can be taller than that; EndFitDrag makes it the maximum.
        protected override Point HandleWindowResize(Point newSize)
        {
            var size = base.HandleWindowResize(newSize);

            if (!this.IsFit)
            {
                return size;
            }

            if (this.fitDrag is null)
            {
                var room = this.ContentRegion.Height - (this.FitContentHeight() - this.RowsBlockHeight()) - this.HeadingBlockHeight();
                this.fitDrag = (this.Size.Y, (double)room / this.RowPitch);
            }

            var min = this.FitMinHeight(this.Size.Y - this.ContentRegion.Height);
            var max = Math.Max(min, WindowFit.MaxHeight(GameService.Graphics.SpriteScreen.Size.Y));
            return new Point(size.X, Math.Min(Math.Max(newSize.Y, min), max));
        }

        // What a save stores as "was open": a fight, a loading screen or the map that has it hidden doesn't count as closed.
        public bool IsOpenOrHeldHidden => this.Visible || this.hiddenByCombat || this.Hold.IsHeld;

        // Out of gameplay and over the map; the module asks it.
        public WindowHold Hold { get; } = new WindowHold();

        // Hide while in combat (when the setting is on), and bring it back after, but only if combat hid it.
        public void ApplyCombatVisibility(bool hideInCombat, bool inCombat)
        {
            if (hideInCombat && inCombat && this.Visible)
            {
                this.hiddenByCombat = true;
                this.Hide();
            }
            else if (this.hiddenByCombat && (!inCombat || !hideInCombat))
            {
                this.hiddenByCombat = false;
                this.Show();
            }
        }

        // Nearby badge on the Wisp title-bar icon: count of Here candidates for this map; click opens the Nearby tab.
        public Action OpenNearby { get; set; }

        private int nearbyCount;
        private string nearbyIds = null;
        private DateTime nearbyPulseUntilUtc = DateTime.MinValue;

        private void UpdateNearbyBadge(HereResult result)
        {
            var list = result != null && result.Reason == HereResultReason.Ok ? result.Candidates : null;
            this.nearbyCount = list?.Count ?? 0;
            var ids = list == null ? string.Empty : string.Join(",", list.Select(c => c.Achievement.Id).OrderBy(i => i));
            if (this.nearbyIds != null && ids != this.nearbyIds && this.nearbyCount > 0)
            {
                this.nearbyPulseUntilUtc = DateTime.UtcNow.AddSeconds(4);
            }

            this.nearbyIds = ids;
        }

        private static Rectangle WaypointRect(int windowWidth) => new Rectangle(TitleBarLayout.TargetListWaypointX(windowWidth), 12, WaypointIconSize, WaypointIconSize);

        private IEnumerable<(Blish_HUD.Content.AsyncTexture2D Icon, Rectangle Rect, Color Tint)> TitleBarIcons()
        {
            var w = this.Width;
            if (this.nearestWaypointIcon.Visible)
            {
                yield return (this.nearestWaypointIcon.Texture, WaypointRect(w), Color.White);
            }

            yield return (this.openWispIcon.Texture, new Rectangle(w - 108, 12, WaypointIconSize, WaypointIconSize), Microsoft.Xna.Framework.Color.White);
            yield return (this.overlayGlyph.Texture, WindowChrome.OverlayGlyphRect(w), Color.White);
        }

        // 0.12.16: the painted title-bar icons' tooltips, which their parked holder controls can no longer show.
        protected override void OnMouseMoved(Blish_HUD.Input.MouseEventArgs e)
        {
            base.OnMouseMoved(e);

            var m = this.RelativeMousePosition;
            var w = this.Width;
            string tip = null;

            if (m.Y >= 0 && m.Y < WindowTitleBarHeight)
            {
                if (this.nearestWaypointIcon.Visible && WaypointRect(w).Contains(m))
                {
                    tip = this.nearestWaypointIcon.BasicTooltipText;
                }
                else if (new Rectangle(w - 108, 12, WaypointIconSize, WaypointIconSize).Contains(m))
                {
                    tip = this.openWispIcon.BasicTooltipText;
                }
                else if (WindowChrome.TargetListHelpRect(w).Contains(m))
                {
                    tip = HelpText.For(HelpTopic.TargetList).Tooltip;
                }
                else if (WindowChrome.OverlayGlyphRect(w).Contains(m))
                {
                    tip = this.overlayGlyph.BasicTooltipText;
                }
            }
            else if (this.MouseOverResizeHandle && !this.Resizing)
            {
                tip = this.IsFit ? WindowFit.FitCornerTooltip : null;
            }

            this.BasicTooltipText = tip;
        }

        protected override void OnMouseLeft(Blish_HUD.Input.MouseEventArgs e)
        {
            base.OnMouseLeft(e);
            this.BasicTooltipText = null;
        }

        protected override void OnLeftMouseButtonReleased(Blish_HUD.Input.MouseEventArgs e)
        {
            base.OnLeftMouseButtonReleased(e);

            var m = this.RelativeMousePosition;
            var w = this.Width;
            if (this.nearestWaypointIcon.Visible && WaypointRect(w).Contains(m))
            {
                this.currentNearestWaypointHandler?.Invoke(this, e);
            }
            else if (new Rectangle(w - 108, 12, WaypointIconSize, WaypointIconSize).Contains(m))
            {
                // 0.34.1: on the last tab used, as the corner icon does.
                this.openOverview();
            }
            else if (this.nearbyCount > 0 && new Rectangle(w - 88, 10, 24, 24).Contains(m))
            {
                (this.OpenNearby ?? this.openOverview)();
            }
            else if (WindowChrome.TargetListHelpRect(w).Contains(m))
            {
                HelpWindow.Toggle(HelpTopic.TargetList, this);
            }
            else if (WindowChrome.OverlayGlyphRect(w).Contains(m) && this.overlayMode != null)
            {
                this.overlayMode.Value = !this.overlayMode.Value;
            }
        }

        public override void PaintAfterChildren(SpriteBatch spriteBatch, Rectangle bounds)
        {
            base.PaintAfterChildren(spriteBatch, bounds);

            // Title-bar icons: Blish clips child controls to the content area, so these are painted
            // by the window itself and hit-tested in OnLeftMouseButtonReleased.
            foreach (var (icon, rect, tint) in this.TitleBarIcons())
            {
                if (icon != null && icon.HasTexture)
                {
                    spriteBatch.DrawOnCtrl(this, icon, rect, tint);
                }
            }

            var help = WindowChrome.TargetListHelpRect(this.Width);
            WindowChrome.DrawLetter(spriteBatch, this, HelpText.ButtonText, help, this.MouseOver && help.Contains(this.RelativeMousePosition));

            if (this.nearbyCount > 0)
            {
                var pulsing = DateTime.UtcNow < this.nearbyPulseUntilUtc;
                DrawNearby(spriteBatch, this, new Point(this.Width - 76, 22), this.nearbyCount.ToString(), pulsing);
                if (pulsing)
                {
                    this.Invalidate();
                }
            }

            // Smaller than the native 32px title so it stays inside the title bar; kept in overlay mode too.
            // 0.12.6: sized from the Target List text size (body + 4), trimmed to leave the title-bar icons free.
            // 0.33.0: while the waypoint icon shows there's less room, and a narrow window says "Targets".
            WindowChrome.DrawTitle(spriteBatch, this, "Target List", this.textStep, TitleBarLayout.TargetListTitleReserve(this.nearestWaypointIcon.Visible), "Targets");
        }

        // The count of Here cards in its rays. Also for the help window.
        public static void DrawNearby(SpriteBatch spriteBatch, Control control, Point centre, string count, bool pulsing)
        {
            var gold = IconStyle.TitleGold;
            var t = (float)(DateTime.UtcNow - DateTime.UtcNow.Date).TotalSeconds;
            var beat = pulsing ? 0.55f + 0.45f * (float)Math.Sin(t * 9) : 0.18f;
            var rayLen = pulsing ? 26 : 20;
            for (var i = 0; i < 8; i++)
            {
                var ang = i * (float)Math.PI / 4f + (pulsing ? t * 0.8f : 0f);
                spriteBatch.DrawOnCtrl(control, ContentService.Textures.Pixel, new Rectangle(centre.X, centre.Y, rayLen, i % 2 == 0 ? 3 : 2), null, gold * beat, ang, new Vector2(0.5f, 0.5f));
            }

            spriteBatch.DrawStringOnCtrl(control, count, GameService.Content.DefaultFont18, new Rectangle(centre.X - 12, centre.Y - 12, 24, 24), pulsing ? Color.White : gold, false, true, 2, HorizontalAlignment.Center, VerticalAlignment.Middle);
        }

        public override void PaintBeforeChildren(SpriteBatch spriteBatch, Rectangle bounds)
        {
            if (this.IsOverlay)
            {
                WindowChrome.PaintOverlayBackdrop(spriteBatch, this, this.overlayOpacity?.Value ?? 0);
                return;
            }

            // The panel texture paints the body; the flat body when Black is chosen, or if the texture never arrives.
            if (!this.UseTexture || !this.panelBackground.HasTexture)
            {
                WindowBodyPainter.PaintBody(spriteBatch, this, WindowBodyPainter.BodyRegion(this), showLeftAccent: false);
            }

            // Phase 35: the Here strip's top edge -- separates "what you're doing" (targets, above) from
            // "what you could add" (the strip, below). Only drawn when the strip has content; y is kept
            // current by RelayoutChildren.
            if (this.hereStripDividerVisible)
            {
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(this.ContentRegion.X, this.ContentRegion.Y + this.hereStripDividerY, this.ContentRegion.Width, HereDividerHeight), UiStyle.CardBorder);
            }

            base.PaintBeforeChildren(spriteBatch, bounds);
        }

        // Same clamp-on-drag approach as AchievementOverviewWindow (Phase 42) -- WindowBase2 has no
        // MinSize of its own. A dragged size also becomes the one PersistWindowState saves, same as a
        // row-count-driven resize already does.
        private const int MinWindowWidth = 280;
        private const int MinWindowHeight = 150;
        private bool applyingSizeClamp;

        protected override void OnResized(Blish_HUD.Controls.ResizedEventArgs e)
        {
            base.OnResized(e);

            if (this.applyingSizeClamp)
            {
                return;
            }

            var clampedWidth = Math.Max(this.Size.X, MinWindowWidth);
            var clampedHeight = Math.Max(this.Size.Y, MinWindowHeight);

            if (clampedWidth != this.Size.X || clampedHeight != this.Size.Y)
            {
                this.applyingSizeClamp = true;
                this.Size = new Point(clampedWidth, clampedHeight);
                this.applyingSizeClamp = false;
            }

            // In Fit mode the height is the content's, not the user's, so the saved (fixed) height is left alone.
            this.windowSize = new Point(this.Size.X, this.IsFit ? this.windowSize.Y : this.Size.Y - WindowTitleBarHeight);
            this.RelayoutChildren();
            this.NotePlacementChanged();
        }

        protected override void OnMoved(Blish_HUD.Controls.MovedEventArgs e)
        {
            base.OnMoved(e);
            this.NotePlacementChanged();
        }

        // 0.12.3: screen-relative placement, clamped on-screen, saved ~1 s after the last move or resize.
        // applyingPlacement guards our own Location/Size writes (load, screen resize); placementTracking stays
        // false until the saved placement has been applied, so construction never saves a default.
        private const double PlacementSaveDelaySeconds = 1.0;
        private readonly SaveDebouncer placementDebouncer = new SaveDebouncer(PlacementSaveDelaySeconds);
        private PlacementFractions placementIntent = PlacementFractions.Unknown;
        private bool applyingPlacement;
        private bool placementTracking;
        private double placementClock;
        private bool screenResizeHooked;

        // Called when the placement has settled after a move or resize. The module saves.
        public Action PlacementSettled { get; set; }

        // Where the user wants the window, as fractions of the screen; null until placed.
        public PlacementFractions? PlacementIntent => this.placementIntent.IsValid ? this.placementIntent : (PlacementFractions?)null;

        public void ApplyStoredPlacement(Wisp.Models.Persistence.Storage storage)
        {
            var screen = GameService.Graphics.SpriteScreen.Size;
            if (!WindowPlacement.IsUsableScreen(screen.X, screen.Y))
            {
                return;
            }

            var saved = new PlacementFractions(storage.TrackWindowLocationXFraction, storage.TrackWindowLocationYFraction, storage.TrackWindowWidthFraction, storage.TrackWindowHeightFraction);
            var resolved = WindowPlacement.Resolve(saved, storage.TrackWindowLocationX, storage.TrackWindowLocationY, storage.TrackWindowCompactWidth, storage.TrackWindowCompactHeight, screen.X, screen.Y, WindowTitleBarHeight, DefaultWindowWidth, this.ComputeDefaultContentHeight(), MinWindowWidth, MinWindowHeight);
            this.placementIntent = resolved.Intent;
            this.ApplyRect(resolved.Rect);
            this.placementDebouncer.Cancel();
            this.placementTracking = true;

            if (!this.screenResizeHooked)
            {
                this.screenResizeHooked = true;
                GameService.Graphics.SpriteScreen.Resized += this.SpriteScreen_Resized;
            }
        }

        private void ApplyRect(PixelRect r)
        {
            this.applyingPlacement = true;
            try
            {
                this.Size = new Point(r.Width, r.Height);
                this.Location = new Point(r.X, r.Y);
            }
            finally
            {
                this.applyingPlacement = false;
            }

            // Fit mode: the size just set came from the saved fixed height; fit it to the content now.
            if (this.IsFit)
            {
                _ = this.TryFitHeight();
            }
        }

        // Resolution or windowed/fullscreen change: re-derive the position from the user's intent (not from
        // the last clamped pixels), so going back to the big screen restores the original spot.
        private void SpriteScreen_Resized(object sender, Blish_HUD.Controls.ResizedEventArgs e)
        {
            var screen = e.CurrentSize;
            if (!this.placementTracking || !WindowPlacement.IsUsableScreen(screen.X, screen.Y) || !this.placementIntent.IsValid)
            {
                return;
            }

            var rect = WindowPlacement.Clamp(WindowPlacement.RectOf(this.placementIntent, screen.X, screen.Y), screen.X, screen.Y, MinWindowWidth, MinWindowHeight);
            this.ApplyRect(rect);
        }

        private void NotePlacementChanged()
        {
            if (!this.placementTracking || this.applyingPlacement || this.applyingSizeClamp)
            {
                return;
            }

            var screen = GameService.Graphics.SpriteScreen.Size;
            if (!WindowPlacement.IsUsableScreen(screen.X, screen.Y))
            {
                return;
            }

            var now = WindowPlacement.FractionsOf(new PixelRect(this.Location.X, this.Location.Y, this.Size.X, this.Size.Y), screen.X, screen.Y);

            // Fit mode: position and width follow the window, the height stays the one stored for Fixed mode.
            this.placementIntent = this.IsFit ? WindowFit.KeepHeight(now, this.placementIntent) : now;
            this.placementDebouncer.Notify(this.placementClock);
        }

        private void CreateRow(int achievementId)
        {
            var achievement = this.achievementService.Achievements?.FirstOrDefault(x => x.Id == achievementId);
            if (achievement is null)
            {
                this.logger.Warn($"AchievementTrackWindow: tracked achievement id {achievementId} has no wiki data; skipping its row.");
                return;
            }

            this.achievementService.RequestTargetCounts(new[] { achievementId });
            var progress = AchievementProgress.Get(this.achievementService, achievement);

            var row = new Panel()
            {
                Parent = this.flowPanel,
                Width = this.TrackRowWidth(),
                Height = this.CurrentRowHeight,
                Visible = this.sections.IsShown(achievementId),
            };

            var dropEye = new Image()
            {
                Parent = row,
                Width = DropEyeSize,
                Height = DropEyeSize,
                Location = new Point(row.Width - DropEyeSize, 2),
                Texture = this.contentsManager.GetTexture(IconStyle.EyeOnFile),
                BasicTooltipText = this.DropText(achievementId, "Drop this"),
            };

            dropEye.Click += (s, e) => this.achievementTrackerService.RemoveAchievement(achievementId);

            var progressLabel = new Label()
            {
                Parent = row,
                Text = progress.Text ?? string.Empty,
                Width = this.S(76),
                Height = this.S(16),
                Location = new Point(dropEye.Location.X - this.S(80), 2),
                HorizontalAlignment = HorizontalAlignment.Right,
                Font = this.BodyFont,
            };

            UiStyle.ApplyShadow(progressLabel, progress.Fraction >= 0.75 ? UiStyle.NearDone : UiStyle.TextPrimary);

            var nameLabel = new Label()
            {
                Parent = row,
                Text = achievement.Name.Trim(),
                Height = this.S(16),
                Location = new Point(4, 2),
                Font = this.BodyFont,
            };

            this.fullNames[nameLabel] = achievement.Name.Trim();

            UiStyle.ApplyTextPrimary(nameLabel);
            this.ApplyLock(achievementId, nameLabel, progressLabel, progress.Text);

            var nextLabel = new Label()
            {
                Parent = row,
                Width = row.Width - 8,
                Height = this.S(16),
                Location = new Point(4, this.S(20)),
                Font = this.BodyFont,
            };

            var arrow = new BearingArrow()
            {
                Parent = row,
                Location = new Point(4, this.S(20) + 1),
                Visible = false,
            };

            this.rowArrows[achievementId] = arrow;

            // 0.12.14: the single-line layout's distance column (see LayoutTrackRow).
            var inlineLabel = new Label()
            {
                Parent = row,
                Height = this.S(16),
                Location = new Point(4, 2),
                Font = this.BodyFont,
                Visible = false,
            };

            this.inlineLabels[achievementId] = inlineLabel;
            this.rowInfos[row] = new RowInfo { Id = achievementId };

            var guideIcon = new Image()
            {
                Parent = row,
                Width = GuideIconSize,
                Height = GuideIconSize,
                Location = new Point(row.Width - GuideIconSize - 2, 2),
                Texture = this.contentsManager.GetTexture(IconStyle.GuideFile),
                Visible = false,
            };

            guideIcon.Click += (s, e) => this.guideService.Toggle(achievementId);
            this.guideIcons[achievementId] = guideIcon;

            var menu = this.BuildRowMenu(achievementId);
            row.Menu = menu;
            this.menuStates[achievementId] = (this.sections.IsOn, this.sections.IsForAll(achievementId));

            // Load-test 2026-09-13: wiring Click on the row *and* on dropEye (which sits on top of it)
            // fired both handlers for one click on the eye -- dropped the achievement and then opened it
            // in the Inspector. Rather than depend on exactly how Blish resolves an overlapping click,
            // put the "open" handler only on the labels, which never overlap dropEye's rectangle.
            void OpenInInspector(object s, Blish_HUD.Input.MouseEventArgs e) => this.inspectorWindowManager.ShowAchievement(achievement);
            nameLabel.Click += OpenInInspector;
            progressLabel.Click += OpenInInspector;
            nextLabel.Click += OpenInInspector;
            inlineLabel.Click += OpenInInspector;

            this.trackedAchievements.Add(achievementId, row);
            this.rowControlsById[achievementId] = (row, nameLabel, progressLabel, nextLabel, menu, dropEye);
            this.LayoutTrackRow(this.rowControlsById[achievementId]);
        }

        private bool listChangeQueued;

        // 0.25.0: a character switch, a Copy or Track unfinished adds and drops many items in one go. The whole list is laid out,
        // sorted and refreshed once after the last of them, not once for each.
        private void ListChanged()
        {
            if (this.listChangeQueued)
            {
                return;
            }

            this.listChangeQueued = true;
            GameService.Overlay.QueueMainThreadUpdate(gameTime => this.ApplyListChange());
        }

        private void ApplyListChange()
        {
            // Done already by a rebuild, or the window is disposed (which cancels this).
            if (!this.listChangeQueued || this.hereStripCts.IsCancellationRequested)
            {
                return;
            }

            this.listChangeQueued = false;
            this.RelayoutChildren();
            this.SortTrackedPanels();
            this.RefreshNearestObjectives();
            this.RefreshHereStrip();
        }

        // Right-click (or the row's own Menu, same control) -- "the same menu the Here card has where it
        // applies": Drop, and Show or hide route in Pathing when it has objectives.
        private ContextMenuStrip BuildRowMenu(int achievementId)
        {
            var menu = new ContextMenuStrip();

            var drop = menu.AddMenuItem(this.DropText(achievementId, "Drop"));
            drop.Click += (s, e) => this.achievementTrackerService.RemoveAchievement(achievementId);

            if (this.sections.IsOn)
            {
                var forAll = this.sections.IsForAll(achievementId);
                var move = menu.AddMenuItem(forAll ? CharacterLists.TrackOnlyHere : CharacterLists.TrackForAll);
                move.BasicTooltipText = forAll
                    ? "Moves it to the list of the character you're on. The others don't have it any more, unless they had it before."
                    : "Moves it to All characters, the list that shows on every character.";
                move.Click += (s, e) => this.characterSwitchService.SetForAll(achievementId, !forAll);
            }

            var copyName = menu.AddMenuItem("Copy name");
            copyName.BasicTooltipText = "Copies the achievement's name. Paste it into the achievement window's search box.";
            copyName.Click += (s, e) =>
            {
                var name = this.achievementService.Achievements?.FirstOrDefault(x => x.Id == achievementId)?.Name?.Trim();

                if (!string.IsNullOrEmpty(name))
                {
                    _ = Blish_HUD.ClipboardUtil.WindowsClipboardService.SetTextAsync(name);
                    ScreenNotification.ShowNotification("Achievement name copied");
                }
            };

            // 0.20.1: one item for the route's points and one for its paths. The menu is built once per row, and the route, the
            // mode and Pathing can change after that, so the items are always there and are read when the menu opens.
            if (this.nearestObjectiveService.HasAnyObjectives(achievementId))
            {
                foreach (var part in new[] { RouteParts.PointsOnly, RouteParts.PathsOnly })
                {
                    var name = part == RouteParts.PointsOnly ? "points" : "paths";
                    var item = menu.AddMenuItem($"Show {name} in Pathing");

                    void Refresh()
                    {
                        var has = (this.routeParts.Kinds(achievementId) & part) != 0;
                        var lit = (this.routeParts.Lit(achievementId) & part) != 0;
                        item.Text = lit ? $"Hide {name} in Pathing" : $"Show {name} in Pathing";
                        item.Enabled = has && this.huntService.CanPeek;
                        item.BasicTooltipText = !has
                            ? $"Your marker packs have no {name} for this."
                            : (this.routeParts.DoneHere(achievementId) & part) != 0 ? RoutePartsService.DoneText(name, lit)
                            : this.huntService.CanPeek ? null : "Needs the Pathing module, and Pack items set to Off or Tracked.";
                    }

                    Refresh();
                    menu.Shown += (s, e) => Refresh();
                    item.Click += (s, e) => this.routeParts.Toggle(achievementId, part);
                }
            }

            return menu;
        }

        private string DropText(int achievementId, string text)
            => this.sections.IsForAll(achievementId) ? $"{text} for all characters" : text;

        // After a switch, "Target List per character" on or off, or an item that moved between the lists.
        private void RefreshSections()
        {
            if (this.flowPanel is null)
            {
                return;
            }

            this.sections.Update(this.characterSwitchService.IsOn, this.characterSwitchService.ForAll);

            foreach (var pair in this.rowControlsById.ToList())
            {
                var now = (this.sections.IsOn, this.sections.IsForAll(pair.Key));

                if (this.menuStates.TryGetValue(pair.Key, out var was) && was == now)
                {
                    continue;
                }

                var controls = pair.Value;
                controls.Menu?.Dispose();
                controls.Menu = this.BuildRowMenu(pair.Key);
                controls.Row.Menu = controls.Menu;
                controls.DropEye.BasicTooltipText = this.DropText(pair.Key, "Drop this");
                this.rowControlsById[pair.Key] = controls;
                this.menuStates[pair.Key] = now;
            }

            this.ShowSections();
        }

        private void ToggleFold()
        {
            this.sections.Folded = !this.sections.Folded;
            this.persistenceService.Get().AllCharactersFolded = this.sections.Folded;
            this.PlacementSettled?.Invoke();
            this.ShowSections();
        }

        private void ShowSections()
        {
            foreach (var pair in this.trackedAchievements)
            {
                pair.Value.Visible = this.sections.IsShown(pair.Key);
            }

            this.SortTrackedPanels();
            this.RelayoutChildren();
            this.RefreshNearestObjectives();
        }

        // Its text and width; its place among the rows comes from SortTrackedPanels.
        private void LayoutSectionHeading()
        {
            var count = this.sections.CountForAll(this.trackedAchievements.Keys);

            if (this.sectionHeading.Visible != count > 0)
            {
                this.sectionHeading.Visible = count > 0;

                // Blish doesn't move the other rows for this by itself.
                this.flowPanel.Invalidate();
            }

            this.sectionHeading.Width = this.TrackRowWidth();
            this.sectionHeading.Height = this.SectionHeadingHeight;
            this.sectionLabel.Width = Math.Max(this.sectionHeading.Width - 8, 0);
            this.sectionLabel.Height = this.SectionHeadingHeight;
            this.sectionLabel.Text = this.Trim(this.sections.Heading(count, this.forAllOnThisMap), RowLayout.TrimWidth(this.sectionLabel.Width, 2), this.BodyFont);
            this.sectionHeading.BasicTooltipText = this.sectionLabel.BasicTooltipText = this.sections.Folded
                ? "Show the items every character works on. The wisp and the arrows lead to them either way."
                : "Fold the items every character works on. The wisp and the arrows still lead to them.";
        }

        // Same ordering AchievementItemOverview uses for its "Nearest to done" mode: never-started
        // achievements sort after everything in progress, in-progress ones by fraction descending. All characters comes last.
        private void SortTrackedPanels()
        {
            if (this.trackedAchievements.Count == 0)
            {
                return;
            }

            var rows = new List<TargetListSections.Row>();

            foreach (var achievementId in this.trackedAchievements.Keys)
            {
                if (this.achievementService.AchievementsById == null || !this.achievementService.AchievementsById.TryGetValue(achievementId, out var achievement))
                {
                    rows.Add(new TargetListSections.Row(achievementId, true, 0, string.Empty));
                    continue;
                }

                var progress = AchievementProgress.Get(this.achievementService, achievement);
                rows.Add(new TargetListSections.Row(achievementId, progress.Max <= 0, progress.Fraction, achievement.Name));
            }

            var order = this.sections.Order(rows);
            var places = new Dictionary<Panel, int>();

            for (var i = 0; i < order.Count; i++)
            {
                places[order[i] is int id ? this.trackedAchievements[id] : this.sectionHeading] = i;
            }

            this.flowPanel.SortChildren<Panel>((a, b) =>
                (places.TryGetValue(a, out var placeA) ? placeA : int.MaxValue).CompareTo(places.TryGetValue(b, out var placeB) ? placeB : int.MaxValue));
        }

        private void AchievementService_PlayerAchievementsLoaded()
        {
            GameService.Overlay.QueueMainThreadUpdate(gameTime =>
            {
                // The saved-progress line goes, or the session line takes its place.
                var said = this.savedProgressText;
                this.UpdateSessionSummaryLabel();
                if (said != this.savedProgressText)
                {
                    this.RelayoutChildren();
                }

                this.RefreshProgress();
                this.SortTrackedPanels();
                this.RefreshNearestObjectives();
            });

            // The strip itself is refreshed through HereService.CandidatesInvalidated (Phase 56), which
            // this same event feeds -- the load-test 2026-09-14 case of the very first fetch landing before
            // the subtoken resolved (NoPermission, forever) is covered there.
        }

        // Phase 60: a tracked achievement the wiki data doesn't have gets its entry from the API only once
        // the categories are in, which is usually after this window restored its rows and skipped it.
        private void AchievementService_ApiAchievementsLoaded()
        {
            GameService.Overlay.QueueMainThreadUpdate(gameTime =>
            {
                foreach (var achievementId in this.achievementTrackerService.ActiveAchievements.ToList())
                {
                    if (!this.trackedAchievements.ContainsKey(achievementId))
                    {
                        this.AchievementTrackerService_AchievementTracked(achievementId);
                    }
                }
            });
        }

        // The row's progress was rendered once, at build time, and never again -- so a tracked
        // achievement sat at whatever count it had when you tracked it while the Here card beside it
        // moved on. Recomputed here on every player-achievements refresh, which is also what a manual
        // right-click tick (now in the Inspector) raises.
        private void RefreshProgress()
        {
            foreach (var achievementId in this.trackedAchievements.Keys.ToList())
            {
                var achievement = this.achievementService.Achievements?.FirstOrDefault(x => x.Id == achievementId);

                if (achievement is null || !this.rowControlsById.TryGetValue(achievementId, out var rowControls))
                {
                    continue;
                }

                var progress = AchievementProgress.Get(this.achievementService, achievement);
                rowControls.ProgressLabel.Text = progress.Text ?? string.Empty;
                UiStyle.ApplyShadow(rowControls.ProgressLabel, progress.Fraction >= 0.75 ? UiStyle.NearDone : UiStyle.TextPrimary);
                this.ApplyLock(achievementId, rowControls.NameLabel, rowControls.ProgressLabel, progress.Text);
                this.LayoutTrackRow(rowControls);
            }
        }

        // 0.8.7: a locked achievement reads "Locked" where the count would be (when it has none), and its
        // name's tooltip says what unlocks it. The API record that says so may arrive after the row.
        private void ApplyLock(int achievementId, Label nameLabel, Label progressLabel, string progressText)
        {
            if (this.achievementService.IsLocked(achievementId, out var lockedText))
            {
                nameLabel.BasicTooltipText = AchievementLock.TooltipLine(lockedText);
                progressLabel.Text = progressText ?? "Locked";
            }
            else
            {
                nameLabel.BasicTooltipText = null;
            }
        }

        // Phase 17: immediate recompute on map change, in addition to the 2s ticker while visible.
        private void CurrentMapService_Changed()
            => GameService.Overlay.QueueMainThreadUpdate(gameTime =>
            {
                this.RefreshNearestObjectives();
                this.RefreshHereStrip();
            });

        // Hiding something from Wisp's Here tab has to drop it from the strip too, without waiting
        // for a map change. HereService's own cache was already invalidated by the same event, so this
        // refetch is cheap.
        private void HereExclusionService_Changed() => this.RefreshHereStrip();

        // Phase 35: top HereStripCap candidates for the current map, shared with Wisp's Here tab
        // through HereService's (mapId, max, filter) cache -- pass hereCap.Value, not HereStripCap,
        // or a second caller asking for a different max would evict the Here tab's cached result on
        // every map change and vice versa (HereService.cs ~line 157). Sliced down to 3 locally.
        private void RefreshHereStrip()
        {
            var requestId = Interlocked.Increment(ref this.hereStripRequestSequence);
            var token = this.hereStripCts.Token;

            _ = Task.Run(async () =>
            {
                HereResult result;

                try
                {
                    result = await this.hereService.GetCandidatesAsync(this.hereCap.Value, token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    // Phase 56 (review item 17): was an unobserved task exception that left the strip stale.
                    this.logger.Warn(ex, "Here strip: the candidates lookup failed.");
                    result = null;
                }

                if (token.IsCancellationRequested || requestId != this.hereStripRequestSequence)
                {
                    return;
                }

                GameService.Overlay.QueueMainThreadUpdate(gameTime => this.RenderHereStrip(result));
            }, token);
        }

        // Torn down and rebuilt wholesale on every refresh rather than diffed -- the strip is at most
        // 3 rows, so this is cheap, and it keeps the "which candidate is in which row" bookkeeping simple.
        private void RenderHereStrip(HereResult result)
        {
            this.UpdateNearbyBadge(result);
            foreach (var controls in this.hereStripRows)
            {
                controls.Menu?.Dispose();
                _ = this.fullNames.Remove(controls.NameLabel);
                controls.Row.Dispose();
            }

            this.hereStripRows.Clear();

            this.hereStripStatusText = result?.Reason == HereResultReason.NoPermission ? AchievementApiStatusText.For(AchievementApiStatus.NoPermission)
                : result?.Reason == HereResultReason.ApiUnreachable ? AchievementApiStatusText.For(AchievementApiStatus.ApiUnreachable)
                : null;
            this.hereStripHeaderLabel.BasicTooltipText = this.hereStripStatusText;

            var showHere = this.showHereInList == null || this.showHereInList.Value;
            IReadOnlyList<HereCandidate> shown = null;
            // With the section off, a permission or API problem still gets its line: nothing else here says why the rows
            // are blank.
            var headerText = showHere ? this.BuildHereStripHeaderText(result, out shown) : this.hereStripStatusText;
            this.hereStripStatusPrefix = showHere ? "HERE  " : string.Empty;

            this.hereStripHeaderLabel.Visible = headerText != null;

            if (headerText != null)
            {
                this.hereStripHeaderLabel.Text = headerText;

                foreach (var candidate in shown ?? Array.Empty<HereCandidate>())
                {
                    this.CreateHereStripRow(candidate);
                }
            }

            this.RelayoutChildren();
        }

        // Product rule: when the data can't answer, say so in one line rather than showing nothing.
        // Returns null only for NotLoaded, which is the one case the strip collapses to no line at all
        // -- every other case still shows the header, worded for what happened.
        private string BuildHereStripHeaderText(HereResult result, out IReadOnlyList<HereCandidate> shown)
        {
            shown = Array.Empty<HereCandidate>();

            if (result is null)
            {
                return "HERE  couldn't load — try again shortly";
            }

            if (result.Reason == HereResultReason.NotLoaded)
            {
                return null;
            }

            var mapName = this.currentMapService.MapName ?? "this map";

            if (result.Reason == HereResultReason.NoCategoryForMap)
            {
                return $"HERE  {mapName}: no guided achievements yet";
            }

            if (result.Reason == HereResultReason.NoPermission || result.Reason == HereResultReason.ApiUnreachable)
            {
                return "HERE  " + this.hereStripStatusText;
            }

            // HereService doesn't know about the tracked set -- filter here so a candidate you just
            // targeted leaves the strip immediately rather than waiting for a map change to re-fetch.
            // From the uncapped ranking (Phase 56, review item 18), so tracking the top N refills the
            // strip with the next three rather than emptying it.
            var pool = result.RankedUncapped.Count > 0 ? result.RankedUncapped : result.Candidates;
            shown = pool.Where(c => !this.achievementTrackerService.IsBeingTracked(c.Achievement.Id)).Take(HereStripCap).ToList();

            var text = shown.Count > 0 || result.FilteredByGuidance == 0
                ? $"HERE  {mapName} · {shown.Count}"
                : $"HERE  {mapName} · {result.FilteredByGuidance} filtered by your guidance filter";

            if (result.HiddenCount > 0)
            {
                text += $" · {result.HiddenCount} hidden";
            }

            if (result.Partial)
            {
                text += " · partial";
            }

            return text;
        }

        private void CreateHereStripRow(HereCandidate candidate)
        {
            var achievement = candidate.Achievement;
            var achievementId = achievement.Id;

            var row = new Panel()
            {
                Parent = this,
                Width = Math.Max(this.ContentRegion.Width - 16, 60),
                Height = HereRowHeight,
            };

            var addLabel = new Label()
            {
                Parent = row,
                Text = IconStyle.AddGlyph,
                Width = HereAddButtonWidth,
                Height = HereRowHeight,
                Location = new Point(row.Width - HereAddButtonWidth, 0),
                Font = this.NumeralFont,
                HorizontalAlignment = HorizontalAlignment.Center,
                BasicTooltipText = "Target this",
            };

            UiStyle.ApplyShadow(addLabel, UiStyle.NearDone);

            addLabel.Click += (s, e) => this.achievementTrackerService.TrackAchievement(achievementId);

            var progressLabel = new Label()
            {
                Parent = row,
                Text = candidate.Max == 1 && candidate.Current == 0 ? string.Empty : $"{candidate.Current}/{candidate.Max}",
                Width = this.S(60),
                Height = HereRowHeight,
                Location = new Point(addLabel.Location.X - this.S(64), 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                Font = this.BodyFont,
            };

            UiStyle.ApplyShadow(progressLabel, candidate.Max > 0 && (double)candidate.Current / candidate.Max >= 0.75 ? UiStyle.NearDone : UiStyle.TextPrimary);

            var nameLabel = new Label()
            {
                Parent = row,
                Text = achievement.Name.Trim(),
                Height = HereRowHeight,
                Location = new Point(4, 0),
                Font = this.BodyFont,
            };

            this.fullNames[nameLabel] = achievement.Name.Trim();

            UiStyle.ApplyTextPrimary(nameLabel);

            void OpenInInspector(object s, Blish_HUD.Input.MouseEventArgs e) => this.inspectorWindowManager.ShowAchievement(achievement);
            nameLabel.Click += OpenInInspector;
            progressLabel.Click += OpenInInspector;

            // Same menu the Here card offers where it applies -- Phase 31's exclusion actions.
            var menu = new ContextMenuStrip();
            var notToday = menu.AddMenuItem("Not today");
            notToday.BasicTooltipText = "Hide from Here until the daily reset (00:00 UTC).";
            notToday.Click += (s, e) => this.hereExclusionService.Snooze(achievementId);

            var notInterested = menu.AddMenuItem("Not interested");
            notInterested.BasicTooltipText = "Hide from Here until you un-hide it.";
            notInterested.Click += (s, e) => this.hereExclusionService.Hide(achievementId);

            row.Menu = menu;

            this.hereStripRows.Add((row, nameLabel, progressLabel, addLabel, menu));
            this.LayoutHereRow(this.hereStripRows[this.hereStripRows.Count - 1]);
        }

        // Height of the Here strip's reserved band -- divider, header and however many rows are showing
        // -- 0 when the header itself is hidden (the NotLoaded case). Called from both RelayoutChildren
        // (every layout pass) and ComputeDefaultContentHeight (the window's very first size).
        private int HereStripContentHeight()
        {
            if (this.hereStripHeaderLabel is null || !this.hereStripHeaderLabel.Visible)
            {
                return 0;
            }

            return HereDividerHeight + HereStripPadding + HereHeaderHeight + (this.hereStripRows.Count * HereRowHeight);
        }

        public override void UpdateContainer(GameTime gameTime)
        {
            base.UpdateContainer(gameTime);

            if (this.fitDrag != null && !this.Resizing)
            {
                this.EndFitDrag();
            }

            this.placementClock += gameTime.ElapsedGameTime.TotalSeconds;
            if (this.placementDebouncer.Poll(this.placementClock))
            {
                this.PlacementSettled?.Invoke();
            }

            this.DrainPendingRebuild();

            // 0.12.10: a layout pass whose measurements moved since the last one is repeated once the regions have caught
            // up; stops by itself when the numbers agree.
            if (this.refitPending)
            {
                this.refitPending = false;
                this.RelayoutChildren();
            }

            if (this.nextLinesStale && this.Visible)
            {
                // The Next lines were trimmed against the previous width; trim them again from the full text.
                this.nextLinesStale = false;
                this.RefreshNearestObjectives();
            }

            if (!this.Visible)
            {
                return;
            }

            this.nearestRefreshAccumulator += gameTime.ElapsedGameTime.TotalSeconds;
            this.waypointRefreshAccumulator += gameTime.ElapsedGameTime.TotalSeconds;

            if (this.nearestRefreshAccumulator < NearestRefreshMovingSeconds)
            {
                return;
            }

            // Standing still, the answers can't have changed (bar finishing a step, which raises its own
            // refresh), so wait out the idle interval; moving, refresh at the fast one.
            var position = GameService.Gw2Mumble.PlayerCharacter.Position;
            var moved = Vector3.DistanceSquared(position, this.lastRefreshPosition) > MovedMetres * MovedMetres;

            if (!moved && this.nearestRefreshAccumulator < NearestRefreshIdleSeconds)
            {
                return;
            }

            this.lastRefreshPosition = position;
            this.nearestRefreshAccumulator = 0;
            this.RefreshNearestObjectives();
        }

        // Also finds the single closest remaining objective across every target, for the title bar's
        // nearest-waypoint icon -- the same GetRemaining calls each row already needs, so this reuses them
        // rather than asking twice. The guide heading follows what the wisp is leading to.
        private void RefreshNearestObjectives()
        {
            var start = Stopwatch.GetTimestamp();
            this.RefreshRows();
            var end = Stopwatch.GetTimestamp();

            if (!this.Visible)
            {
                return;
            }

            var count = this.trackedAchievements.Count;
            var folded = this.sections.Folded ? this.sections.CountForAll(this.trackedAchievements.Keys) : 0;
            var line = this.refreshTimer.Add((double)end / Stopwatch.Frequency, (end - start) * 1000d / Stopwatch.Frequency, count, folded);

            if (line != null)
            {
                this.logger.Info(line);
            }
        }

        private void RefreshRows()
        {
            var tops = new Dictionary<int, RemainingObjective>();

            foreach (var achievementId in this.trackedAchievements.Keys.ToList())
            {
                var top = this.RefreshNearestForAchievement(achievementId);

                if (top != null)
                {
                    tops[achievementId] = top;
                }
            }

            var closest = TargetListSections.Closest(tops.Select(t => (t.Key, (double)t.Value.DistanceMetres)));
            this.UpdateNearestWaypoint(closest is int best ? tops[best] : null, closest ?? 0);
            this.forAllOnThisMap = this.sections.CountForAll(tops.Keys);
            this.LayoutSectionHeading();
            var headingChanged = this.UpdateGuideHeading();

            var heightChanged = this.trackedAchievements.Values.Any(r => r.Visible && r.Height != this.CurrentRowHeight);
            this.UpdateDistanceColumn(false);

            foreach (var controls in this.rowControlsById.Values)
            {
                this.LayoutTrackRow(controls);
            }

            if (headingChanged || heightChanged)
            {
                this.RelayoutChildren();
            }
        }

        // Returns the top remaining objective (or null) so RefreshNearestObjectives can track the
        // account-wide nearest without a second lookup. The bearing arrow shows only beside a distance
        // line: not when a hint replaces it, and not for an area (sector centroid) objective.
        private RemainingObjective RefreshNearestForAchievement(int achievementId)
        {
            if (!this.rowControlsById.TryGetValue(achievementId, out var rowControls) || !this.rowInfos.TryGetValue(rowControls.Row, out var info))
            {
                return null;
            }

            info.HintText = null;
            info.Distance = null;
            info.Tooltip = null;
            info.ObjectiveName = null;
            info.Arrow = false;
            _ = this.guideTops.Remove(achievementId);

            // Until the account's achievements land, nothing is known to be finished -- so every
            // objective looks outstanding and the answers are confidently wrong. Say "loading" only while
            // it is; a permission or API problem is said once, in the Here strip, not on every row.
            if (this.achievementService.PlayerAchievements is null)
            {
                var loading = this.achievementService.ApiStatus == AchievementApiStatus.Loading
                    ? AchievementApiStatusText.For(AchievementApiStatus.Loading)
                    : string.Empty;
                this.SetRowText(info, rowControls, loading, null);
                this.SetRowArrow(achievementId, null);
                this.SetRowGuide(achievementId, false);
                return null;
            }

            var mapId = this.currentMapService.MapId;
            var player = GameService.Gw2Mumble.PlayerCharacter.Position;
            var nearest = this.nearestObjectiveService.GetRemaining(achievementId, mapId, player);
            var top = nearest.Count > 0 ? nearest[0] : null;
            ObjectiveHint hint = null;
            _ = this.achievementService.AchievementsById.TryGetValue(achievementId, out var entry);

            // 0.25.0: a folded row's texts can't be seen, and ShowSections refreshes when it opens. What the wisp, the heading and
            // the count on this map need is worked out as for any other row.
            if (!this.sections.IsShown(achievementId))
            {
                if (top != null && this.CanGuideTo(achievementId, top) && (entry is null || this.objectiveHintService.Meta(entry) is null))
                {
                    this.guideTops[achievementId] = top;
                }

                return top;
            }

            if (entry != null && (top is null || this.objectiveHintService.Meta(entry) != null))
            {
                hint = this.objectiveHintService.Describe(entry, mapId);
            }

            if (hint != null || top is null)
            {
                this.SetRowArrow(achievementId, null);
                this.SetRowGuide(achievementId, false);
                this.SetRowText(info, rowControls, hint?.Text ?? string.Empty, hint?.Tooltip ?? hint?.Text);
            }
            else
            {
                var guidable = this.CanGuideTo(achievementId, top);
                this.SetRowArrow(achievementId, top);
                this.SetRowGuide(achievementId, guidable);

                if (guidable)
                {
                    this.guideTops[achievementId] = top;
                }

                info.Arrow = this.ArrowFor(top);
                info.Distance = GuideLineText.DistanceOrNull(this.DistanceOn, DistanceText.Format(top, player));
                info.ObjectiveName = top.Name;
                UiStyle.ApplyTextPrimary(rowControls.NextLabel);
                rowControls.NextLabel.BasicTooltipText = AchievementProgress.FormatNearestText(nearest);
                info.Tooltip = rowControls.NextLabel.BasicTooltipText;
            }

            return top;
        }

        private bool CanGuideTo(int achievementId, RemainingObjective objective)
            => objective.Precision != ObjectivePrecision.Area && !this.achievementService.IsLocked(achievementId, out _);

        // A hint or status line (or nothing): shown on the second line in the two-line layout only.
        private void SetRowText(RowInfo info, (Panel Row, Label NameLabel, Label ProgressLabel, Label NextLabel, ContextMenuStrip Menu, Image DropEye) c, string text, string tooltip)
        {
            info.HintText = string.IsNullOrEmpty(text) ? null : text;
            info.Tooltip = tooltip ?? info.HintText;
            UiStyle.ApplyShadow(c.NextLabel, UiStyle.Rank);
            c.NextLabel.BasicTooltipText = tooltip;
        }

        // The heading shows the objective the wisp is leading to: the pinned row's, or (with "Guide to nearest" on) the
        // nearest across every tracked target. True when it appeared or disappeared (the list moves, the window refits).
        private bool UpdateGuideHeading()
        {
            if (this.headingPanel is null)
            {
                return false;
            }

            RemainingObjective target = null;
            var targetId = 0;
            var pinned = false;

            if (this.headingSetting != null && this.headingSetting.Value)
            {
                if (this.guideService.ActiveAchievementId is int active)
                {
                    pinned = true;

                    if (this.guideTops.TryGetValue(active, out var pinnedTop))
                    {
                        target = pinnedTop;
                        targetId = active;
                    }
                }
                else if (this.guideToNearestSetting != null && this.guideToNearestSetting.Value)
                {
                    if (TargetListSections.Closest(this.guideTops.Select(t => (t.Key, (double)t.Value.DistanceMetres))) is int closest)
                    {
                        target = this.guideTops[closest];
                        targetId = closest;
                    }
                }
            }

            var show = target != null;
            var changed = show != this.headingPanel.Visible;
            this.headingPanel.Visible = show;

            if (!show)
            {
                this.headingArrow.ClearTarget();
                this.headingArrow.Visible = false;
                return changed;
            }

            var player = GameService.Gw2Mumble.PlayerCharacter.Position;
            var arrowShown = this.HeadingArrowFor(target);

            if (arrowShown)
            {
                this.headingArrow.SetTarget(target.Position, target.Precision == ObjectivePrecision.Exact, target.Precision != ObjectivePrecision.Exact);
            }
            else
            {
                this.headingArrow.ClearTarget();
            }

            this.headingArrow.Visible = arrowShown;
            this.headingTargetId = targetId;

            var achievementName = this.rowControlsById.TryGetValue(targetId, out var controls) && this.fullNames.TryGetValue(controls.NameLabel, out var full) ? full : string.Empty;
            var name = GuideLineText.HeadingName(target.Name, achievementName);
            var distance = GuideLineText.DistanceOrNull(this.HeadingDistanceOn, DistanceText.Format(target, player));
            this.headingFull = (name, GuideLineText.HeadingSuffix(pinned, distance));
            this.headingLabel.BasicTooltipText = GuideLineText.HeadingTooltip(name, achievementName, pinned);
            this.headingPanel.BasicTooltipText = this.headingLabel.BasicTooltipText;
            this.LayoutGuideHeading();
            return changed;
        }

        // 0.31.0: adds the achievements an arrow on the screen points to. True when there's one.
        public bool AddArrowTargets(ICollection<int> targets)
        {
            if (!this.Visible || this.headingPanel is null)
            {
                return false;
            }

            var any = this.headingPanel.Visible && this.headingArrow.Visible;
            if (any)
            {
                targets.Add(this.headingTargetId);
            }

            foreach (var row in this.rowArrows)
            {
                // A folded row keeps the arrow it had.
                if (row.Value.Visible && this.sections.IsShown(row.Key))
                {
                    targets.Add(row.Key);
                    any = true;
                }
            }

            return any;
        }

        private int headingTargetId;

        private (string Name, string Suffix) headingFull;

        // Places the heading's arrow and label and trims the name against the real width (the suffix is never trimmed).
        private void LayoutGuideHeading()
        {
            if (this.headingPanel is null || !this.headingPanel.Visible)
            {
                return;
            }

            this.headingPanel.Location = new Point(2, WindowTopLayout.TargetListHeadingY);
            this.headingPanel.Width = Math.Max(this.ContentRegion.Width - 4, 60);
            this.headingPanel.Height = this.HeadingHeight;
            this.headingLabel.Font = this.HeadingFont;
            this.headingLabel.Height = TextSize.Scale(18, this.textStep) + 2;

            var indent = this.headingArrow.Visible ? NextArrowIndent : 4;
            this.headingArrow.Location = new Point(4, Math.Max((this.HeadingHeight - BearingArrow.Side) / 2, 0));
            this.headingLabel.Location = new Point(indent, Math.Max((this.HeadingHeight - this.headingLabel.Height) / 2, 0));
            this.headingLabel.Width = RowLayout.LineWidth(this.headingPanel.Width, indent, 4);

            var suffixWidth = (int)this.HeadingFont.MeasureString(this.headingFull.Suffix ?? string.Empty).Width;
            var nameWidth = Math.Max(RowLayout.TrimWidth(this.headingLabel.Width, 2) - suffixWidth, RowLayout.MinNameWidth);
            this.headingLabel.Text = this.Trim(this.headingFull.Name ?? string.Empty, nameWidth, this.HeadingFont) + this.headingFull.Suffix;
        }

        private bool ArrowFor(RemainingObjective objective)
            => objective != null && objective.Precision != ObjectivePrecision.Area && this.ArrowsOn;

        // 0.14.0: the guide heading ignores the list-items switches; it has its own arrow and distance switches.
        private bool HeadingArrowFor(RemainingObjective objective)
            => objective != null && objective.Precision != ObjectivePrecision.Area && this.HeadingArrowOn;

        private bool HeadingArrowOn => this.headingArrowSetting is null || this.headingArrowSetting.Value;

        private bool HeadingDistanceOn => this.headingDistanceSetting is null || this.headingDistanceSetting.Value;

        // Aims the row's arrow (or clears it); LayoutTrackRow places it.
        private void SetRowArrow(int achievementId, RemainingObjective objective)
        {
            if (!this.rowArrows.TryGetValue(achievementId, out var arrow))
            {
                return;
            }

            var show = this.ArrowFor(objective);

            if (show)
            {
                arrow.SetTarget(objective.Position, objective.Precision == ObjectivePrecision.Exact, objective.Precision != ObjectivePrecision.Exact);
            }
            else
            {
                arrow.ClearTarget();
            }

            arrow.Visible = show;
        }

        // The wisp icon shows when the row has something to lead to (a spot, not an area; unlocked), or while it
        // is the active one (so it can always be turned off). In colour while active, dimmed otherwise.
        private void SetRowGuide(int achievementId, bool guidable)
        {
            if (!this.guideIcons.TryGetValue(achievementId, out var icon))
            {
                return;
            }

            var active = this.guideService.IsActive(achievementId);
            icon.Visible = guidable || active;
            icon.Tint = active ? Color.White : IconStyle.GuideOff;
            icon.BasicTooltipText = active
                ? "The wisp is guiding you here. Click to stop."
                : "Click to have the wisp guide you to the nearest objective";
        }

        // 0.10.0: the NEAREST strip is gone, but the title bar's waypoint icon still follows the closest
        // objective across everything tracked.
        private void UpdateNearestWaypoint(RemainingObjective objective, int achievementId)
        {
            if (objective is null)
            {
                this.nearestWaypointIcon.Visible = false;
                this.waypointRefreshAccumulator = NearestRefreshIdleSeconds;
                return;
            }

            var mapId = this.currentMapService.MapId;
            var player = GameService.Gw2Mumble.PlayerCharacter.Position;

            // Looking up the waypoint walks every waypoint on the map; at four refreshes a second that is
            // too much for an icon that only changes when the target does, so it keeps the idle cadence
            // (and refreshes at once when the nearest target moves to another achievement).
            if (this.waypointRefreshAccumulator < NearestRefreshIdleSeconds && this.waypointAchievementId == achievementId && this.waypointMapId == mapId)
            {
                return;
            }

            this.waypointRefreshAccumulator = 0;
            this.waypointAchievementId = achievementId;
            this.waypointMapId = mapId;
            var suggestion = this.nearestObjectiveService.NearestWaypoint(achievementId, mapId, player);

            this.nearestWaypointIcon.Visible = suggestion != null;
            this.nearestWaypointIcon.BasicTooltipText = suggestion?.Describe() ?? "No waypoint known for this map yet";

            // Rebound on every refresh rather than kept as a standing subscription: the suggestion (and
            // which achievement it belongs to) can change between refreshes as the player moves.
            this.nearestWaypointIcon.Click -= this.currentNearestWaypointHandler;
            this.currentNearestWaypointHandler = null;

            if (suggestion != null)
            {
                this.currentNearestWaypointHandler = (s, e) =>
                {
                    _ = Blish_HUD.ClipboardUtil.WindowsClipboardService.SetTextAsync(suggestion.Code);
                    ScreenNotification.ShowNotification(suggestion.Name is null ? "Waypoint copied" : $"Copied {suggestion.Name}");
                };

                this.nearestWaypointIcon.Click += this.currentNearestWaypointHandler;
            }
        }

        private void AchievementTrackerService_AchievementUntracked(int achievement)
        {
            if (this.trackedAchievements.TryGetValue(achievement, out var panel))
            {
                _ = this.trackedAchievements.Remove(achievement);
                panel.Dispose();
            }

            if (this.rowControlsById.TryGetValue(achievement, out var rowControls))
            {
                rowControls.Menu?.Dispose();
            }

            if (this.rowControlsById.TryGetValue(achievement, out var gone))
            {
                _ = this.fullNames.Remove(gone.NameLabel);
            }

            _ = this.rowControlsById.Remove(achievement);
            _ = this.rowArrows.Remove(achievement);
            _ = this.guideIcons.Remove(achievement);
            _ = this.inlineLabels.Remove(achievement);
            _ = this.guideTops.Remove(achievement);
            _ = this.menuStates.Remove(achievement);

            if (panel != null)
            {
                _ = this.rowInfos.Remove(panel);
            }

            if (this.trackedAchievements.Count == 0)
            {
                this.noAchievementsLabel.Visible = true;
            }

            // Load-test 2026-09-13: this used to call ApplyWindowSize(), which recomputes height from
            // the row count on every track/untrack -- so a window the user had dragged taller (to lose the
            // scrollbar) snapped back to a tight fit the moment anything changed. The window's size is
            // now the user's (or the persisted/default one) until they drag it again; a track/untrack
            // only re-lays out what's inside it, scrolling if there isn't room.
            this.ListChanged();
        }

        private void AchievementTrackerService_AchievementTracked(int achievementId)
        {
            if (this.noAchievementsLabel.Visible)
            {
                this.noAchievementsLabel.Visible = false;
            }

            if (this.achievementService.Achievements?.FirstOrDefault(x => x.Id == achievementId) is null)
            {
                this.logger.Warn($"AchievementTrackWindow: tracked achievement id {achievementId} has no wiki data; skipping its row.");
                return;
            }

            if (this.trackedAchievements.ContainsKey(achievementId))
            {
                return;
            }

            this.CreateRow(achievementId);
            this.ListChanged();
        }

        private void BuildWindow()
        {
            var storage = this.persistenceService.Get();

            // Only ever auto-sized from the row count once, the first time this window has no saved
            // height yet -- a real drag or a persisted size afterwards is the user's, and track/untrack
            // no longer overrides it (see AchievementTrackerService_AchievementTracked/Untracked).
            var height = storage.TrackWindowCompactHeight > 0 ? storage.TrackWindowCompactHeight : this.ComputeDefaultContentHeight();
            this.windowSize = new Point(storage.TrackWindowCompactWidth > 0 ? storage.TrackWindowCompactWidth : DefaultWindowWidth, height);

            this.Title = string.Empty; // drawn smaller in PaintAfterChildren
            this.Emblem = this.contentsManager.GetTexture("track_enabled.png");

            // 0.12.17: halved side insets (WindowTopLayout.TargetListContentLeft/Right); Blish takes the margins from this rectangle.
            this.ConstructWindow(this.panelBackground, WindowChrome.PanelBackgroundRegion, WindowChrome.ContentRect(WindowTopLayout.TargetListContentLeft, WindowTopLayout.TargetListContentRight));

            // 0.12.16: Blish puts the content region 40 px under the title bar (WindowTopLayout); move it up to just under.
            var blishRegion = this.ContentRegion;
            var flushed = WindowTopLayout.Flush(blishRegion.Y, blishRegion.Height);
            this.ContentRegion = new Rectangle(blishRegion.X, flushed.Y, blishRegion.Width, flushed.Height);

            // ArranPell, 2026-09-13, after confirming it works well on the Wisp window (Phase 42): the same
            // drag-resize handle here. OnResized re-lays out the rows the same way a track/untrack does.
            this.CanResize = true;

            // The frame around the content region comes from the panel; a first-ever size (nothing saved) is the content
            // plus that frame, a saved size is the size it was saved at.
            this.Size = new Point(this.windowSize.X, 300);
            var frame = this.Size.Y - this.ContentRegion.Height;
            this.Size = new Point(this.windowSize.X, storage.TrackWindowCompactHeight > 0 ? storage.TrackWindowCompactHeight + WindowTitleBarHeight : height + frame);

            this.nearestWaypointIcon = new Image()
            {
                Parent = this,
                Width = WaypointIconSize,
                Height = WaypointIconSize,
                Location = ParkedChildLocation,
                Texture = this.contentsManager.GetTexture(IconStyle.WaypointFile),
                Visible = false,
                BasicTooltipText = "Copy the waypoint nearest the closest objective",
            };

            // ArranPell, 2026-09-13: the "⋯" menu's Open Wisp item wasn't discoverable enough on its own --
            // a dedicated, always-visible icon for the single most-needed action, the same spot the
            // waypoint-copy icon already lives. ArranPell, 2026-09-14: tinted NearDone -- the one coloured
            // thing in an otherwise neutral band, so the escape hatch to the full list is findable
            // without a toggle telling anyone it's there.
            this.openWispIcon = new Image()
            {
                Parent = this,
                Width = WaypointIconSize,
                Height = WaypointIconSize,
                Location = ParkedChildLocation,
                Texture = this.contentsManager.GetTexture(IconStyle.OpenWispFile),
                Tint = Microsoft.Xna.Framework.Color.White,
                BasicTooltipText = "Open Wisp",
            };

            this.openWispIcon.Click += (s, e) => this.openOverview();

            this.menuGlyph = new Label()
            {
                Parent = this,
                Text = "⋯",
                Font = UiStyle.SectionFont,
                Width = 20,
                Height = MenuGlyphHeight,
                Location = new Point(this.ContentRegion.Width - 20, 0),
                HorizontalAlignment = HorizontalAlignment.Center,
            };

            UiStyle.ApplyShadow(this.menuGlyph, UiStyle.TextSecondary);

            this.windowMenu = new ContextMenuStrip();
            var openWisp = this.windowMenu.AddMenuItem("Open Wisp");
            openWisp.Click += (s, e) => this.openOverview();

            var reloadFromFile = this.windowMenu.AddMenuItem("Reload from file");
            reloadFromFile.Click += (s, e) => this.persistenceService.Reload();

            var saveNow = this.windowMenu.AddMenuItem("Save now");
            saveNow.Click += (s, e) =>
            {
                this.PersistWindowState();
                ScreenNotification.ShowNotification("Tracked achievements saved");
            };

            // 0.13.0 (docs/NO-SPOILERS-DESIGN.md): the No Spoilers buttons, the same three as on the Profiles
            // settings page. Their state is read when the menu opens; the result shows as a notification.
            var hideAll = this.windowMenu.AddMenuItem("Hide all pack items in Pathing");
            var restorePathing = this.windowMenu.AddMenuItem("Restore Pathing");
            var hideStory = this.windowMenu.AddMenuItem("Hide story items in Pathing");
            var hideItems = new[]
            {
                (Item: hideAll, Tooltip: PathingHideRow.HideAllTooltip, Run: (Func<IPathingHideService, Task<string>>)(h => h.HideAllAsync())),
                (Item: restorePathing, Tooltip: PathingHideRow.RestoreTooltip, Run: (Func<IPathingHideService, Task<string>>)(h => h.RestoreAsync())),
                (Item: hideStory, Tooltip: PathingHideRow.HideStoryTooltip, Run: (Func<IPathingHideService, Task<string>>)(h => h.HideStoryAsync())),
            };

            this.windowMenu.Shown += (s, e) =>
            {
                var hide = this.PathingHideService;
                var why = hide is null ? "Needs the Pathing module." : hide.Unavailable;

                foreach (var entry in hideItems)
                {
                    entry.Item.Enabled = why is null;
                    entry.Item.BasicTooltipText = why is null ? entry.Tooltip : $"{entry.Tooltip}\n{why}";
                }

                if (why is null && !hide.HasSnapshot)
                {
                    restorePathing.Enabled = false;
                    restorePathing.BasicTooltipText = PathingHideRow.RestoreTooltip + "\nNothing to restore yet.";
                }
            };

            foreach (var entry in hideItems)
            {
                var run = entry.Run;
                entry.Item.Click += async (s, e) =>
                {
                    var hide = this.PathingHideService;
                    if (hide is null || hide.Unavailable != null)
                    {
                        return;
                    }

                    ScreenNotification.ShowNotification(await run(hide));
                };
            }

            this.menuGlyph.Click += (s, e) => this.windowMenu.Show(GameService.Input.Mouse.Position);

            this.overlayGlyph = new Image()
            {
                Parent = this,
                Width = WaypointIconSize,
                Height = WaypointIconSize,
                Texture = this.contentsManager.GetTexture(IconStyle.OverlayFile),
                BasicTooltipText = "Switch between the solid window and the transparent overlay",
            };

            this.overlayGlyph.Click += (s, e) =>
            {
                if (this.overlayMode != null)
                {
                    this.overlayMode.Value = !this.overlayMode.Value;
                }
            };

            this.sessionSummaryLabel = new Label()
            {
                Height = SummaryRowHeight,
                Width = this.ContentRegion.Width,
                Location = new Point(0, this.ContentRegion.Height - SummaryRowHeight),
                Parent = this,
                HorizontalAlignment = HorizontalAlignment.Center,
                Font = this.BodyFont,
                Visible = false,
                BasicTooltipText = "Achievement progress can lag the API by a few minutes, so this may lag behind what you just did.",
            };

            UiStyle.ApplyShadow(this.sessionSummaryLabel, UiStyle.TextMuted);

            this.UpdateSessionSummaryLabel();

            this.hereStripHeaderLabel = new Label()
            {
                Parent = this,
                Font = this.SectionFont,
                Height = HereHeaderHeight,
                Visible = false,
            };

            UiStyle.ApplyShadow(this.hereStripHeaderLabel, UiStyle.Accent);

            this.flowPanel = new FlowPanel()
            {
                Parent = this,
                CanScroll = true,
                FlowDirection = ControlFlowDirection.SingleTopToBottom,
                ControlPadding = new Vector2(0, 4),
                Location = new Point(0, StripHeight),
                Width = this.ContentRegion.Width,
                Height = this.ContentRegion.Height - StripHeight - SummaryRowHeight,
            };

            // A Panel, like the rows: SortChildren casts every child to one. The click reaches it through the label.
            this.sectionHeading = new Panel()
            {
                Parent = this.flowPanel,
                Height = this.SectionHeadingHeight,
                Visible = false,
            };

            this.sectionLabel = new Label()
            {
                Parent = this.sectionHeading,
                Location = new Point(4, 0),
                Font = this.BodyFont,
            };

            UiStyle.ApplyShadow(this.sectionLabel, UiStyle.Accent);
            this.sectionHeading.Click += (s, e) => this.ToggleFold();

            // 0.12.13: the guide heading, a highlighted strip under the title bar saying what the wisp is leading to. Hidden
            // (and taking no space: StripHeight follows it) while nothing is being guided to or the setting is off.
            this.headingPanel = new Panel()
            {
                Parent = this,
                Height = this.HeadingHeight,
                BackgroundColor = UiStyle.GuideStrip,
                Visible = false,
            };

            this.headingArrow = new BearingArrow()
            {
                Parent = this.headingPanel,
                Visible = false,
            };

            this.headingLabel = new Label()
            {
                Parent = this.headingPanel,
                Font = this.HeadingFont,
                Height = this.S(18),
            };

            UiStyle.ApplyShadow(this.headingLabel, UiStyle.Accent);

            // Parented to the window, not flowPanel: FlowPanel.SortChildren<Panel>() casts every child of
            // flowPanel to Panel, and this Label would make that throw the moment anything ever tries to
            // sort while the tracked set is empty.
            this.noAchievementsLabel = new Label()
            {
                Parent = this,
                // Hard-wrapped, WrapText off: Blish's DrawStringOnCtrl recurses forever when WrapText is
                // combined with a non-Left HorizontalAlignment (SpriteBatchExtensions.cs's per-line
                // recursive call passes both through unchanged and the rectangle never shrinks) -- crashed
                // every cold install the instant this label was ever drawn (it's only visible while the
                // tracked set is empty, which is why ArranPell's own persisted-state machine never hit it).
                // A literal "\n" with WrapText off takes the safe path instead.
                Text = "No targets yet — open Wisp\nand target something.",
                Visible = true,
                Location = this.flowPanel.Location,
                Width = this.flowPanel.Width,
                Height = this.flowPanel.Height,
                WrapText = false,
                Font = this.BodyFont,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Middle,
            };

            UiStyle.ApplyShadow(this.noAchievementsLabel, UiStyle.TextMuted);

            this.RefreshHereStrip();
        }

        // Phase 35: one function over the elements actually showing, rather than the constant-ish shape
        // Phase 36 was going to need a toggle set to keep honest. Used only for the very first size this
        // window ever gets (see BuildWindow); a track/untrack or a strip appearing/disappearing afterwards
        // no longer resizes the window itself, only re-lays out what's inside it (RelayoutChildren).
        private int ComputeDefaultContentHeight()
        {
            // this.achievementTrackerService.ActiveAchievements.Count is known synchronously at
            // construction, before the restore loop's rows exist, so the very first size (0 rows built
            // yet) still fits the real tracked count instead of the 3-row floor.
            var rowsHeight = Math.Max(this.ShownHeight(this.achievementTrackerService.ActiveAchievements.ToList()), CompactMinRows * (this.CurrentRowHeight + RowGap));

            // The Here strip hasn't loaded yet at this point in construction (HereStripContentHeight
            // returns 0 until hereStripHeaderLabel exists) and the session line reads the same underlying
            // service call UpdateSessionSummaryLabel uses -- both read as "not showing yet" here, which is
            // correct: this height is only ever used once, before either has had a chance to appear.
            var hereStripHeight = this.HereStripContentHeight();
            var summaryHeight = this.sessionSummaryLabel?.Visible == true ? SummaryRowHeight : 0;

            return StripHeight + rowsHeight + hereStripHeight + summaryHeight;
        }

        // Everything in BuildWindow that depends on ContentRegion, re-run whenever the window's Size
        // changes so nothing is left sized against a stale (usually smaller) region.
        // GW2-style readable text with no backdrop: a black outline round every label in the window.
        private static void OutlineLabels(Blish_HUD.Controls.Container container)
        {
            foreach (var child in container.Children)
            {
                if (child is Label label)
                {
                    label.StrokeText = true;
                }
                else if (child is Blish_HUD.Controls.Container inner)
                {
                    OutlineLabels(inner);
                }
            }
        }

        private void RelayoutChildren()
        {
            if (this.flowPanel != null)
            {
                OutlineLabels(this);
            }

            if (this.flowPanel is null)
            {
                return;
            }

            // A height change re-enters here through OnResized and lays everything out at the new size.
            if (this.TryFitHeight())
            {
                return;
            }

            // 0.12.16: these three only hold the textures the window paints in the title bar (TitleBarIcons) and hit-tests
            // itself. Blish hit-tests children by their bounds even where it clips their drawing, so they are parked above
            // the window: at y -28 they would now cover the painted title-bar icons with the wrong click handlers.
            this.nearestWaypointIcon.Location = ParkedChildLocation;
            this.openWispIcon.Location = ParkedChildLocation;
            this.menuGlyph.Location = new Point(this.ContentRegion.Width - 40, 0);
            this.overlayGlyph.Location = ParkedChildLocation;

            // Phase 35: everything below the top bar is now laid out bottom-up over what's actually
            // showing, rather than the top bar/flowPanel/summary-line's fixed three-way split -- a
            // summary line or a Here strip with nothing to say reserves no height (the dead band Batch
            // F's load-test fix 3 left in place; see ComputeDefaultContentHeight's header comment).
            var bottomY = this.ContentRegion.Height;

            this.sessionSummaryLabel.Width = this.ContentRegion.Width;

            if (this.savedProgressText != null)
            {
                this.sessionSummaryLabel.Text = this.TrimmedSavedProgressText();
            }

            if (this.sessionSummaryLabel.Visible)
            {
                bottomY -= SummaryRowHeight;
            }

            this.sessionSummaryLabel.Location = new Point(0, bottomY);

            var hereStripHeight = this.HereStripContentHeight();

            if (hereStripHeight > 0)
            {
                bottomY -= hereStripHeight;

                this.hereStripDividerY = bottomY;
                this.hereStripDividerVisible = true;

                var y = bottomY + HereDividerHeight + HereStripPadding;

                this.hereStripHeaderLabel.Location = new Point(4, y);
                this.hereStripHeaderLabel.Width = this.ContentRegion.Width - 8;

                // A status line is one line at any window width: trimmed to fit, the whole text in the tooltip.
                if (this.hereStripStatusText != null)
                {
                    this.hereStripHeaderLabel.Text = this.Trim(this.hereStripStatusPrefix + this.hereStripStatusText, this.hereStripHeaderLabel.Width - 4, this.SectionFont);
                }
                y += HereHeaderHeight;

                foreach (var controls in this.hereStripRows)
                {
                    controls.Row.Location = new Point(8, y);
                    this.LayoutHereRow(controls);
                    y += HereRowHeight;
                }
            }
            else
            {
                this.hereStripDividerVisible = false;
            }

            this.flowPanel.Location = new Point(0, StripHeight);
            this.flowPanel.Width = this.ContentRegion.Width;
            this.flowPanel.Height = Math.Max(bottomY - StripHeight, 0);

            // Fit mode: the bar only when the rows really are taller than the room (the screen cap), never as a flash
            // while a row lands before the window has grown for it. Fixed mode scrolls as before.
            this.flowPanel.CanScroll = !this.IsFit || WindowFit.NeedsScroll(this.RowsHeight(), this.flowPanel.Height);

            this.noAchievementsLabel.Location = this.flowPanel.Location;
            this.noAchievementsLabel.Width = this.flowPanel.Width;
            this.noAchievementsLabel.Height = this.flowPanel.Height;

            // Load-test 2026-09-13: dropEye's Location was computed once at CreateRow time from the
            // row's *original* width and never moved when the row was later resized here -- on a
            // narrower row it ended up sitting over ground the row itself still claimed for its own
            // Click, so one click on the eye fired both the drop and the row's "open" handler.
            this.LayoutSectionHeading();
            this.UpdateDistanceColumn(true);

            foreach (var entry in this.rowControlsById)
            {
                var controls = entry.Value;
                this.LayoutTrackRow(controls);
            }

            this.LayoutGuideHeading();

            // Re-fit next frame if the numbers this pass used have moved since the last one.
            var signature = (this.FitContentHeight(), this.Size.Y, this.ContentRegion.Height, this.ContentRegion.Width);

            if (signature != this.lastFitSignature)
            {
                this.lastFitSignature = signature;
                this.refitPending = true;
            }

            this.nextLinesStale = true;
        }

        private void LayoutHereRow((Panel Row, Label NameLabel, Label ProgressLabel, Label AddLabel, ContextMenuStrip Menu) c)
        {
            var rowWidth = Math.Max(this.ContentRegion.Width - 16, 60);
            c.Row.Width = rowWidth;
            c.AddLabel.Location = new Point(rowWidth - HereAddButtonWidth, 0);

            var progressWidth = RowLayout.ProgressColumnWidth((int)this.BodyFont.MeasureString(c.ProgressLabel.Text ?? string.Empty).Width, this.S(24), this.S(60));
            c.ProgressLabel.Width = progressWidth;
            c.ProgressLabel.Location = new Point(c.AddLabel.Location.X - 4 - progressWidth, 0);
            this.TrimNameLabel(c.NameLabel, c.ProgressLabel.Location.X);
        }

        // Disposes every tracked row and returns the ids that were tracked, so a full rebuild (the pack-
        // index race fix below) can recreate them.
        private List<int> TearDownAllEntries()
        {
            var trackedIds = this.trackedAchievements.Keys.ToList();

            foreach (var entry in this.rowControlsById.Values)
            {
                entry.Menu?.Dispose();
            }

            foreach (var panel in this.trackedAchievements.Values)
            {
                panel.Dispose();
            }

            this.trackedAchievements.Clear();
            this.rowControlsById.Clear();
            this.fullNames.Clear();
            this.rowArrows.Clear();
            this.guideIcons.Clear();
            this.rowInfos.Clear();
            this.inlineLabels.Clear();
            this.guideTops.Clear();
            this.menuStates.Clear();

            return trackedIds;
        }

        private void RecreateEntries(List<int> trackedIds)
        {
            foreach (var id in trackedIds)
            {
                this.AchievementTrackerService_AchievementTracked(id);
            }

            // Now, not next frame: the rows were on screen a moment ago.
            this.ApplyListChange();
            this.noAchievementsLabel.Visible = this.trackedAchievements.Count == 0;
        }

        // Phase 17 fix (2026-09-09): MarkerPackIndexService.LoadAsync runs unawaited from the DI
        // container, so the window's startup restore loop can build a row before the pack index is
        // ready -- that row's hasRoute check reads TryGet as false permanently, so its Next line
        // silently never appears until something rebuilds the row. Rebuilding every tracked entry once
        // the index actually finishes loading (or later reloads) closes that race.
        //
        // Only flags the rebuild: this fires on the index's own loader thread, and DrainPendingRebuild
        // runs it from the main-thread Update. (The restore loop it once had to wait out is synchronous
        // in the constructor since Phase 56.)
        private void MarkerPackIndexService_Changed()
            => this.pendingRebuild = true;

        // Main-thread, post-construction: the only point where a full rebuild is safe.
        private void DrainPendingRebuild()
        {
            if (!this.pendingRebuild || this.flowPanel is null)
            {
                return;
            }

            this.pendingRebuild = false;
            this.RecreateEntries(this.TearDownAllEntries());
        }

        private void PersistWindowState()
            => this.persistenceService.Save(this.Location.X, this.Location.Y, this.IsOpenOrHeldHidden, this.windowSize.X, this.windowSize.Y, placement: this.PlacementIntent);

        // One line at any window width; the tooltip has the whole text.
        private string TrimmedSavedProgressText() => this.Trim(this.savedProgressText, this.ContentRegion.Width - 8, this.BodyFont);

        private void UpdateSessionSummaryLabel()
        {
            if (this.sessionSummaryLabel is null)
            {
                return;
            }

            // 0.27.0: until the account's own progress is in there is no session line, and this says where the progress shown comes from.
            this.savedProgressText = this.achievementService.HasProgress ? AchievementApiStatusText.For(this.achievementService.ApiStatus, hasProgress: true) : null;
            var line = this.savedProgressText ?? this.sessionSummaryService.GetSummaryLine();

            this.sessionSummaryLabel.Text = this.savedProgressText is null ? line : this.TrimmedSavedProgressText();
            this.sessionSummaryLabel.Visible = line != null;

            if (this.savedProgressText != null)
            {
                this.sessionSummaryLabel.BasicTooltipText = this.savedProgressText + "\nWhat you did since then shows once the game's API has answered.";
                return;
            }

            // Phase 33c: the summary line says how many; the tooltip says which.
            var names = this.sessionSummaryService.Summary?.CompletedAchievementNames;

            if (names is null || names.Count == 0)
            {
                this.sessionSummaryLabel.BasicTooltipText = null;
                return;
            }

            var shown = names.Take(SessionSummaryTooltipLines).ToList();
            var tooltip = string.Join("\n", shown);

            if (names.Count > shown.Count)
            {
                tooltip += $"\n... and {names.Count - shown.Count} more";
            }

            this.sessionSummaryLabel.BasicTooltipText = tooltip;
        }

        protected override void DisposeControl()
        {
            if (this.textSizeSetting != null)
            {
                this.textSizeSetting.SettingChanged -= this.TextSize_SettingChanged;
            }

            if (this.screenResizeHooked)
            {
                GameService.Graphics.SpriteScreen.Resized -= this.SpriteScreen_Resized;
            }

            this.achievementTrackerService.AchievementTracked -= this.AchievementTrackerService_AchievementTracked;
            this.achievementTrackerService.AchievementUntracked -= this.AchievementTrackerService_AchievementUntracked;
            this.sessionSummaryService.Changed -= this.sessionSummaryChangedHandler;
            this.guideService.Changed -= this.guideChangedHandler;
            this.characterSwitchService.Changed -= this.sectionsChangedHandler;
            this.characterSwitchService.ForAllChanged -= this.sectionsChangedHandler;
            this.achievementService.PlayerAchievementsLoaded -= this.AchievementService_PlayerAchievementsLoaded;
            this.achievementService.TargetCountsLoaded -= this.AchievementService_PlayerAchievementsLoaded;
            this.achievementService.ApiStatusChanged -= this.sessionSummaryChangedHandler;
            this.achievementService.ApiAchievementsLoaded -= this.AchievementService_ApiAchievementsLoaded;
            this.currentMapService.Changed -= this.CurrentMapService_Changed;
            this.markerPackIndexService.Changed -= this.MarkerPackIndexService_Changed;
            this.hereExclusionService.Changed -= this.HereExclusionService_Changed;
            this.hereService.CandidatesInvalidated -= this.RefreshHereStrip;

            this.hereStripCts.Cancel();
            this.hereStripCts.Dispose();

            foreach (var entry in this.rowControlsById.Values)
            {
                entry.Menu?.Dispose();
            }

            foreach (var entry in this.hereStripRows)
            {
                entry.Menu?.Dispose();
            }

            this.windowMenu?.Dispose();

            foreach (var item in this.trackedAchievements)
            {
                item.Value.Dispose();
            }

            this.trackedAchievements.Clear();
            this.hereStripRows.Clear();

            this.flowPanel.Dispose();

            base.DisposeControl();
        }
    }
}
