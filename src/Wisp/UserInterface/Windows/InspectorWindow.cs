using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Services;
using Wisp.UserInterface;
using MonoGame.Extended.BitmapFonts;
using Wisp.UserInterface.Controls;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Modules.Managers;
using Wisp.WikiData.Achievement;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using static Wisp.WikiData.Achievement.CollectionAchievementTable;

namespace Wisp.UserInterface.Windows
{
    // Phase 45. UI-DESIGN.md §7. The one detail surface: a new click replaces the content instead of
    // opening another window. It replaced AchievementDetailsWindow and SubPageInformationWindow (both
    // deleted by Phase 53) over the same rendering they used (FormattedLabelHtmlService,
    // ExternalImageService, the derived subpage data). The chip grid is its own, built directly against
    // IAchievementService/IBitAlignmentService rather than the old vertical AchievementListControl.
    public class InspectorWindow : WindowBase2
    {
        // 0.12.4: the content area keeps its old size (320 x 490); the window around it is now the main Wisp
        // window's panel (asset 155985, the same regions as AchievementOverviewWindow), whose frame adds
        // BackgroundRegion minus ContentRegionOnBackground to the outer size.
        private const int ContentWidth = 320;
        private const int ContentHeight = 490;
        private const int BackgroundAssetId = WindowChrome.PanelAssetId;
        private static readonly Rectangle BackgroundRegion = WindowChrome.PanelBackgroundRegion;
        // 0.12.17: halved side insets (WindowTopLayout.InspectorContentLeft/Right). The content stays 320 wide, so the window is
        // 44 px narrower than before.
        private static readonly Rectangle ContentRegionOnBackground = WindowChrome.ContentRect(WindowTopLayout.InspectorContentLeft, WindowTopLayout.InspectorContentRight);
        private const int ChipSize = 24;
        private const int ChipRingSize = IconStyle.StepSize;
        // Load-test 2026-09-13: text set to the full ContentRegion.Width sat right against (sometimes
        // under) the scrollbar CanScroll adds -- same "the panel doesn't know about its own scrollbar"
        // gap CardGrid.ScrollbarAllowance already covers on the card grids.
        private const int ContentScrollbarAllowance = WindowTopLayout.InspectorScrollAllowance;
        // 0.12.16: from WindowTopLayout (the first-row test checks it). 0.12.13: the content starts just under the title bar (it was 10 px, on top of the panel frame's own margin, which
        // left a wide blank band where the old Pin/Clear labels used to be). The fit height counts the same inset.
        private const int ContentVerticalInset = WindowTopLayout.InspectorContentInset;
        private const int ImagePreviewHeight = 160;
        private const int ImageExpandedHeight = 320;

        private static readonly Logger Logger = Logger.GetLogger<InspectorWindow>();

        private readonly IAchievementService achievementService;
        private readonly IWikiSubpageDataService wikiSubpageDataService;
        private readonly IBitAlignmentService bitAlignmentService;
        private readonly IHuntService huntService;
        private readonly INearestObjectiveService nearestObjectiveService;
        private readonly IDismissedPinService dismissedPinService;
        private readonly ICurrentMapService currentMapService;
        private readonly IFormattedLabelHtmlService formattedLabelHtmlService;
        private readonly IExternalImageService externalImageService;
        private readonly IAchievementTrackerService achievementTrackerService;
        private readonly IInspectorWindowManager manager;
        private readonly IObjectiveHintService objectiveHintService;
        private readonly ITextureService textureService;
        private readonly IRoutePartsService routeParts;
        private Action syncRouteParts;
        // The child list's eyes, set from the tracker's events only.
        private readonly Dictionary<int, Image> childEyes = new Dictionary<int, Image>();
        private readonly CharacterSwitchService characterSwitchService;
        private readonly TrackMenu trackMenu;
        private readonly AchievementBadges badges;
        private readonly PlayerActions playerActions;

        private readonly AsyncTexture2D background;
        private readonly PlacementTracker placement;
        private readonly Blish_HUD.Settings.SettingEntry<TextSizeStep> textSizeSetting;
        private TextSizeStep textStep = TextSize.InspectorDefault;
        // 0.12.6: overlay mode (no window body, optional backdrop), shared with the Target List via WindowChrome.
        private readonly Blish_HUD.Settings.SettingEntry<bool> overlayMode;
        private readonly Blish_HUD.Settings.SettingEntry<int> overlayOpacity;
        private readonly Microsoft.Xna.Framework.Graphics.Texture2D overlayGlyphTexture;
        private const string TitleText = "Inspector";
        // 0.12.8: background style (textured panel or the flat black body) and height (fixed, or following the content).
        private readonly Blish_HUD.Settings.SettingEntry<WindowBackgroundStyle> backgroundStyle;
        private readonly Blish_HUD.Settings.SettingEntry<WindowHeightMode> heightMode;
        private readonly AsyncTexture2D blankBackground;
        private const int MinFitContentHeight = 160;
        private const double FitPollSeconds = 0.25;
        private double fitAccumulator;
        // 0.12.10: content changes (a child added, resized, shown or hidden) ask for a fit on the next frames instead of
        // waiting for the poll; the frame count covers a layout pass lagging behind the change.
        private int fitFramesPending;
        private int builtContentWidth;
        private double widthSettleSeconds = -1;
        private const double WidthSettleDelaySeconds = 0.3;
        // 0.12.12: Clear is a painted eraser icon in the title bar (hit-tested by the window, like the overlay glyph).
        private readonly Microsoft.Xna.Framework.Graphics.Texture2D clearIconTexture;
        private bool clearVisible;
        // 0.12.12: the Pin label is off. The pin code below (TogglePin, NotifyPinned, pinned-window handling) is
        // dormant until the BACKLOG review decides whether to delete it; flip this to bring the label back.
        private const bool PinLabelEnabled = false;
        // True from the first pin on, even if it is unpinned again: the manager has let go of this window as the default,
        // so Clear (which acts on the default window) must stay hidden.
        private bool leftDefault;
        private bool createdAsDefault;
        private PlacementFractions savedPlacement = PlacementFractions.Unknown;
        private bool placementApplied;
        private AchievementTableEntry achievement;
        private int? objectiveIndex;
        private string chipSignature = string.Empty;
        private bool disposed;
        private FlowPanel contentPanel;
        private Label pinLabel;
        private bool isPinned;
        // The status the content was last built with: a change rebuilds it, an unchanged Ok doesn't.
        private AchievementApiStatus builtApiStatus;
        // What the "Next" line just built leads to when that's the pooled unlabelled entry (no step selected), the only
        // case where "Stop guiding" drops what the line shows. None otherwise.
        private RouteKind nextLineUntagged;

        // 0.33.2: the steps' tiles, and what the player was at when their tooltips were written: it changes as they move.
        private readonly List<(int Index, Panel Chip, Label Number)> chips = new List<(int, Panel, Label)>();
        private RouteKind chipsHere;
        private string chipsDroppedHere = string.Empty;
        private (Checkbox Box, bool Ticked) tickBox;
        private Label nextLabel;
        private int? nextLineBitIndex;
        private double nextRefreshAccumulator;
        private const double NextRefreshIntervalSeconds = 1.0;

