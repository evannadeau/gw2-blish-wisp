using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Blish_HUD.Modules.Managers;
using Wisp.Interfaces;
using Wisp.Services;
using Wisp.UserInterface;
using Wisp.UserInterface.Controls;
using Wisp.UserInterface.Views;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.UserInterface.Windows
{
    // Replaces the Phase 0-18 Blish HUD overlay tab: current modules own their windows (Pathing,
    // Timers, Event Table...), and the overlay tab was the likely cause of the "Settings icon
    // selected, our content showing" quirk. Built the way Pathing builds its settings window
    // (the Pathing module's PathingModule.cs, ~L119).
    public class AchievementOverviewWindow : TabbedWindow2
    {
        // Phase 42: now the resize *clamp*, not a one-time fixed size -- CanResize lets the user go past
        // either bound by hand, but a script/settings-file value can't push the window off a usable size.
        // WindowBase2's SIDEBAR_WIDTH (46) plus its 3px offset.
        private const int TabSidebarWidth = 49;
        private const int SidebarOverlap = 8;
        private static readonly Point MinWindowSize = new Point(WindowTopLayout.WispMinWindowWidth, 680);
        private static readonly Point MaxWindowSize = new Point(WindowTopLayout.WispMaxWindowWidth, 1100);

        // Slack left around the window so it can't open with its edges off-screen at Module's default
        // (100, 100) location.
        private const int ScreenMarginX = 200;
        private const int ScreenMarginY = 180;

        private bool applyingSizeClamp;
        private readonly IPersistenceService persistenceService;
        private readonly PlacementTracker placement;

        // 0.12.9: the two title-bar buttons that open the Target List and the Inspector.
        private readonly Action openTargetList;
        private readonly IInspectorWindowManager inspectorManager;
        private readonly Texture2D targetListIcon;
        private readonly AsyncTexture2D transparentBackground = new AsyncTexture2D(ContentService.Textures.TransparentPixel);

        // Called when the placement has settled after a move or resize, or the "What's new" note is dismissed; the module saves.
        public Action PlacementSettled { get; set; }

        // 0.12.4: after the module has set the default Location. Saved fractions win; otherwise the (pixel) size
        // chosen in the constructor stands and the window is only pulled fully on-screen.
        public void ApplyStoredPlacement()
        {
            var s = this.persistenceService.Get();
            this.placement.Apply(new PlacementFractions(s.OverviewXFraction, s.OverviewYFraction, s.OverviewWidthFraction, s.OverviewHeightFraction));
        }

        protected override void OnMoved(Blish_HUD.Controls.MovedEventArgs e)
        {
            base.OnMoved(e);
            this.placement?.NoteChanged();
        }

        public override void UpdateContainer(GameTime gameTime)
        {
            base.UpdateContainer(gameTime);
            this.placement?.Update(gameTime.ElapsedGameTime.TotalSeconds);
        }

        // Blish clips child controls out of the title bar, so the buttons are painted here and hit-tested below,
        // the way the Target List's own title-bar glyphs are.
        public override void PaintAfterChildren(SpriteBatch spriteBatch, Rectangle bounds)
        {
            base.PaintAfterChildren(spriteBatch, bounds);

            var m = this.RelativeMousePosition;
            var targetRect = WindowChrome.TargetListButtonRect(this.Width);
            var inspectorRect = WindowChrome.InspectorButtonRect(this.Width);
            var targetOver = this.MouseOver && targetRect.Contains(m);
            var inspectorOver = this.MouseOver && inspectorRect.Contains(m);

            if (this.targetListIcon != null)
            {
                spriteBatch.DrawOnCtrl(this, this.targetListIcon, targetRect, targetOver ? Color.White : Color.White * 0.8f);
            }

            // No stock icon reads as "inspect", so the Inspector button is an "i".
            WindowChrome.DrawLetter(spriteBatch, this, "i", inspectorRect, inspectorOver);

            if (this.Help != null)
            {
                var helpRect = WindowChrome.WispHelpRect(this.Width);
                WindowChrome.DrawLetter(spriteBatch, this, HelpText.ButtonText, helpRect, this.MouseOver && helpRect.Contains(m));
            }
        }

        protected override void OnMouseMoved(Blish_HUD.Input.MouseEventArgs e)
        {
            base.OnMouseMoved(e);

            var m = this.RelativeMousePosition;
            this.BasicTooltipText = WindowChrome.TargetListButtonRect(this.Width).Contains(m)
                ? "Target List"
                : WindowChrome.InspectorButtonRect(this.Width).Contains(m) ? "Inspector"
                : this.Help is HelpTopic help && WindowChrome.WispHelpRect(this.Width).Contains(m) ? HelpText.For(help).Tooltip : null;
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
            if (WindowChrome.TargetListButtonRect(this.Width).Contains(m))
            {
                this.openTargetList?.Invoke();
            }
            else if (WindowChrome.InspectorButtonRect(this.Width).Contains(m))
            {
                InspectorOpener.Open(this.inspectorManager);
            }
            else if (this.Help is HelpTopic help && WindowChrome.WispHelpRect(this.Width).Contains(m))
            {
                HelpWindow.Toggle(help, this);
            }
        }

        protected override void DisposeControl()
        {
            this.placement?.Stop();
            base.DisposeControl();
        }
        private readonly Tab settingsTab;
        private readonly Tab achievementsTabRef;
        private readonly Tab hereTabRef;
        private readonly Tab storyTabRef;
        private readonly Tab closestTabRef;
        private readonly UsageStats usage;
        private readonly PlayerActions playerActions;
        private readonly Action seeWhatsSent;

        // 0.31.0: the name of the tab on the screen (MainWindowTabs), or null while the window is closed.
        public string ShownTab
            => !this.Visible ? null
                : this.SelectedTab == this.storyTabRef ? MainWindowTabs.Story
                : this.SelectedTab == this.hereTabRef ? MainWindowTabs.Here
                : this.SelectedTab == this.closestTabRef ? MainWindowTabs.ClosestToDone
                : this.SelectedTab == this.achievementsTabRef ? MainWindowTabs.AllAchievements
                : this.SelectedTab == this.settingsTab ? MainWindowTabs.Settings
                : null;

        // 0.33.0: what the "?" in the title bar explains, by tab; null on a tab without one.
        private HelpTopic? Help => HelpText.ForTab(this.ShownTab);

        // ShowSettingsTab, ShowStoryTab and ShowHereTab back Blish's Module Settings panel (ModuleSettingsButtons).
        public void ShowStoryTab() { this.SelectedTab = this.storyTabRef; this.Show(); this.BringWindowToFront(); }

        public void ShowHereTab() { this.SelectedTab = this.hereTabRef; this.Show(); this.BringWindowToFront(); }

        public void ShowSettingsTab()
        {
            this.SelectedTab = this.settingsTab;
            this.Show();
            this.BringWindowToFront();
        }

        public AchievementOverviewWindow(
            ContentsManager contentsManager,
            IAchievementItemOverviewFactory achievementItemOverviewFactory,
            IAchievementService achievementService,
            ITextureService textureService,
            IHereService hereService,
            ICurrentMapService currentMapService,
            IAchievementCardFactory achievementCardFactory,
            IHereExclusionService hereExclusionService,
            IAchievementTrackerService achievementTrackerService,
            IPersistenceService persistenceService,
            IStoryService storyService,
            IInspectorWindowManager inspectorWindowManager,
            Blish_HUD.Settings.SettingEntry<int> hereCap,
            Blish_HUD.Settings.SettingEntry<Wisp.Models.StorySortOrder> storySort,
            IBitAlignmentService bitAlignmentService,
            IObjectiveHintService objectiveHintService,
            Action openTrackedWindow,
            Blish_HUD.Settings.SettingCollection moduleSettings,
            IPathingHideService pathingHideService = null,
            PathingProfileService pathingProfileService = null,
            CharacterSwitchService characterSwitchService = null,
            Func<(IReadOnlyList<Wisp.Guide.StatusItem> Items, string Note)> liveWispStatus = null,
            Wisp.Guide.GuideOptions guideOptions = null,
            SupportForm supportForm = null,
            UsageStats usage = null,
            AchievementBadges badges = null,
            BadgeFilterChoice badgeFilter = null,
            PlayerActions playerActions = null)
            : base(
                // Asset 155985: the panel the Target List and the Inspector use too. Pathing ships its own
                // trimmed copy of 156006, with a clean left edge; PaintBeforeChildren trims this one's rough left edge.
                AsyncTexture2D.FromAssetId(155985),
                WindowChrome.PanelBackgroundRegion,
                // 0.12.19: content at x 65 (18 px right of the tab sidebar; 0.12.18: 60); right margin unchanged.
                WindowChrome.ContentRect(WindowTopLayout.WispContentLeft, WindowTopLayout.WispContentRight))
        {
            // 0.12.16: Blish puts the content region 40 px under the title bar (WindowTopLayout); move it up to just under.
            var blishRegion = this.ContentRegion;
            // 0.12.18: to its own top, 13 px under the title bar like its side inset (the other two windows keep 20).
            var flushed = WindowTopLayout.Flush(blishRegion.Y, blishRegion.Height, WindowTopLayout.WispContentTop);
            this.ContentRegion = new Rectangle(blishRegion.X, flushed.Y, blishRegion.Width, flushed.Height);

            // Before the tabs: the first one is shown right away.
            this.usage = usage;
            this.playerActions = playerActions;
            this.seeWhatsSent = () => UsageReportWindow.Open(textureService, usage);

            this.openTargetList = openTrackedWindow;
            this.inspectorManager = inspectorWindowManager;
            this.targetListIcon = contentsManager.GetTexture("track_enabled.png");
            this.Title = "Wisp";
            this.Emblem = contentsManager.GetTexture("achievement_icon.png");
            // 0.12.4: Blish's own SavesPosition is off; the placement is saved by PlacementTracker (fractions of the
            // screen, clamped on-screen) like the Target List's. With nothing saved yet the module's default spot stands.
            this.Id = "wisp_main";
            this.persistenceService = persistenceService;
            this.placement = new PlacementTracker(this, false, MinWindowSize, MaxWindowSize, f =>
            {
                persistenceService.SetWindowPlacement(WindowIds.Overview, f);
                this.PlacementSettled?.Invoke();
            });

            // Phase 42: CardGrid re-lays out in RecalculateLayout, which OnResized triggers -- and the
            // views below size their CardGrid with WidthSizingMode.Fill rather than a fixed pixel Width,
            // so it tracks this window's ContentRegion as it's dragged. Reflow on drag is ArranPell's to
            // confirm; the size clamp and content-height sizing below don't depend on it working.
            this.CanResize = true;

            // 0.12.19: Blish shows a tab's Name only as its sidebar tooltip (TabbedWindow2 copies the hovered tab's Name to
            // the window's tooltip every update; Tab has no tooltip of its own), so each Name is the tooltip: the tab name,
            // then one sentence on what it shows (MainWindowTabs).

            // Padded copy of the Wisp icon so it sits inside the sidebar like the Here and Settings icons.
            var achievementsTab = new Tab(
                contentsManager.GetTexture("achievement_tab_icon.png"),
                this.WithNote(() => new AchievementTrackerView(achievementItemOverviewFactory, achievementService, textureService, badges, badgeFilter, playerActions)),
                MainWindowTabs.Tooltip(MainWindowTabs.AllAchievements));

            // Asset 157123: the icon Pathing uses for its own Map Settings tab.
            var hereTab = new Tab(
                AsyncTexture2D.FromAssetId(157123),
                this.WithNote(() => new HereView(hereService, currentMapService, achievementCardFactory, hereExclusionService, achievementTrackerService, hereCap, objectiveHintService, badges, badgeFilter)),
                MainWindowTabs.Tooltip(MainWindowTabs.Here));

            // 0.8.9: the old "Anywhere" block of Here, as a tab of its own.
            var closestTab = new Tab(
                contentsManager.GetTexture("closest_tab_icon.png"),
                this.WithNote(() => new HereView(hereService, currentMapService, achievementCardFactory, hereExclusionService, achievementTrackerService, hereCap, objectiveHintService, badges, badgeFilter, closestToDone: true)),
                MainWindowTabs.Tooltip(MainWindowTabs.ClosestToDone));

            // 0.2.0: the current character's story progress (read-only groundwork for story-aware
            // suggestions). An open-book glyph.
            var storyTab = new Tab(
                contentsManager.GetTexture("story_tab_icon.png"),
                this.WithNote(() => new StoryView(storyService, achievementService, inspectorWindowManager, achievementTrackerService, textureService, bitAlignmentService, objectiveHintService, storySort, characterSwitchService, playerActions)),
                MainWindowTabs.Tooltip(MainWindowTabs.Story));

            // 0.12.15: ONE Settings tab. 0.12.16: laid out like Blish's own Settings window, a left menu of the groups
            // (SettingGroups) and the selected group's settings on the right. All are views over the one module
            // SettingCollection, so no setting key or stored value moves. Asset 155052: the cog icon (unchecked).
            var groupIcons = new Dictionary<string, AsyncTexture2D>
            {
                [SettingGroups.GuideGroup] = contentsManager.GetTexture("wisp_icon.png"),
                [SettingGroups.TargetListGroup] = contentsManager.GetTexture("track_enabled.png"),
                [SettingGroups.InspectorGroup] = contentsManager.GetTexture("achievement_tab_icon.png"),
                [SettingGroups.GeneralGroup] = AsyncTexture2D.FromAssetId(155052),
                [SettingGroups.HuntEscGroup] = AsyncTexture2D.FromAssetId(157123),
                [SettingGroups.ProfilesGroup] = contentsManager.GetTexture("story_tab_icon.png"),
                [SettingGroups.SupportGroup] = contentsManager.GetTexture("support_tab_icon.png"),
            };

            var settingsTab = new Tab(
                AsyncTexture2D.FromAssetId(155052),
                this.WithNote(() => new SettingEntriesView(
                    moduleSettings.OrderBy(e => SettingGroups.SortKey(e.EntryKey)),
                    g => g != null && groupIcons.TryGetValue(g, out var icon) ? icon : null,
                    (key, width) => key == "GuideStyle" && liveWispStatus != null && guideOptions != null ? new StatusDotsRow(textureService.GetRefTexture("status_dot.png"), liveWispStatus, () => guideOptions.HasNoteRoom, width)
                        : key == "TargetListPerCharacter" ? ProfilesRows(characterSwitchService, achievementTrackerService, achievementService, pathingHideService, pathingProfileService, width)
                        : (Control)null,
                    supportForm,
                    width => usage is null ? null : new UsagePanel(usage, this.seeWhatsSent, width),
                    guideOptions,
                    playerActions)),
                MainWindowTabs.Tooltip(MainWindowTabs.Settings));

            this.Tabs.Add(storyTab);
            this.Tabs.Add(hereTab);
            this.Tabs.Add(closestTab);
            this.Tabs.Add(achievementsTab);
            this.Tabs.Add(settingsTab);

            this.SelectedTab = storyTab;
            this.storyTabRef = storyTab;
            this.settingsTab = settingsTab;
            this.achievementsTabRef = achievementsTab;
            this.hereTabRef = hereTab;
            this.closestTabRef = closestTab;

            var storage = persistenceService.Get();
            var screen = Blish_HUD.GameService.Graphics.SpriteScreen;

            // A saved size (from a previous resize) wins; otherwise the same screen-fraction default as
            // before Phase 42.
            // GW2 theme: the textured background is drawn stretched, so open at its natural size (as Pathing does).
            var defaultSize = new Point(WindowTopLayout.WispDefaultWindowWidth, 691);

            this.Size = storage.OverviewWindowWidth > 0 && storage.OverviewWindowHeight > 0
                ? new Point(
                    MathHelper.Clamp(storage.OverviewWindowWidth, MinWindowSize.X, MaxWindowSize.X),
                    MathHelper.Clamp(storage.OverviewWindowHeight, MinWindowSize.Y, MaxWindowSize.Y))
                : defaultSize;
        }

        // WindowBase2 has no MinSize/MaxSize of its own (verified against Blish v1.3.0 source) -- CanResize's
        // drag handle would otherwise let the window go arbitrarily small or large. Guarded against
        // re-entrancy: setting Size here re-enters OnResized once, which must see applyingSizeClamp and
        // return rather than clamp again.
        protected override void OnResized(Blish_HUD.Controls.ResizedEventArgs e)
        {
            base.OnResized(e);

            if (this.applyingSizeClamp)
            {
                return;
            }

            var clamped = new Point(
                MathHelper.Clamp(this.Size.X, MinWindowSize.X, MaxWindowSize.X),
                MathHelper.Clamp(this.Size.Y, MinWindowSize.Y, MaxWindowSize.Y));

            if (clamped != this.Size)
            {
                this.applyingSizeClamp = true;
                this.Size = clamped;
                this.applyingSizeClamp = false;
            }

            // After the clamp, so the remembered size is the one the window really has.
            this.placement?.NoteChanged();
        }

        // 0.15.4: Blish draws the panel art past the window's left edge, where the art is rough, and doesn't clip it. So the
        // art is drawn here from the window's edge on, and Blish draws a transparent pixel in its place; its sidebar and
        // title bar go on top as before. The art is put back right after, since TabbedWindow2 paints the selected tab
        // with it (PaintAfterChildren).
        public override void PaintBeforeChildren(SpriteBatch spriteBatch, Rectangle bounds)
        {
            var panel = this.WindowBackground;
            var dest = this.BackgroundDestinationBounds;
            var clip = PanelRegions.ClipLeft(dest.X, dest.Width, panel.Width);
            spriteBatch.DrawOnCtrl(
                this,
                panel,
                new Rectangle(clip.X, dest.Y, clip.Width, dest.Height),
                new Rectangle(clip.SourceX, 0, clip.SourceWidth, panel.Height));

            this.WindowBackground = this.transparentBackground;

            try
            {
                base.PaintBeforeChildren(spriteBatch, bounds);
            }
            finally
            {
                this.WindowBackground = panel;
            }
        }

        // 0.23.0 (docs/WHATS-NEW-DESIGN.md): after an update the tabs open with a note above them, until it's dismissed.
        // 0.31.0: the usage stats question comes first, until there's an answer; the note waits for the next tab that's opened.
        private Func<IView> WithNote(Func<IView> view) => () =>
        {
            if (this.usage?.IsAsking == true)
            {
                return new UsageQuestionView(view(), this.usage, this.seeWhatsSent);
            }

            var unseen = WhatsNew.Unseen(this.persistenceService.Get().NotesSeen);

            if (unseen.Count == 0)
            {
                return view();
            }

            var group = unseen.Select(n => n.SettingsGroup).FirstOrDefault(g => g != null);

            return new WhatsNewView(
                view(),
                WhatsNew.Lines(unseen),
                group,
                () =>
                {
                    SettingEntriesView.OpenAt(group);
                    this.playerActions?.OpenedSettings(group);
                    this.DismissNote(this.settingsTab);
                },
                () => this.DismissNote(this.SelectedTab));
        };

        private void DismissNote(Tab next)
        {
            this.persistenceService.Get().NotesSeen = WhatsNew.Latest;
            this.PlacementSettled?.Invoke();

            if (this.SelectedTab != next)
            {
                this.SelectedTab = next;
            }
            else
            {
                this.ShowView(next.View());
            }
        }

        // Under "Target List per character" on the Profiles page (docs/PROFILES-PAGE-DESIGN.md).
        private static Control ProfilesRows(CharacterSwitchService characterSwitchService, IAchievementTrackerService achievementTrackerService, IAchievementService achievementService, IPathingHideService pathingHideService, PathingProfileService pathingProfileService, int width)
        {
            var rows = new FlowPanel
            {
                Width = width,
                HeightSizingMode = SizingMode.AutoSize,
                FlowDirection = ControlFlowDirection.SingleTopToBottom,
            };

            if (characterSwitchService != null)
            {
                _ = new CharacterListsPanel(characterSwitchService, achievementTrackerService, achievementService, width) { Parent = rows };
            }

            if (pathingProfileService != null)
            {
                _ = new PathingProfilePanel(pathingProfileService, pathingHideService, width) { Parent = rows };
            }

            return rows;
        }
    }
}