        public InspectorWindow(
            ContentsManager contentsManager,
            IAchievementService achievementService,
            IWikiSubpageDataService wikiSubpageDataService,
            IBitAlignmentService bitAlignmentService,
            IHuntService huntService,
            INearestObjectiveService nearestObjectiveService,
            IDismissedPinService dismissedPinService,
            ICurrentMapService currentMapService,
            IFormattedLabelHtmlService formattedLabelHtmlService,
            IExternalImageService externalImageService,
            IAchievementTrackerService achievementTrackerService,
            IObjectiveHintService objectiveHintService,
            ITextureService textureService,
            IInspectorWindowManager manager,
            bool isDefault,
            Blish_HUD.Settings.SettingEntry<TextSizeStep> textSizeSetting = null,
            IPersistenceService persistenceService = null,
            Action placementSettled = null,
            Blish_HUD.Settings.SettingEntry<bool> overlayMode = null,
            Blish_HUD.Settings.SettingEntry<int> overlayOpacity = null,
            Blish_HUD.Settings.SettingEntry<WindowBackgroundStyle> backgroundStyle = null,
            Blish_HUD.Settings.SettingEntry<WindowHeightMode> heightMode = null,
            IRoutePartsService routeParts = null,
            CharacterSwitchService characterSwitchService = null,
            AchievementBadges badges = null,
            PlayerActions playerActions = null)
        {
            this.playerActions = playerActions;
            this.badges = badges;
            this.characterSwitchService = characterSwitchService;
            this.trackMenu = new TrackMenu(characterSwitchService);
            this.routeParts = routeParts;
            this.createdAsDefault = isDefault;
            this.backgroundStyle = backgroundStyle;
            this.heightMode = heightMode;
            this.overlayMode = overlayMode;
            this.overlayOpacity = overlayOpacity;
            this.achievementService = achievementService;
            this.wikiSubpageDataService = wikiSubpageDataService;
            this.bitAlignmentService = bitAlignmentService;
            this.huntService = huntService;
            this.huntService.RevealsChanged += this.QueueRoutePartsSync;
            this.routeParts.Changed += this.QueueRoutePartsSync;
            this.nearestObjectiveService = nearestObjectiveService;
            this.dismissedPinService = dismissedPinService;
            this.currentMapService = currentMapService;
            this.formattedLabelHtmlService = formattedLabelHtmlService;
            this.externalImageService = externalImageService;
            this.achievementTrackerService = achievementTrackerService;
            this.manager = manager;
            this.objectiveHintService = objectiveHintService;
            this.textureService = textureService;

            this.textSizeSetting = textSizeSetting;
            this.textStep = TextSize.Normalize(textSizeSetting?.Value ?? TextSize.InspectorDefault);

            // 0.12.4: the main Wisp window's panel texture and regions, so the two look alike. If the asset isn't
            // available the old flat body is painted instead (PaintBeforeChildren).
            this.background = AsyncTexture2D.FromAssetId(BackgroundAssetId);
            this.ConstructWindow(this.background, BackgroundRegion, ContentRegionOnBackground);

            // 0.12.16: Blish puts the content region 40 px under the title bar (WindowTopLayout); move it up to just under.
            // The window keeps its outer size, so the content gets the 38 px.
            var blishRegion = this.ContentRegion;
            var flushed = WindowTopLayout.Flush(blishRegion.Y, blishRegion.Height);
            this.ContentRegion = new Rectangle(blishRegion.X, flushed.Y, blishRegion.Width, flushed.Height);
            this.Size = new Point(ContentWidth + BackgroundRegion.Width - ContentRegionOnBackground.Width, this.FixedHeight);
            this.blankBackground = contentsManager.GetTexture("window_blank.png");
            this.ApplyBackgroundStyle();

            // Only the default (unpinned) instance remembers where it was. 0.12.4: that is saved by
            // PlacementTracker (fractions of the screen, clamped on-screen) like the Target List, not by Blish's
            // SavesPosition; pinned copies don't save. Nothing saved yet keeps Blish's default placement.
            if (isDefault && persistenceService != null)
            {
                this.Id = "wisp_inspector";
                this.placement = new PlacementTracker(this, true, new Point(0, 0), new Point(0, 0), f =>
                {
                    persistenceService.SetWindowPlacement(WindowIds.Inspector, f);
                    placementSettled?.Invoke();
                })
                {
                    HeightFollowsContent = () => this.IsFit,
                };
                var saved = persistenceService.Get();
                this.savedPlacement = new PlacementFractions(saved.InspectorXFraction, saved.InspectorYFraction, saved.InspectorWidthFraction, saved.InspectorHeightFraction);
            }

            if (this.textSizeSetting != null)
            {
                this.textSizeSetting.SettingChanged += this.TextSize_SettingChanged;
            }

            if (this.overlayMode != null)
            {
                this.overlayMode.SettingChanged += this.Overlay_SettingChanged;
            }

            if (this.backgroundStyle != null)
            {
                this.backgroundStyle.SettingChanged += this.Background_SettingChanged;
            }

            if (this.heightMode != null)
            {
                this.heightMode.SettingChanged += this.HeightMode_SettingChanged;
            }

            if (this.overlayOpacity != null)
            {
                this.overlayOpacity.SettingChanged += this.Overlay_SettingChanged;
            }

            this.overlayGlyphTexture = contentsManager.GetTexture(IconStyle.OverlayFile);
            this.clearIconTexture = contentsManager.GetTexture(IconStyle.ClearFile);
            this.Emblem = contentsManager.GetTexture("achievement_icon.png");
            // Load-test 2026-09-13: the achievement/objective name here as well as directly under the
            // title bar was redundant, and at the native title font (32px, confirmed against Blish v1.3.0
            // source) it overran the close button before the name even got interesting -- a fixed label
            // says what the window is instead.
            // 0.12.6: Blish's title can't be resized, so it is left blank and drawn in PaintAfterChildren at a size
            // from the Inspector text size (body + 4), keeping the emblem, close button and drag area.
            this.Title = string.Empty;

            // 0.12.12: dormant. The label is built (so TogglePin and the restyle code stay valid) but never shown
            // while PinLabelEnabled is false, so it is neither visible nor clickable.
            this.pinLabel = new Label
            {
                Parent = this,
                Text = "Pin",
                Font = this.BodyFont,
                Width = this.S(48),
                Height = this.S(16),
                HorizontalAlignment = HorizontalAlignment.Right,
                Location = new Point(this.ContentRegion.Width - this.S(48) - 4, 2),
                BasicTooltipText = "Freeze this Inspector and open a fresh one on the next click",
                Visible = false,
            };

            UiStyle.ApplyShadow(this.pinLabel, UiStyle.TextSecondary);

            this.pinLabel.Click += (s, e) => this.TogglePin();
            this.MakeHoverable(this.pinLabel, () => this.isPinned ? UiStyle.NearDone : UiStyle.TextSecondary);

            this.achievementService.PlayerAchievementsLoaded += this.AchievementService_DataOrStatusChanged;
            this.achievementService.ApiStatusChanged += this.AchievementService_DataOrStatusChanged;
            this.bitAlignmentService.RecordsFetched += this.AchievementService_DataOrStatusChanged;
            this.badges.Changed += this.AchievementService_DataOrStatusChanged;
            this.dismissedPinService.Changed += this.AchievementService_DataOrStatusChanged;
            this.achievementTrackerService.AchievementTracked += this.Tracker_Changed;
            this.achievementTrackerService.AchievementUntracked += this.Tracker_Changed;
        }

        public bool Disposed => this.disposed;

        private bool IsOverlay => this.overlayMode != null && this.overlayMode.Value;

        private void Overlay_SettingChanged(object sender, ValueChangedEventArgs<bool> e)
        {
            this.Invalidate();
            this.FitNow();
        }

        private bool UseTexture => this.backgroundStyle is null || this.backgroundStyle.Value == WindowBackgroundStyle.Textured;

        // The fixed height the window had before 0.12.8 (content area plus the panel's frame).
        private int FixedHeight => ContentHeight + BackgroundRegion.Bottom - ContentRegionOnBackground.Bottom;

        private bool IsFit => this.heightMode != null && this.heightMode.Value == WindowHeightMode.FitToContent;

        // Same window regions either way, so switching never moves the content; only what paints the body changes.
        private void ApplyBackgroundStyle()
        {
            this.WindowBackground = this.UseTexture ? this.background : this.blankBackground;
            this.Invalidate();
        }

        private void Background_SettingChanged(object sender, ValueChangedEventArgs<WindowBackgroundStyle> e)
        {
            if (!this.disposed)
            {
                this.ApplyBackgroundStyle();
            }
        }

        private void HeightMode_SettingChanged(object sender, ValueChangedEventArgs<WindowHeightMode> e)
        {
            if (this.disposed)
            {
                return;
            }

            if (this.IsFit)
            {
                this.FitNow();
            }
            else
            {
                if (this.contentPanel != null)
                {
                    this.contentPanel.CanScroll = true;
                }

                this.SetHeight(this.FixedHeight);
            }
        }

        // The height the content wants: the flow's children stacked with its padding, measured from their sizes (not
        // their positions) so a scrolled panel measures the same.
        private int MeasureContentHeight()
        {
            if (this.contentPanel is null)
            {
                return MinFitContentHeight;
            }

            return Math.Max(MinFitContentHeight, this.RawContentHeight() + WindowFit.SafetyMargin(this.S(16)));
        }

        private int RawContentHeight()
        {
            var padding = this.contentPanel.ControlPadding;
            var outer = this.contentPanel.OuterControlPadding;
            return WindowFit.StackHeight(this.contentPanel.Children.Where(c => c.Visible).Select(c => c.Height), (int)padding.Y, (int)outer.Y);
        }

        // Asks for a fit on the next frames (coalesced); called when the content's size may have changed.
        private void RequestFit() => this.fitFramesPending = 3;

        private void Content_ChildAdded(object sender, ChildChangedEventArgs e)
        {
            e.ChangedChild.Resized += this.ContentChild_Changed;
            e.ChangedChild.Shown += this.ContentChild_Changed;
            e.ChangedChild.Hidden += this.ContentChild_Changed;
            this.RequestFit();
        }

        private void Content_ChildRemoved(object sender, ChildChangedEventArgs e)
        {
            e.ChangedChild.Resized -= this.ContentChild_Changed;
            e.ChangedChild.Shown -= this.ContentChild_Changed;
            e.ChangedChild.Hidden -= this.ContentChild_Changed;
            this.RequestFit();
        }

        private void ContentChild_Changed(object sender, EventArgs e) => this.RequestFit();

        // Fit mode: the height follows the content, clamped between a minimum and 85% of the screen, the top edge kept.
        private void FitNow()
        {
            if (this.disposed || !this.IsFit)
            {
                return;
            }

            var screen = GameService.Graphics.SpriteScreen.Size;

            if (!WindowPlacement.IsUsableScreen(screen.X, screen.Y))
            {
                return;
            }

            var frame = this.Size.Y - this.ContentRegion.Height;
            var target = WindowFit.FitHeight(this.MeasureContentHeight(), frame, frame + MinFitContentHeight, screen.Y);
            this.SetHeight(target);

            // The scroll bar only when the content really is taller than the room the window can give it (the screen
            // cap), so it never flashes while the window is about to grow.
            if (this.contentPanel != null)
            {
                this.contentPanel.CanScroll = WindowFit.NeedsScroll(this.RawContentHeight(), target - frame);
            }
        }

        // Our own height change: not the user moving or resizing the window, so it is never saved as theirs. The top
        // edge stays unless the window would run off the bottom of the screen.
        private void SetHeight(int height)
        {
            if (height == this.Size.Y)
            {
                return;
            }

            var screen = GameService.Graphics.SpriteScreen.Size;

            void Change()
            {
                this.Size = new Point(this.Size.X, height);

                if (WindowPlacement.IsUsableScreen(screen.X, screen.Y))
                {
                    var top = WindowFit.ClampTop(this.Location.Y, height, screen.Y);

                    if (top != this.Location.Y)
                    {
                        this.Location = new Point(this.Location.X, top);
                    }
                }
            }

            if (this.placement != null)
            {
                this.placement.RunAsOwnChange(Change);
            }
            else
            {
                Change();
            }
        }

        private void Overlay_SettingChanged(object sender, ValueChangedEventArgs<int> e) => this.Invalidate();

        public override void PaintAfterChildren(SpriteBatch spriteBatch, Rectangle bounds)
        {
            base.PaintAfterChildren(spriteBatch, bounds);

            // The title bar is Blish's (it clips child controls to the content area), so the title and the overlay
            // glyph are painted here and the glyph is hit-tested in OnLeftMouseButtonReleased. Kept in overlay mode.
            WindowChrome.DrawTitle(spriteBatch, this, TitleText, this.textStep, WindowChrome.InspectorTitleReserve);

            if (this.overlayMode != null && this.overlayGlyphTexture != null)
            {
                spriteBatch.DrawOnCtrl(this, this.overlayGlyphTexture, WindowChrome.OverlayGlyphRect(this.Width), this.IsOverlay ? Color.White : Color.White * 0.8f);
            }

            var help = WindowChrome.InspectorHelpRect(this.Width);
            WindowChrome.DrawLetter(spriteBatch, this, HelpText.ButtonText, help, this.MouseOver && help.Contains(this.RelativeMousePosition));

            if (this.clearVisible)
            {
                var rect = WindowChrome.InspectorClearRect(this.Width);
                var over = this.MouseOver && rect.Contains(this.RelativeMousePosition);

                if (this.clearIconTexture != null)
                {
                    spriteBatch.DrawOnCtrl(this, this.clearIconTexture, rect, over ? Color.White : Color.White * 0.8f);
                }
                else
                {
                    // Fallback if the icon did not load: a plain text glyph.
                    spriteBatch.DrawStringOnCtrl(this, "x", Blish_HUD.GameService.Content.DefaultFont18, rect, over ? Color.White : new Color(255, 214, 110), false, true, 1, HorizontalAlignment.Center, VerticalAlignment.Middle);
                }
            }
        }

        protected override void OnMouseMoved(Blish_HUD.Input.MouseEventArgs e)
        {
            base.OnMouseMoved(e);

            this.BasicTooltipText = this.clearVisible && WindowChrome.InspectorClearRect(this.Width).Contains(this.RelativeMousePosition)
                ? ClearTooltip
                : WindowChrome.InspectorHelpRect(this.Width).Contains(this.RelativeMousePosition) ? HelpText.For(HelpTopic.Inspector).Tooltip : null;
        }

        protected override void OnMouseLeft(Blish_HUD.Input.MouseEventArgs e)
        {
            base.OnMouseLeft(e);
            this.BasicTooltipText = null;
        }

        public const string ClearTooltip = "Clear: stop showing this item";

        protected override void OnLeftMouseButtonReleased(Blish_HUD.Input.MouseEventArgs e)
        {
            base.OnLeftMouseButtonReleased(e);

            if (this.overlayMode != null && WindowChrome.OverlayGlyphRect(this.Width).Contains(this.RelativeMousePosition))
            {
                this.overlayMode.Value = !this.overlayMode.Value;
            }
            else if (this.clearVisible && WindowChrome.InspectorClearRect(this.Width).Contains(this.RelativeMousePosition))
            {
                this.manager.ClearDefault(this);
            }
            else if (WindowChrome.InspectorHelpRect(this.Width).Contains(this.RelativeMousePosition))
            {
                HelpWindow.Toggle(HelpTopic.Inspector, this);
            }
        }

        public override void PaintBeforeChildren(SpriteBatch spriteBatch, Rectangle bounds)
        {
            // Overlay mode: no panel texture and no body, only the optional backdrop, so the text floats over the game.
            if (this.IsOverlay)
            {
                WindowChrome.PaintOverlayBackdrop(spriteBatch, this, this.overlayOpacity?.Value ?? 0);
                return;
            }

            // The panel texture paints the body; the flat body is painted when Black is chosen, or if the texture never arrives.
            if (!this.UseTexture || this.background is null || !this.background.HasTexture)
            {
                WindowBodyPainter.PaintBody(spriteBatch, this, WindowBodyPainter.BodyRegion(this), showLeftAccent: false);
            }

            base.PaintBeforeChildren(spriteBatch, bounds);
        }

        // The stored placement is applied (and tracking starts) on the first Show, after Blish has placed the
        // window, so nothing Blish does while showing it can override the saved spot or be saved as the user's.
        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);

            if (this.placement != null && !this.placementApplied)
            {
                this.placementApplied = true;
                this.placement.Apply(this.savedPlacement);
            }
        }

        protected override void OnMoved(Blish_HUD.Controls.MovedEventArgs e)
        {
            base.OnMoved(e);
            this.placement?.NoteChanged();
        }

        protected override void OnResized(Blish_HUD.Controls.ResizedEventArgs e)
        {
            base.OnResized(e);

            if (this.contentPanel != null)
            {
                this.contentPanel.Size = new Point(this.ContentRegion.Width, this.ContentRegion.Height);

                // The lines were built (and their text trimmed) for the width at that time; a new width rebuilds them
                // once the drag has settled.
                if (this.achievement != null && this.builtContentWidth != 0 && this.ContentRegion.Width != this.builtContentWidth)
                {
                    this.widthSettleSeconds = 0;
                }
            }

            this.RequestFit();
            this.placement?.NoteChanged();
        }

        // Save a pending move now: the manager calls this when the window is closed.
        public void FlushPlacement() => this.placement?.Flush();

        private BitmapFont BodyFont => UiStyle.BodyFontFor(this.textStep);

        private BitmapFont SectionFont => UiStyle.SectionFontFor(this.textStep);

        private BitmapFont NumeralFont => UiStyle.NumeralFontFor(this.textStep);

        // A 14 px-body measurement scaled to the chosen text size.
        private int S(int px) => TextSize.Scale(px, this.textStep);

        // Live: the content is rebuilt with the new font and line heights; the dormant Pin label restyled.
        private void TextSize_SettingChanged(object sender, ValueChangedEventArgs<TextSizeStep> e)
        {
            var step = TextSize.Normalize(e.NewValue);

            if (step == this.textStep || this.disposed)
            {
                return;
            }

            this.textStep = step;
            this.Invalidate(); // the title is drawn at a size from the step
            this.pinLabel.Font = this.BodyFont;
            this.pinLabel.Height = this.S(16);
            this.pinLabel.Width = this.S(48);
            this.pinLabel.Location = new Point(this.ContentRegion.Width - this.S(48) - 4, 2);

            if (this.contentPanel != null)
            {
                this.RebuildContent();
            }
        }

        // 0.12.11: the (now dormant) Pin label lights up under the mouse so it reads as clickable.
        private void MakeHoverable(Label label, Func<Color> normal)
        {
            label.MouseEntered += (s, e) => UiStyle.ApplyShadow(label, UiStyle.Accent);
            label.MouseLeft += (s, e) => UiStyle.ApplyShadow(label, normal());
        }

        private void TogglePin()
        {
            this.isPinned = !this.isPinned;

            if (this.isPinned)
            {
                // A pinned copy stays where it is and no longer saves a position.
                this.placement?.Stop();
            }

            this.pinLabel.Text = this.isPinned ? "Pinned" : "Pin";
            this.leftDefault |= this.isPinned;
            this.UpdateClearVisibility();
            UiStyle.ApplyShadow(this.pinLabel, this.isPinned ? UiStyle.NearDone : UiStyle.TextSecondary);

            if (this.isPinned)
            {
                this.manager.NotifyPinned(this);
            }
        }

        // 0.12.10: nothing selected. The Inspector can always be opened; it then says how to fill it.
        public const string PlaceholderText = "Select a target in the Target List to see its details here.";

        public bool IsEmpty => this.achievement is null;

        // Pinned now, or pinned once and since unpinned (either way no longer the manager's default window).
        public bool IsPinned => this.leftDefault;

        private void UpdateClearVisibility()
        {
            var visible = InspectorSelection.ClearVisible(this.achievement != null, this.createdAsDefault, this.leftDefault);

            this.clearVisible = visible;
            this.Invalidate();
        }

        public void ShowPlaceholder()
        {
            this.achievement = null;
            this.objectiveIndex = null;
            this.RebuildContent();
        }

        public void SetAchievement(AchievementTableEntry achievement)
        {
            this.achievement = achievement;
            this.objectiveIndex = null;
            this.RebuildContent();
        }

        public void SetObjective(AchievementTableEntry achievement, int index)
        {
            this.achievement = achievement;
            this.objectiveIndex = index;
            this.RebuildContent();
        }

        // New API data and API status changes arrive on a background thread. The chips, the Next line
        // and the status line are only built when the content is, so without this a step the API just
        // confirmed stayed "ticked by you" until the next click. Rebuild only when a chip's state or the
        // API status actually changed, so the scroll position isn't reset by every poll. One handler for
        // both events, so a poll that changes both rebuilds once. Also for achievement records that come in later: they say how
        // many steps a finished achievement needed.
        private void AchievementService_DataOrStatusChanged()
        {
            GameService.Overlay.QueueMainThreadUpdate(gameTime =>
            {
                if (this.disposed || this.achievement is null)
                {
                    return;
                }

                if (this.achievementService.ApiStatus == this.builtApiStatus && this.chipSignature == this.ComputeSignature())
                {
                    return;
                }

                this.RebuildContent();
            });
        }

        private void Tracker_Changed(int achievementId)
            => GameService.Overlay.QueueMainThreadUpdate(gameTime => this.SyncChildEye(achievementId));

        private void SyncChildEye(int achievementId)
        {
            if (this.disposed || !this.childEyes.TryGetValue(achievementId, out var eye))
            {
                return;
            }

            var where = this.characterSwitchService.Where(achievementId);
            eye.Texture = this.textureService.GetRefTexture(where == TrackedOn.Nothing ? IconStyle.EyeOffFile : IconStyle.EyeOnFile);
            eye.BasicTooltipText = where == TrackedOn.AllCharacters ? "Drop this for all characters" : where == TrackedOn.ThisCharacter ? "Drop this" : "Target this";
        }

        // Everything a progress poll can change in the built content.
        private string ComputeSignature()
        {
            if (this.achievement is null)
            {
                return string.Empty;
            }

            var meta = this.objectiveIndex.HasValue ? null : this.objectiveHintService.Meta(this.achievement);
            var children = meta is null
                ? string.Empty
                : string.Join(",", meta.Children.Select(c => $"{c.Achievement.Id}:{c.Done}:{this.ChildProgressText(c.Achievement, c.Done)}"));

            return this.ComputeChipSignature() + "|" + children + "|" + this.badges.Of(this.achievement.Id).Shown.Count;
        }

        private string ChildProgressText(AchievementTableEntry child, bool done)
            => done ? "Done" : AchievementProgress.Get(this.achievementService, child).Text ?? string.Empty;

        private string ComputeChipSignature()
        {
            if (this.achievement is null)
            {
                return string.Empty;
            }

            // Done too: it changes what a gray step's tooltip and the tick box offer.
            return string.Concat(Enumerable.Range(0, this.GetEntries().Count).Select(i => (int)this.GetChipState(i))) + (this.IsAchievementDone() ? "d" : string.Empty)
                + "/" + this.BarSignature() + "/" + this.dismissedPinService.Count(this.achievement.Id);
        }

        private string BarSignature()
            => string.Join(",", Enumerable.Range(0, this.GetEntries().Count).Where(this.HasBar));

        protected override void DisposeControl()
        {
            this.syncRouteParts = null;
            this.huntService.RevealsChanged -= this.QueueRoutePartsSync;
            this.routeParts.Changed -= this.QueueRoutePartsSync;
            this.disposed = true;
            this.placement?.Stop();

            if (this.textSizeSetting != null)
            {
                this.textSizeSetting.SettingChanged -= this.TextSize_SettingChanged;
            }

            if (this.overlayMode != null)
            {
                this.overlayMode.SettingChanged -= this.Overlay_SettingChanged;
            }

            if (this.backgroundStyle != null)
            {
                this.backgroundStyle.SettingChanged -= this.Background_SettingChanged;
            }

            if (this.heightMode != null)
            {
                this.heightMode.SettingChanged -= this.HeightMode_SettingChanged;
            }

            if (this.overlayOpacity != null)
            {
                this.overlayOpacity.SettingChanged -= this.Overlay_SettingChanged;
            }

            this.achievementService.PlayerAchievementsLoaded -= this.AchievementService_DataOrStatusChanged;
            this.achievementService.ApiStatusChanged -= this.AchievementService_DataOrStatusChanged;
            this.bitAlignmentService.RecordsFetched -= this.AchievementService_DataOrStatusChanged;
            this.badges.Changed -= this.AchievementService_DataOrStatusChanged;
            this.dismissedPinService.Changed -= this.AchievementService_DataOrStatusChanged;
            this.achievementTrackerService.AchievementTracked -= this.Tracker_Changed;
            this.achievementTrackerService.AchievementUntracked -= this.Tracker_Changed;
            this.trackMenu.Dispose();
            base.DisposeControl();
        }

        private void RebuildContent()
        {
            this.chipSignature = this.ComputeSignature();
            this.chips.Clear();
            this.tickBox = default;
            this.childEyes.Clear();
            this.contentPanel?.Dispose();
            this.builtApiStatus = this.achievementService.ApiStatus;

            this.contentPanel = new FlowPanel
            {
                Parent = this,
                Width = this.ContentRegion.Width,
                Height = this.ContentRegion.Height,
                FlowDirection = ControlFlowDirection.SingleTopToBottom,
                ControlPadding = new Vector2(0, 8),
                OuterControlPadding = new Vector2(WindowTopLayout.InspectorTextPadX, ContentVerticalInset),
                CanScroll = true,
            };

            // The content panel covers the whole content area and is created after the Pin label, so it would sit on
            // top of it and take its clicks (0.12.11). Clear is no longer a label: it is painted in the title bar,
            // outside the content area, and hit-tested by the window.
            this.pinLabel.ZIndex = this.contentPanel.ZIndex + 10;

            this.builtContentWidth = this.ContentRegion.Width;
            this.widthSettleSeconds = -1;
            this.contentPanel.ChildAdded += this.Content_ChildAdded;
            this.contentPanel.ChildRemoved += this.Content_ChildRemoved;

            // Clear only means something while there is something shown. Pin is dormant (see PinLabelEnabled).
            var hasContent = this.achievement != null;
            this.pinLabel.Visible = PinLabelEnabled && (hasContent || this.isPinned);
            this.UpdateClearVisibility();
            UiStyle.ApplyShadow(this.pinLabel, this.isPinned ? UiStyle.NearDone : UiStyle.TextSecondary);

            if (!hasContent)
            {
                this.nextLabel = null;
                this.nextLineUntagged = RouteKind.None;
                this.BuildPlaceholder();
            }
            else if (this.objectiveIndex.HasValue)
            {
                this.BuildObjectiveView();
            }
            else
            {
                this.BuildAchievementView();
            }

            this.RequestFit();
            this.FitNow();
        }

        private void BuildPlaceholder()
        {
            var label = new Label
            {
                Parent = this.contentPanel,
                Text = PlaceholderText,
                Font = this.BodyFont,
                WrapText = true,
                AutoSizeHeight = true,
                Width = this.contentPanel.ContentRegion.Width - ContentScrollbarAllowance,
            };

            UiStyle.ApplyShadow(label, UiStyle.TextMuted);
        }

        private void BuildAchievementView()
        {
            var contentWidth = (this.contentPanel.ContentRegion.Width - ContentScrollbarAllowance);

            this.BuildName(contentWidth);

            this.BuildApiStatusLine(contentWidth);
            this.BuildChipRow(null);

            var description = this.achievement.Description;

            if (!string.IsNullOrEmpty(description?.GameText))
            {
                var label = this.formattedLabelHtmlService.CreateLabel(description.GameText, UiStyle.BodyFontSize(this.textStep)).AutoSizeHeight().SetWidth(contentWidth).Wrap().Build();
                label.Parent = this.contentPanel;
            }

            if (!string.IsNullOrEmpty(description?.GameHint))
            {
                var label = this.formattedLabelHtmlService.CreateLabel(description.GameHint, UiStyle.BodyFontSize(this.textStep)).AutoSizeHeight().SetWidth(contentWidth).Wrap().Build();
                label.Parent = this.contentPanel;
            }

            this.BuildNextLine(bitIndex: null);
            this.BuildChildList(contentWidth);
            this.BuildActions(entryLink: null);
        }

        // 1.1.0: with the badges at its right, on its first line.
        private void BuildName(int contentWidth)
        {
            this.badges.LookUp(new[] { this.achievement.Id });
            var mine = this.badges.Of(this.achievement.Id);
            var size = this.S(IconStyle.BadgeSize);
            var badgesWidth = BadgeIcon.RowWidth(mine.Shown.Count, size);

            Container parent = this.contentPanel;

            if (badgesWidth > 0)
            {
                parent = new Panel
                {
                    Parent = this.contentPanel,
                    Width = contentWidth,
                    HeightSizingMode = SizingMode.AutoSize,
                };

                _ = BadgeIcon.Build(parent, mine, this.textureService, new Point(contentWidth - badgesWidth, Math.Max(0, (this.NumeralFont.LineHeight - size) / 2)), size);
            }

            var nameLabel = new Label
            {
                Parent = parent,
                Text = this.achievement.Name.Trim(),
                Font = this.NumeralFont,
                WrapText = true,
                AutoSizeHeight = true,
                Width = contentWidth - (badgesWidth == 0 ? 0 : badgesWidth + UiStyle.Gutter),
            };

            UiStyle.ApplyTextPrimary(nameLabel);
        }

        private void BuildObjectiveView()
        {
            var index = this.objectiveIndex.Value;
            var entries = this.GetEntries();
            var entry = index < entries.Count ? entries[index] : (DisplayName: string.Empty, Link: (string)null);
            var contentWidth = (this.contentPanel.ContentRegion.Width - ContentScrollbarAllowance);

            var breadcrumb = new Label
            {
                Parent = this.contentPanel,
                Text = $"{this.achievement.Name.Trim()} · objective {index + 1} of {entries.Count}",
                Font = this.SectionFont,
                WrapText = true,
                AutoSizeHeight = true,
                Width = contentWidth,
                BasicTooltipText = "Back to the achievement",
            };

            UiStyle.ApplyShadow(breadcrumb, UiStyle.TextSecondary);
            breadcrumb.Click += (s, e) => this.SetAchievement(this.achievement);

            this.BuildApiStatusLine(contentWidth);

            // Load-test 2026-09-13: the objective's text (often a full sentence for TEXT_LIST
            // achievements) sitting above the chip row read as if it belonged to the breadcrumb rather
            // than to a specific chip. Chips first, text below -- same order the achievement view uses
            // (name, then chips, then description).
            this.BuildChipRow(index);

            var nameLabel = new Label
            {
                Parent = this.contentPanel,
                Text = entry.DisplayName ?? string.Empty,
                Font = this.NumeralFont,
                WrapText = true,
                AutoSizeHeight = true,
                Width = contentWidth,
            };

            UiStyle.ApplyTextPrimary(nameLabel);

            var bitIndex = this.bitAlignmentService.MapRowToBit(this.achievement.Id, index);
            var subPage = this.FindSubPage(entry.Link);
            var hasSubPageImage = !string.IsNullOrEmpty(subPage?.ImageUrl);

            if (hasSubPageImage)
            {
                var subPageTexture = this.externalImageService.GetImageFromIndirectLink(subPage.ImageUrl);
                var subPageImage = new ImageSpinner(subPageTexture)
                {
                    Parent = this.contentPanel,
                    Width = contentWidth,
                    Height = ImagePreviewHeight,
                };
                MakeImageExpandable(subPageImage, subPageTexture);
            }
            else
            {
                // Load-test 2026-09-14: a row with no wiki subpage link (like "Mysterious Focus Etching")
                // showed no image at all, which is a real regression against the old ItemDetailWindow --
                // achievement_tables.json carries its own "Map" column with a location screenshot
                // independent of any subpage link, and that window already rendered it
                // (AchievementTableMapEntryFactory). Only a fallback here, not shown alongside a subpage
                // image, to avoid two location pictures stacked for the same objective.
                var mapImagePanel = new FlowPanel
                {
                    Parent = this.contentPanel,
                    Width = contentWidth,
                    HeightSizingMode = SizingMode.AutoSize,
                    FlowDirection = ControlFlowDirection.SingleTopToBottom,
                };
                _ = this.PopulateMapColumnImage(mapImagePanel, this.achievement.Id, index, contentWidth);
            }

            if (!string.IsNullOrEmpty(subPage?.Description))
            {
                var notesLabel = this.formattedLabelHtmlService.CreateLabel(subPage.Description, UiStyle.BodyFontSize(this.textStep)).AutoSizeHeight().SetWidth(contentWidth).Wrap().Build();
                notesLabel.Parent = this.contentPanel;
            }

            // Placeholder created synchronously so it holds its place in the flow -- the wiki Notes
            // column (Phase 47) comes from achievement_tables.json, which is lazy since Phase 46, so
            // filling it in is a real await. Most achievements have no Notes cell at all (coverage is
            // 1,114 of 6,809), so this stays empty and invisible far more often than not.
            var hunterNotesPanel = new FlowPanel
            {
                Parent = this.contentPanel,
                Width = contentWidth,
                HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.SingleTopToBottom,
            };
            _ = this.PopulateHunterNotes(hunterNotesPanel, this.achievement.Id, index, contentWidth);

            this.BuildNextLine(bitIndex);
            this.BuildTickToggle(index, bitIndex);
            this.BuildActions(entry.Link);
        }

        // Fallback for a row with no wiki subpage image (BuildObjectiveView only calls this when
        // hasSubPageImage is false) -- achievement_tables.json's own "Map" column carries a location
        // screenshot independent of any subpage link, the same one the old detail window rendered
        // before Phase 53 retired it. GetAchievementDetailsAsync is a cached
        // Lazy<Task<>>, so awaiting it again here alongside PopulateHunterNotes doesn't re-parse the file.
        //
        // Phase 56 (review item 6): async Task rather than async void, the whole body under one catch, and
        // the control construction on the main thread -- the lazy parse completes on the pool the first
        // time in a session, and an exception after the await in an async void is fatal to the process.
        private async Task PopulateMapColumnImage(FlowPanel container, int achievementId, int rowIndex, int contentWidth)
        {
            try
            {
                var achievementDetails = await this.achievementService.GetAchievementDetailsAsync();

                if (this.achievement?.Id != achievementId || this.objectiveIndex != rowIndex || container.Parent == null)
                {
                    return;
                }

                var table = achievementDetails.FirstOrDefault(t => t.Id == achievementId);

                if (table == null || rowIndex >= table.Entries.Count)
                {
                    return;
                }

                var mapColumnIndex = Array.FindIndex(table.ColumnNames, c => string.Equals(c, "Map", StringComparison.OrdinalIgnoreCase));
                var row = table.Entries[rowIndex];

                if (mapColumnIndex < 0 || mapColumnIndex >= row.Count ||
                    !(row[mapColumnIndex] is CollectionAchievementTableMapEntry mapEntry) ||
                    string.IsNullOrEmpty(mapEntry.ImageLink))
                {
                    return;
                }

                var imageLink = mapEntry.ImageLink;

                GameService.Overlay.QueueMainThreadUpdate(gameTime =>
                {
                    // The view may have moved on while this was queued.
                    if (this.achievement?.Id != achievementId || this.objectiveIndex != rowIndex || container.Parent == null)
                    {
                        return;
                    }

                    var mapTexture = this.externalImageService.GetImageFromIndirectLink(imageLink);
                    var mapImage = new ImageSpinner(mapTexture)
                    {
                        Parent = container,
                        Width = contentWidth,
                        Height = ImagePreviewHeight,
                    };
                    MakeImageExpandable(mapImage, mapTexture);
                });
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Inspector: couldn't add the Map-column fallback image.");
            }
        }

        // ArranPell, 2026-09-14: a click that opens the browser (matching AchievementTableMapEntryFactory's
        // old behaviour for this same image) meant an alt-tab just to see it bigger -- the texture is
        // already the wiki's full-resolution original (GetImageFromIndirectLink resolves through
        // GetDirectImageLink's "File:" page lookup before downloading), just shown small to fit the
        // preview, so there was nothing left to fetch. Toggling height in place keeps this one detail
        // surface instead of adding a pop-out window, consistent with the rest of the Inspector.
        //
        // A fixed expanded height stretched the image instead of showing it bigger (load-test
        // 2026-09-14) -- Image/ImageSpinner fills exactly the Width/Height given, it doesn't preserve
        // the source aspect ratio itself. Width is fixed (the Inspector doesn't resize), so the correct
        // expanded height is whatever keeps the *texture's own* aspect ratio at that width; falls back
        // to a fixed height only if the texture hasn't finished loading yet by the time of the click.
        private static void MakeImageExpandable(Control image, AsyncTexture2D texture)
        {
            var expanded = false;
            image.BasicTooltipText = "Click to expand";

            image.LeftMouseButtonReleased += (s, e) =>
            {
                expanded = !expanded;

                if (!expanded)
                {
                    image.Height = ImagePreviewHeight;
                }
                else
                {
                    var textureWidth = texture.Texture?.Width ?? 0;
                    var textureHeight = texture.Texture?.Height ?? 0;

                    image.Height = textureWidth > 0 && textureHeight > 0
                        ? (int)Math.Round(image.Width * ((float)textureHeight / textureWidth))
                        : ImageExpandedHeight;
                }

                image.BasicTooltipText = expanded ? "Click to shrink" : "Click to expand";
            };
        }

        // Coverage is 1,114 of 6,809 achievements (achievement_tables.json's Notes column, median 89
        // characters of hand-written hunter guidance) -- render nothing rather than an empty box for the
        // rest. Fire-and-forget: the container was already placed in the flow synchronously, so filling
        // it in late doesn't reorder anything, and most calls return at the "no Notes column" check
        // below without ever touching achievement_tables.json at all.
        //
        // Phase 56 (review item 6): async Task, one catch around everything, and the labels built on the
        // main thread -- see PopulateMapColumnImage.
        private async Task PopulateHunterNotes(FlowPanel container, int achievementId, int rowIndex, int contentWidth)
        {
            try
            {
                await this.PopulateHunterNotesCore(container, achievementId, rowIndex, contentWidth);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Inspector: couldn't add the wiki Notes column.");
            }
        }

        private async Task PopulateHunterNotesCore(FlowPanel container, int achievementId, int rowIndex, int contentWidth)
        {
            var achievementDetails = await this.achievementService.GetAchievementDetailsAsync();

            // The view may have moved to a different achievement or objective while this awaited.
            if (this.achievement?.Id != achievementId || this.objectiveIndex != rowIndex || container.Parent == null)
            {
                return;
            }

            var table = achievementDetails.FirstOrDefault(t => t.Id == achievementId);
            if (table == null)
            {
                return;
            }

            var notesColumnIndex = Array.FindIndex(table.ColumnNames, c => string.Equals(c, "Notes", StringComparison.OrdinalIgnoreCase) || string.Equals(c, "Note", StringComparison.OrdinalIgnoreCase));
            if (notesColumnIndex < 0)
            {
                // A column that contains "note" but isn't "Notes"/"Note" is worth knowing about at Debug: if
                // one shows up repeatedly, widen the match above rather than special-casing it.
                foreach (var columnName in table.ColumnNames)
                {
                    if (columnName.IndexOf("note", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Logger.Debug($"Achievement {achievementId} has a column named \"{columnName}\" that the Notes match missed.");
                    }
                }

                return;
            }

            // Both this Inspector's objectiveIndex and achievement_tables.json's row order are wiki row
            // order -- a different axis from the wiki-row-to-API-bit permutation BitAlignmentService
            // exists for (Phase 23). Bounds-check rather than assume they line up for every achievement.
            if (rowIndex >= table.Entries.Count)
            {
                Logger.Debug($"Achievement {achievementId}'s table has {table.Entries.Count} rows, fewer than objective index {rowIndex} -- row indices may not line up for this achievement.");
                return;
            }

            var row = table.Entries[rowIndex];
            if (notesColumnIndex >= row.Count || !(row[notesColumnIndex] is CollectionAchievementTableStringEntry stringEntry) || string.IsNullOrEmpty(stringEntry.Text))
            {
                return;
            }

            var notesHtml = stringEntry.Text;
            var snapshotDate = this.achievementService.AchievementTablesSnapshotDate;

            GameService.Overlay.QueueMainThreadUpdate(gameTime =>
            {
                if (this.achievement?.Id != achievementId || this.objectiveIndex != rowIndex || container.Parent == null)
                {
                    return;
                }

                var headerLabel = new Label
                {
                    Parent = container,
                    Text = $"Hunter notes: wiki data as of {snapshotDate:yyyy-MM-dd}",
                    Font = this.SectionFont,
                    WrapText = true,
                    AutoSizeHeight = true,
                    Width = contentWidth,
                };
                UiStyle.ApplyShadow(headerLabel, UiStyle.TextSecondary);

                // Load-test 2026-09-14: a height cap plus a tooltip for the overflow (two different ways of
                // detecting "did it actually clip") never reliably worked -- Blish's AutoSizeHeight
                // measurement doesn't land on any tick this code can read synchronously. ArranPell's call:
                // drop the cap and let it flow like every other block in this view (the name label, the
                // subpage description above it) -- this.contentPanel is already scrollable (CanScroll =
                // true), so a long note just makes the objective view taller to scroll through, the same
                // as it already does for a long subpage description.
                var notesTextLabel = this.formattedLabelHtmlService.CreateLabel(notesHtml, UiStyle.BodyFontSize(this.textStep))
                    .AutoSizeHeight()
                    .SetWidth(contentWidth)
                    .Wrap()
                    .Build();
                notesTextLabel.Parent = container;
            });
        }

        // Phase 48: a dictionary lookup (the derived file is already keyed by link) instead of a linear
        // scan over ~23,700 subpages on every objective click (DATA-INDEPENDENCE-REVIEW-2026-09-13 §4.6).
        private DerivedSubpage FindSubPage(string link)
        {
            if (string.IsNullOrEmpty(link))
            {
                return null;
            }

            var fullLink = link.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? link : "https://wiki.guildwars2.com" + link;
            return this.wikiSubpageDataService.ByLink.TryGetValue(fullLink, out var subPage) ? subPage : null;
        }

        // Row-number chips -- UI-DESIGN §7's "chips row", shown in both views. Colour is never the only
        // carrier of state: the tooltip says it, and a ticked step's number is brighter than a confirmed one's.
        private void BuildChipRow(int? selectedIndex)
        {
            var entries = this.GetEntries();

            if (entries.Count == 0)
            {
                return;
            }

            var chipsPanel = new FlowPanel
            {
                Parent = this.contentPanel,
                Width = (this.contentPanel.ContentRegion.Width - ContentScrollbarAllowance),
                HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.LeftToRight,
                ControlPadding = new Vector2(3, 3),
            };

            for (var i = 0; i < entries.Count; i++)
            {
                var index = i;
                var state = this.GetChipState(index);
                var selected = selectedIndex == index;

                var (chip, numberLabel) = BuildChip(chipsPanel, index + 1, state, selected, this.BodyFont, this.HasBar(index));
                this.chips.Add((index, chip, numberLabel));

                // Load-test 2026-09-13: clicking the already-selected chip did nothing -- it should go
                // back to the achievement view, same as clicking the breadcrumb.
                void NavigateOrDeselect(object s, Blish_HUD.Input.MouseEventArgs e)
                {
                    if (selected)
                    {
                        this.SetAchievement(this.achievement);
                    }
                    else
                    {
                        this.SetObjective(this.achievement, index);
                    }
                }

                chip.Click += NavigateOrDeselect;
                numberLabel.Click += NavigateOrDeselect;

                chip.RightMouseButtonReleased += (s, e) => this.RightClickStep(index);
                numberLabel.RightMouseButtonReleased += (s, e) => this.RightClickStep(index);
            }

            this.WriteChipTooltips(this.RouteHere(), this.DroppedHere());
        }

        // The unlabelled trail or pin the player is at, for what a right-click on a step does.
        private RouteKind RouteHere()
            => this.achievement is null || this.IsAchievementDone()
                ? RouteKind.None
                : this.nearestObjectiveService.UntaggedHere(this.achievement.Id, this.currentMapService.MapId, GameService.Gw2Mumble.PlayerCharacter.Position);

        private bool HasDropped(int rowIndex)
            => this.nearestObjectiveService.HasDropped(this.achievement.Id, this.bitAlignmentService.MapRowToBit(this.achievement.Id, rowIndex));

        private bool HasBar(int rowIndex)
            => StepProgress.HasBar(this.GetChipState(rowIndex) == ChipState.Confirmed, this.HasDropped(rowIndex));

        // The steps with something dropped for them where the player is.
        private string DroppedHere()
            => string.Join(",", Enumerable.Range(0, this.GetEntries().Count).Where(this.IsAtDropped));

        private bool IsAtDropped(int rowIndex)
            => this.nearestObjectiveService.IsAtDropped(this.achievement.Id, this.currentMapService.MapId, GameService.Gw2Mumble.PlayerCharacter.Position, this.bitAlignmentService.MapRowToBit(this.achievement.Id, rowIndex));

        private void WriteChipTooltips(RouteKind here, string droppedHere)
        {
            this.chipsHere = here;
            this.chipsDroppedHere = droppedHere;
            var done = this.IsAchievementDone();

            foreach (var (index, chip, number) in this.chips)
            {
                var state = this.GetChipState(index);
                var tooltip = StepProgress.Tooltip(
                    done,
                    this.bitAlignmentService.MapRowToBit(this.achievement.Id, index),
                    state == ChipState.Confirmed,
                    state == ChipState.TickedByYou,
                    StepProgress.Reach(state == ChipState.Confirmed, here, this.IsAtDropped(index)),
                    this.HasDropped(index));
                chip.BasicTooltipText = tooltip;
                number.BasicTooltipText = tooltip;
            }

            if (this.tickBox.Box != null)
            {
                this.tickBox.Box.BasicTooltipText = StepProgress.TickBoxTooltip(this.tickBox.Ticked, here);
            }
        }

        // Also for the help window.
        public static (Panel Chip, Label Number) BuildChip(Container parent, int number, ChipState state, bool selected, BitmapFont font, bool bar = false, Point location = default)
        {
            var ring = new Panel
            {
                Parent = parent,
                Location = location,
                Width = ChipRingSize,
                Height = ChipRingSize,
                BackgroundColor = selected ? UiStyle.NearDone : Color.Transparent,
            };

            // 2026-09-13: full-strength green read as neon against the window body, so the fills are muted. 0.33.1: ticked is solid
            // too; its tint came with Blish's panel border, which covers the number at this size.
            var fill = state == ChipState.Confirmed ? UiStyle.StepDone
                : state == ChipState.TickedByYou ? UiStyle.StepTicked
                : (Color)UiStyle.PipTodo;

            var chip = new Panel
            {
                Parent = ring,
                Width = ChipSize,
                Height = ChipSize,
                Location = new Point((ChipRingSize - ChipSize) / 2, (ChipRingSize - ChipSize) / 2),
                BackgroundColor = fill,
            };

            // 0.33.2: confirmed, and the player stopped the guiding to it: both colors. Under the number, which also gets the clicks.
            if (bar)
            {
                _ = new Panel
                {
                    Parent = chip,
                    Width = ChipSize,
                    Height = IconStyle.StepBarHeight,
                    Location = new Point(0, ChipSize - IconStyle.StepBarHeight),
                    BackgroundColor = UiStyle.StepTicked,
                    ZIndex = 0,
                };
            }

            var numberLabel = new Label
            {
                Parent = chip,
                Text = number.ToString(),
                Font = font,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Middle,
                Width = ChipSize,
                Height = ChipSize,
                TextColor = state == ChipState.TickedByYou ? UiStyle.StepTickedText : UiStyle.TextSecondary,
            };

            return (chip, numberLabel);
        }

        private void RightClickStep(int index)
        {
            var id = this.achievement.Id;
            var mapId = this.currentMapService.MapId;
            var player = GameService.Gw2Mumble.PlayerCharacter.Position;
            var bit = this.bitAlignmentService.MapRowToBit(id, index);
            var state = this.GetChipState(index);

            var here = StepProgress.Reach(state == ChipState.Confirmed, this.RouteHere(), this.IsAtDropped(index));

            var click = StepProgress.RightClick(this.IsAchievementDone(), bit, state == ChipState.Confirmed, state == ChipState.TickedByYou, here);

            switch (click)
            {
                case StepProgress.Click.Nothing:
                    return;
                case StepProgress.Click.Drop:
                    _ = this.nearestObjectiveService.DropUntaggedHere(id, mapId, player, bit);
                    break;
                case StepProgress.Click.TickAndDrop:
                    // Something from before the step was open again (a daily's last time) would otherwise be there twice.
                    _ = this.dismissedPinService.UndoStep(id, bit);

                    // First the trail: once the step is done it may not count as left any more, and then there'd be nothing to remember.
                    _ = this.nearestObjectiveService.DropUntaggedHere(id, mapId, player, bit);
                    this.achievementService.ToggleManualCompleteStatus(id, index);
                    break;
                case StepProgress.Click.Tick:
                    this.achievementService.ToggleManualCompleteStatus(id, index);
                    break;
                case StepProgress.Click.Untick:
                    _ = this.dismissedPinService.UndoStep(id, bit);
                    this.achievementService.ToggleManualCompleteStatus(id, index);
                    break;
            }

            this.playerActions?.ClickedStep(click);
            this.RebuildContent();
        }

        public enum ChipState
        {
            NotDone,
            TickedByYou,
            Confirmed,
        }

        private ChipState GetChipState(int rowIndex)
        {
            var bitIndex = this.bitAlignmentService.MapRowToBit(this.achievement.Id, rowIndex);

            var needed = 0;
            var listed = 0;

            if (this.bitAlignmentService.TryGetCachedAchievement(this.achievement.Id, out var apiAchievement))
            {
                needed = apiAchievement.Tiers?.LastOrDefault()?.Count ?? 0;
                listed = apiAchievement.Bits?.Count ?? 0;
            }

            if (this.achievementService.PlayerAchievementsById.TryGetValue(this.achievement.Id, out var playerAchievement)
                && StepProgress.IsConfirmed(playerAchievement.Done, playerAchievement.Bits, bitIndex, needed, listed))
            {
                return ChipState.Confirmed;
            }

            if (bitIndex < 0)
            {
                return ChipState.NotDone;
            }

            // Not API-confirmed but HasFinishedAchievementBit says done -- the only other way that's true
            // is the manual set, since it ORs manual with the API bits (AchievementService). Reads the
            // same reconciled state without IAchievementService needing to expose the raw manual dictionary.
            return this.achievementService.HasFinishedAchievementBit(this.achievement.Id, rowIndex)
                ? ChipState.TickedByYou
                : ChipState.NotDone;
        }

        // The game's word only, without the player's own ticks.
        private bool IsAchievementDone()
            => this.achievementService.PlayerAchievementsById.TryGetValue(this.achievement.Id, out var playerAchievement) && playerAchievement.Done;

        private IReadOnlyList<(string DisplayName, string Link)> GetEntries()
        {
            switch (this.achievement.Description)
            {
                case CollectionDescription collection:
                    return collection.EntryList.Select(e => (e.DisplayName, e.Link)).ToList();
                case ObjectivesDescription objectives:
                    return objectives.EntryList.Select(e => (e.DisplayName, e.Link)).ToList();
                default:
                    return System.Array.Empty<(string, string)>();
            }
        }

        // Without the account's progress every chip looks not done and the NEXT line is left out, so
        // say why rather than leave it looking like a fresh start. Saved progress says that it is. Nothing when progress is in. One
        // line: trimmed to fit, the whole text in the tooltip.
        private void BuildApiStatusLine(int contentWidth)
        {
            var text = AchievementApiStatusText.For(this.builtApiStatus, this.achievementService.HasProgress);

            if (text is null)
            {
                return;
            }

            var label = new Label
            {
                Parent = this.contentPanel,
                Text = StringUtils.TrimNameToWidth(text, contentWidth - 4, this.BodyFont),
                Font = this.BodyFont,
                Height = this.S(16),
                Width = contentWidth,
                BasicTooltipText = text,
            };

            UiStyle.ApplyShadow(label, UiStyle.NearDone);
        }

        // The Next line: a wrapping label refreshed once a second (the nearest step can change as you move).
        private void BuildNextLine(int? bitIndex)
        {
            this.nextLineUntagged = RouteKind.None;
            this.nextLabel = null;
            this.nextLineBitIndex = bitIndex;
            this.nextRefreshAccumulator = 0;

            if (this.achievementService.PlayerAchievements is null
                || this.achievementService.HasFinishedAchievement(this.achievement.Id)
                || (bitIndex.HasValue && this.objectiveHintService.Meta(this.achievement) != null))
            {
                return;
            }

            var contentWidth = (this.contentPanel.ContentRegion.Width - ContentScrollbarAllowance);
            var (text, hasTarget, tooltip) = this.ComputeNextLine(bitIndex);

            this.nextLabel = new Label
            {
                Parent = this.contentPanel,
                Text = text,
                Font = this.BodyFont,
                WrapText = true,
                AutoSizeHeight = true,
                Width = contentWidth,
                BasicTooltipText = tooltip,
            };

            UiStyle.ApplyShadow(this.nextLabel, hasTarget ? UiStyle.TextPrimary : UiStyle.Rank);
        }

        // Sets nextLineUntagged as a side effect; the text and whether there is a target come back.
        private (string Text, bool HasTarget, string Tooltip) ComputeNextLine(int? bitIndex)
        {
            var mapId = this.currentMapService.MapId;
            var player = GameService.Gw2Mumble.PlayerCharacter.Position;
            var nearest = this.nearestObjectiveService.GetRemaining(this.achievement.Id, mapId, player);

            // Phase 56 (review item 21): a wiki row the aligner couldn't resolve comes through as -1, which
            // used to match NearestObjectiveService's pooled untagged-route entry (also Bit = -1) and
            // present the route's nearest breadcrumb as this step. Unknown is unknown.
            var unresolved = bitIndex.HasValue && bitIndex.Value < 0;

            RemainingObjective target = unresolved
                ? null
                : bitIndex.HasValue
                    ? nearest.FirstOrDefault(o => o.Bit == bitIndex.Value)
                    : nearest.FirstOrDefault();

            this.nextLineUntagged = bitIndex.HasValue || target is null || target.Bit >= 0 ? RouteKind.None : target.IsTrail ? RouteKind.Trail : RouteKind.Pin;

            if (unresolved)
            {
                return ("step not identified: this wiki row couldn't be matched to an API step", false, null);
            }

            // A parent achievement says what's left in achievements, whatever pins it has.
            if (target is null || (!bitIndex.HasValue && this.objectiveHintService.Meta(this.achievement) != null))
            {
                this.nextLineUntagged = RouteKind.None;
                var hint = this.objectiveHintService.Describe(this.achievement, mapId, bitIndex);
                return (hint.Text, false, hint.Tooltip);
            }

            return (target.Name, true, null);
        }

        // The Next line follows the nearest step: refresh it in place about once a second. A change in whether
        // it shows an unlabelled pin or trail changes which buttons exist, so that one case rebuilds the content.
        public override void UpdateContainer(GameTime gameTime)
        {
            base.UpdateContainer(gameTime);
            this.placement?.Update(gameTime.ElapsedGameTime.TotalSeconds);

            // Fit mode: content that arrives later (images, notes, wiki text) changes its height without any event, so
            // the height is re-checked a few times a second while the window is showing.
            if (this.widthSettleSeconds >= 0)
            {
                this.widthSettleSeconds += gameTime.ElapsedGameTime.TotalSeconds;

                if (this.widthSettleSeconds >= WidthSettleDelaySeconds)
                {
                    this.widthSettleSeconds = -1;
                    this.RebuildContent();
                }
            }

            if (this.fitFramesPending > 0)
            {
                this.fitFramesPending--;
                this.FitNow();
            }

            if (this.IsFit && this.Visible)
            {
                this.fitAccumulator += gameTime.ElapsedGameTime.TotalSeconds;

                if (this.fitAccumulator >= FitPollSeconds)
                {
                    this.fitAccumulator = 0;
                    this.FitNow();
                }
            }

            if (!this.Visible || (this.nextLabel is null && this.chips.Count == 0))
            {
                return;
            }

            this.nextRefreshAccumulator += gameTime.ElapsedGameTime.TotalSeconds;

            if (this.nextRefreshAccumulator < NextRefreshIntervalSeconds)
            {
                return;
            }

            this.nextRefreshAccumulator = 0;

            if (this.chips.Count > 0)
            {
                var (here, droppedHere) = (this.RouteHere(), this.DroppedHere());

                if (here != this.chipsHere || droppedHere != this.chipsDroppedHere)
                {
                    this.WriteChipTooltips(here, droppedHere);
                }
            }

            if (this.nextLabel is null)
            {
                return;
            }

            var wasUntagged = this.nextLineUntagged;
            var (text, _, tooltip) = this.ComputeNextLine(this.nextLineBitIndex);

            if (wasUntagged != this.nextLineUntagged)
            {
                this.RebuildContent();
                return;
            }

            if (this.nextLabel.Text != text)
            {
                this.nextLabel.Text = text;
            }

            this.nextLabel.BasicTooltipText = tooltip;
        }

        // A parent achievement's children: unfinished first, each with its progress and an eye; a click on
        // the name opens it here.
        private void BuildChildList(int contentWidth)
        {
            var meta = this.objectiveHintService.Meta(this.achievement);

            if (meta is null)
            {
                return;
            }

            var list = new FlowPanel
            {
                Parent = this.contentPanel,
                Width = contentWidth,
                HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.SingleTopToBottom,
                ControlPadding = new Vector2(0, 2),
            };

            foreach (var (child, done) in meta.Children)
            {
                const int eyeSize = IconStyle.StoryEyeSize;
                var progressText = this.ChildProgressText(child, done);
                var progressWidth = RowLayout.ProgressColumnWidth((int)this.BodyFont.MeasureString(progressText).Width, this.S(24), this.S(80));
                var name = child.Name.Trim();
                var nameWidth = RowLayout.NameWidth(contentWidth, progressWidth + eyeSize + 4, 4);

                var row = new Panel { Parent = list, Width = contentWidth, Height = this.S(20) };

                var nameLabel = new Label
                {
                    Parent = row,
                    Text = StringUtils.TrimNameToWidth(name, nameWidth - 4, this.BodyFont),
                    Font = this.BodyFont,
                    Width = nameWidth,
                    Height = this.S(20),
                    BasicTooltipText = $"{name}\nClick to open",
                };

                UiStyle.ApplyShadow(nameLabel, done ? UiStyle.Rank : UiStyle.TextPrimary);
                nameLabel.Click += (s, e) => this.SetAchievement(child);

                var progressLabel = new Label
                {
                    Parent = row,
                    Text = progressText,
                    Font = this.BodyFont,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Location = new Point(contentWidth - eyeSize - 4 - progressWidth, 0),
                    Width = progressWidth,
                    Height = this.S(20),
                };

                UiStyle.ApplyShadow(progressLabel, UiStyle.TextSecondary);

                // A finished achievement has nothing to target unless it is still on the list.
                if (done && !this.achievementTrackerService.IsBeingTracked(child.Id))
                {
                    continue;
                }

                var eye = new Image
                {
                    Parent = row,
                    Location = new Point(contentWidth - eyeSize - 2, 1),
                    Size = new Point(eyeSize, eyeSize),
                };

                this.childEyes[child.Id] = eye;
                this.SyncChildEye(child.Id);

                // It can have moved between the lists since.
                eye.MouseEntered += (s, e) => this.SyncChildEye(child.Id);
                row.RightMouseButtonPressed += (s, e) => this.trackMenu.Show(child.Id);

                eye.Click += (s, e) =>
                {
                    if (this.achievementTrackerService.IsBeingTracked(child.Id))
                    {
                        this.achievementTrackerService.RemoveAchievement(child.Id);
                    }
                    else
                    {
                        this.achievementTrackerService.TrackAchievement(child.Id);
                    }
                };
            }

            if (meta.Children.All(c => c.Done))
            {
                return;
            }

            var trackButton = new StandardButton
            {
                Parent = this.contentPanel,
                Text = "Track unfinished",
                Width = 130,
                Height = 26,
            };

            trackButton.Click += (s, e) =>
            {
                if (this.achievementService.ApiStatus != AchievementApiStatus.Ok)
                {
                    ScreenNotification.ShowNotification("Achievement progress hasn't loaded yet, so nothing was tracked");
                    return;
                }

                var tracked = StoryTracking.TrackUnfinished(
                    meta.Children.Select(c => c.Achievement.Id),
                    id => !this.achievementService.HasFinishedAchievement(id),
                    this.achievementTrackerService);

                ScreenNotification.ShowNotification(StoryTracking.Describe(tracked));
            };
        }

        private void BuildTickToggle(int rowIndex, int bitIndex)
        {
            var state = this.GetChipState(rowIndex);

            if (state == ChipState.Confirmed || !StepProgress.CanTick(this.IsAchievementDone(), bitIndex))
            {
                return;
            }

            var checkbox = new Checkbox
            {
                Parent = this.contentPanel,
                Text = "Ticked by you",
                Checked = state == ChipState.TickedByYou,
                Width = (this.contentPanel.ContentRegion.Width - ContentScrollbarAllowance),
                BasicTooltipText = StepProgress.TickBoxTooltip(state == ChipState.TickedByYou, this.chipsHere),
            };
            this.tickBox = (checkbox, state == ChipState.TickedByYou);

            // The same as a right-click on the step's tile.
            checkbox.CheckedChanged += (s, e) =>
            {
                if (this.GetChipState(rowIndex) == ChipState.Confirmed)
                {
                    this.RebuildContent();
                    return;
                }

                this.RightClickStep(rowIndex);
            };
        }

        // 0.20.1: one button for the route's points and one for its paths, for whichever it has.
        private void BuildRoutePartButtons(Container parent)
        {
            var achievementId = this.achievement.Id;
            var kinds = this.routeParts.Kinds(achievementId);

            foreach (var part in new[] { RouteParts.PointsOnly, RouteParts.PathsOnly }.Where(p => (kinds & p) != 0))
            {
                var name = part == RouteParts.PointsOnly ? "points" : "paths";
                var button = new StandardButton
                {
                    Parent = parent,
                    Width = 95,
                    Height = 26,
                };

                void Sync()
                {
                    var here = this.routeParts.Kinds(achievementId, this.currentMapService.MapId);
                    var lit = (this.routeParts.Lit(achievementId) & part) != 0;
                    button.Text = (lit ? "Hide " : "Show ") + name;
                    button.BasicTooltipText = (this.routeParts.DoneHere(achievementId) & part) != 0
                        ? RoutePartsService.DoneText(name, lit)
                        : $"Shows or hides this route's {name} in Pathing." + ((here & part) == 0 ? $"\nIt has no {name} on this map." : string.Empty);
                }

                Sync();
                this.syncRouteParts += Sync;
                button.Click += (s, e) => this.routeParts.Toggle(achievementId, part);
            }
        }

        // The same route can be switched on a card or in the Target List's menu.
        private void QueueRoutePartsSync()
            => GameService.Overlay.QueueMainThreadUpdate(_ => this.syncRouteParts?.Invoke());

        private void BuildActions(string entryLink)
        {
            var actionsPanel = new FlowPanel
            {
                Parent = this.contentPanel,
                Width = (this.contentPanel.ContentRegion.Width - ContentScrollbarAllowance),
                HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.LeftToRight,
                ControlPadding = new Vector2(4, 4),
            };

            this.syncRouteParts = null;

            // 0.33.3: also with nothing left on this map. Here has no card for it then, and the route may still show in Pathing.
            if (this.huntService.CanPeek)
            {
                this.BuildRoutePartButtons(actionsPanel);
            }

            if (this.nearestObjectiveService.HasAnyObjectives(this.achievement.Id))
            {
                var copyWaypointButton = new StandardButton
                {
                    Parent = actionsPanel,
                    Text = "Copy waypoint",
                    Width = 110,
                    Height = 26,
                };

                copyWaypointButton.Click += (s, e) =>
                {
                    var mapId = this.currentMapService.MapId;
                    var player = GameService.Gw2Mumble.PlayerCharacter.Position;
                    var suggestion = this.nearestObjectiveService.NearestWaypoint(this.achievement.Id, mapId, player);

                    if (suggestion is null)
                    {
                        ScreenNotification.ShowNotification("No waypoint known for this map yet");
                        return;
                    }

                    _ = Blish_HUD.ClipboardUtil.WindowsClipboardService.SetTextAsync(suggestion.Code);
                    this.playerActions?.Did(UsageAction.WaypointCopy);
                    ScreenNotification.ShowNotification(suggestion.Name is null ? "Waypoint copied" : $"Copied {suggestion.Name}");
                };
            }

            var wikiUrl = WikiLink.Url(entryLink ?? this.achievement.Link);

            if (wikiUrl != null)
            {
                var wikiButton = new StandardButton
                {
                    Parent = actionsPanel,
                    Text = "Wiki",
                    Width = 60,
                    Height = 26,
                };

                wikiButton.Click += (s, e) =>
                {
                    _ = System.Diagnostics.Process.Start(wikiUrl);
                    this.playerActions?.OpenedLink(wikiUrl);
                };
            }

            var copyNameButton = new StandardButton
            {
                Parent = actionsPanel,
                Text = "Copy name",
                Width = 90,
                Height = 26,
                BasicTooltipText = "Copies this achievement's name. Paste it into the achievement window's search box to find it.",
            };

            copyNameButton.Click += (s, e) =>
            {
                _ = Blish_HUD.ClipboardUtil.WindowsClipboardService.SetTextAsync(this.achievement.Name.Trim());
                ScreenNotification.ShowNotification("Achievement name copied");
            };

            // Own row, so the pin buttons appearing or going never moves Copy waypoint or Wiki.
            var pinRow = new FlowPanel
            {
                Parent = this.dismissedPinService.Count(this.achievement.Id) > 0 || this.nextLineUntagged != RouteKind.None ? this.contentPanel : null,
                Width = (this.contentPanel.ContentRegion.Width - ContentScrollbarAllowance),
                HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.LeftToRight,
                ControlPadding = new Vector2(4, 4),
            };

            // Untagged pack pins can never be marked done, so this is the manual way to stop the NEAREST
            // line pointing at one the player already finished. 0.33.2: a trail goes as a whole, or the line moves to its next point.
            if (this.nextLineUntagged != RouteKind.None)
            {
                var thing = this.nextLineUntagged == RouteKind.Trail ? "trail" : "pin";
                var stopButton = new StandardButton
                {
                    Parent = pinRow,
                    Text = $"Stop guiding to this {thing}",
                    Width = 180,
                    Height = 26,
                    BasicTooltipText = $"Wisp no longer leads to the {thing} the Next line points at, for this achievement. Saved.",
                };

                stopButton.Click += (s, e) =>
                {
                    var player = GameService.Gw2Mumble.PlayerCharacter.Position;

                    if (this.nearestObjectiveService.DropNearestUntagged(this.achievement.Id, this.currentMapService.MapId, player))
                    {
                        this.RebuildContent();
                    }
                };
            }

            // Also for what a right-click on a step dropped, and whatever is left here.
            var dismissedCount = this.dismissedPinService.Count(this.achievement.Id);

            if (dismissedCount > 0)
            {
                var undoButton = new StandardButton
                {
                    Parent = pinRow,
                    Text = $"Undo ({dismissedCount})",
                    Width = 80,
                    Height = 26,
                    BasicTooltipText = "Brings back the last pin or trail you stopped, for this achievement.",
                };

                undoButton.Click += (s, e) =>
                {
                    _ = this.dismissedPinService.UndoLast(this.achievement.Id);
                    this.RebuildContent();
                };
            }
        }
    }
}
