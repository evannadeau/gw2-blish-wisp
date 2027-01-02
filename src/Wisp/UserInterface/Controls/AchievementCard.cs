using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Services;
using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Wisp.WikiData.Achievement;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.UserInterface.Controls
{
    // Phase 40. Replaces AchievementListItem/AchievementButton (a View over a DetailsButton) with one
    // Control that paints itself -- UI-DESIGN.md §3, direction B. Owns at most nine children (the hide
    // glyph, the guidance badge, the route's two switches, the two eyes, the three badges); everything else (icon, title, place row, numerals, pips) is
    // drawn directly so the card can choose its own height instead of working around DetailsButton's
    // fixed 35px bottom band.
    public class AchievementCard : Container
    {
        private const int IconSize = 56;
        private const int Pad = UiStyle.CardPadding;
        private const int TierEdgeHeight = IconStyle.LineHeight;
        private const int HideGlyphSize = 16;
        private const int EyeSize = IconStyle.EyeSize;
        private const int EyeGap = 4;
        private const int RoutePartGap = 4;
        private const int PipHeight = 4;
        private const int PipGap = 2;
        private const int MaxDiscretePips = 40;

        private readonly IAchievementTrackerService achievementTrackerService;
        private readonly CharacterSwitchService characterSwitchService;
        private readonly IAchievementService achievementService;
        private readonly ITextureService textureService;
        private readonly IHuntService huntService;
        private readonly IRoutePartsService routeParts;
        private readonly ICurrentMapService currentMapService;
        private readonly AchievementTableEntry achievement;
        private readonly GuidanceInfo guidance;
        private readonly IHereCardActions hereCardActions;
        private readonly int? rank;
        // 0.8.8: set when Here or Anywhere lists this as locked: shown in place of the place row.
        private readonly string lockReason;
        private readonly AsyncTexture2D icon;

        private readonly bool isComplete;
        private (int Current, int Max, string Text, string RemainingText, double Fraction) progress;
        private readonly IReadOnlyList<RemainingObjective> nearest;
        private readonly string placeText;
        private readonly bool placeIsBold;
        private readonly string title;

        private GlowButton eye;

        // 0.25.0: tracked for all characters. Shows with Target List per character on.
        private GlowButton allEye;
        private bool disposedCard;
        private Label hideLabel;
        private Label badgeLabel;

        // 1.1.0: what it gives. Under the icon, where nothing else is, so they take no room from the rest at any width.
        private readonly AchievementBadges badges;
        private IReadOnlyList<BadgeIcon> badgeIcons = Array.Empty<BadgeIcon>();

        // 0.20.1: take the badge's place while the route can be switched. Null on a card without a pack route.
        private RoutePartButton pointsButton;
        private RoutePartButton pathsButton;
        private ContextMenuStrip hereMenu;
        private bool hovering;

        // 0.15.1: re-reads the route badge; null on a card without one. shownState is what it last showed.
        private Action refreshBadge;
        private (RouteParts Lit, bool CanPeek) shownState;

        public AchievementCard(
            AchievementTableEntry achievement,
            IAchievementTrackerService achievementTrackerService,
            CharacterSwitchService characterSwitchService,
            IAchievementService achievementService,
            ITextureService textureService,
            IHuntService huntService,
            IRoutePartsService routeParts,
            INearestObjectiveService nearestObjectiveService,
            ICurrentMapService currentMapService,
            IObjectiveHintService objectiveHintService,
            string icon,
            GuidanceInfo guidance,
            IHereCardActions hereCardActions,
            int? rank,
            AchievementBadges badges,
            string lockReason = null)
        {
            this.badges = badges;
            this.achievement = achievement;
            this.achievementTrackerService = achievementTrackerService;
            this.characterSwitchService = characterSwitchService;
            this.achievementService = achievementService;
            this.textureService = textureService;
            this.huntService = huntService;
            this.routeParts = routeParts;
            this.currentMapService = currentMapService;
            this.guidance = guidance ?? GuidanceInfo.None;
            this.hereCardActions = hereCardActions;
            this.rank = rank;
            this.lockReason = lockReason;
            this.icon = this.textureService.GetTexture(icon);

            this.isComplete = this.achievementService.HasFinishedAchievement(achievement.Id);

            // Computed once, at construction -- the same convention AchievementProgress.Get's callers
            // already use for the progress numbers. One INearestObjectiveService lookup per card; Here
            // already rebuilds every card wholesale on any state change that could move this number.
            IReadOnlyList<RemainingObjective> nearest = System.Array.Empty<RemainingObjective>();

            if (nearestObjectiveService.HasAnyObjectives(achievement.Id) && this.achievementService.PlayerAchievements != null)
            {
                var mapId = currentMapService.MapId;
                var player = GameService.Gw2Mumble.PlayerCharacter.Position;
                nearest = nearestObjectiveService.GetRemaining(achievement.Id, mapId, player);
            }

            this.nearest = nearest;
            this.progress = AchievementProgress.Get(achievementService, achievement, nearest);

            // A parent achievement says what's left in achievements, not in places on the map.
            var hint = nearest.Count == 0 || objectiveHintService.Meta(achievement) != null
                ? objectiveHintService.Describe(achievement, currentMapService.MapId)
                : null;

            if (this.lockReason != null && !this.isComplete)
            {
                // A locked card says why, not where: nothing on it is startable, so no place or route.
                this.placeText = this.lockReason;
                this.placeIsBold = false;
            }
            else if (hint != null)
            {
                this.placeText = hint.Text;
                this.placeIsBold = false;
            }
            else
            {
                var top = nearest[0];
                var distance = DistanceText.Format(top, GameService.Gw2Mumble.PlayerCharacter.Position);

                // AreaHint (Phase 29 tier-2) is the only source of an actual sector/area name on a
                // RemainingObjective -- everything else only carries a distance, not a place. Falling back
                // to the objective's own name keeps the row honest (a real "where") without a service
                // change to thread a world position back out to CurrentMapService's sectors.
                var place = top.AreaHint ?? top.Name;

                this.placeText = $"{place} · {distance}";
                this.placeIsBold = true;
            }

            this.Height = CardGrid.CardHeight;
            this.title = achievement.Name.Trim();

            this.MouseEntered += (s, e) =>
            {
                this.hovering = true;
                this.AddLockToTooltip();
            };
            this.MouseLeft += (s, e) => this.hovering = false;

            if (!this.isComplete)
            {
                this.Click += this.AchievementCard_Click;
            }

            this.BasicTooltipText = hint != null ? hint.Tooltip ?? (nearest.Count == 0 ? this.progress.RemainingText : null) : this.progress.RemainingText;

            this.achievementTrackerService.AchievementTracked += this.Tracker_AchievementTracked;
            this.achievementTrackerService.AchievementUntracked += this.Tracker_AchievementUntracked;
            this.characterSwitchService.Changed += this.CharacterLists_Changed;
            this.characterSwitchService.ForAllChanged += this.CharacterLists_Changed;
            this.huntService.RevealsChanged += this.QueueBadgeSync;
            this.routeParts.Changed += this.QueueBadgeSync;

            this.BuildChildren();

            if (this.badges.CanChange(achievement.Id))
            {
                this.badges.Changed += this.Badges_Changed;
                this.badges.LookUp(new[] { achievement.Id });
            }

            this.BuildBadges();

            // The count of a "kill 100" is in the API record, which may not be in yet. Ask for it (batched
            // with the other cards') and redo the numbers when it lands.
            if (!this.isComplete)
            {
                this.achievementService.TargetCountsLoaded += this.AchievementService_TargetCountsLoaded;
                this.achievementService.RequestTargetCounts(new[] { achievement.Id });
            }
        }

        // 0.8.7: a locked achievement says what unlocks it ahead of the usual tooltip. Read on each hover:
        // the API record behind it may arrive after the card is built.
        private string baseTooltip;
        private bool baseTooltipSet;

        private void AddLockToTooltip()
        {
            if (!this.baseTooltipSet)
            {
                this.baseTooltip = this.BasicTooltipText;
                this.baseTooltipSet = true;
            }

            string lockLine = null;

            if (!this.isComplete)
            {
                if (this.achievementService.IsLocked(this.achievement.Id, out var lockedText))
                {
                    lockLine = AchievementLock.TooltipLine(lockedText);
                }
                else if (this.lockReason != null)
                {
                    lockLine = this.lockReason;
                }
            }

            this.BasicTooltipText = lockLine != null
                ? lockLine + (string.IsNullOrEmpty(this.baseTooltip) ? string.Empty : "\n\n" + this.baseTooltip)
                : this.baseTooltip;
        }

        private void AchievementService_TargetCountsLoaded()
            => GameService.Overlay.QueueMainThreadUpdate(gameTime =>
            {
                if (!this.disposedCard)
                {
                    this.progress = AchievementProgress.Get(this.achievementService, this.achievement, this.nearest);
                }
            });

        private void Badges_Changed()
            => GameService.Overlay.QueueMainThreadUpdate(gameTime =>
            {
                if (!this.disposedCard)
                {
                    this.BuildBadges();
                }
            });

        private void BuildBadges()
        {
            foreach (var icon in this.badgeIcons)
            {
                icon.Dispose();
            }

            var mine = this.badges.Of(this.achievement.Id);
            var left = Pad + ((IconSize - BadgeIcon.RowWidth(mine.Shown.Count, IconStyle.BadgeSize)) / 2);
            this.badgeIcons = BadgeIcon.Build(this, mine, this.textureService, new Point(left, CardGrid.CardHeight - Pad - IconStyle.BadgeSize), IconStyle.BadgeSize);
        }

        private enum BadgeAction
        {
            None,
            ShowPackHint,
            ShowPathingHint,
        }

        private void BuildChildren()
        {
            if (this.guidance.Tier != GuidanceTier.None)
            {
                var packBacked = this.guidance.Tier == GuidanceTier.Tagged || this.guidance.Tier == GuidanceTier.Route;
                var description = this.guidance.Describe();

                this.badgeLabel = new Label
                {
                    Parent = this,
                    Text = this.guidance.Label,
                    Font = UiStyle.BodyFont,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Width = 90,
                    Height = 16,
                };

                UiStyle.ApplyShadow(this.badgeLabel, this.guidance.Color);

                // Pathing can load a pack after this card was built, so the route status is re-read on hover
                // and on click rather than fixed at build time.
                var packBackedCard = packBacked;
                var baseDescription = description;
                var badgeAction = BadgeAction.None;
                string shownPackName = null;

                void RefreshBadge()
                {
                    string name = null;
                    var status = packBackedCard ? this.huntService.GetRouteStatus(this.achievement.Id, out name) : RouteStatus.Ready;
                    shownPackName = name;
                    var kinds = packBackedCard && status == RouteStatus.Ready && this.huntService.CanPeek ? this.routeParts.Kinds(this.achievement.Id) : 0;

                    if (status == RouteStatus.PackNotLoaded)
                    {
                        badgeAction = BadgeAction.ShowPackHint;
                        this.badgeLabel.BasicTooltipText = baseDescription + $"\n\nThese pins come from \"{name}\", which isn't enabled in Pathing. Turn it on in Blish's Pathing marker pack list to see them in the world.\n\nClick for details.";
                    }
                    else if (status == RouteStatus.PathingUnavailable)
                    {
                        badgeAction = BadgeAction.ShowPathingHint;
                        this.badgeLabel.BasicTooltipText = baseDescription + "\n\nPathing isn't available, so routes can't be shown in the world.\n\nClick for details.";
                    }
                    else
                    {
                        badgeAction = BadgeAction.None;
                        this.badgeLabel.BasicTooltipText = baseDescription;
                    }

                    // 0.20.1: a route that can be switched shows its switches instead of the word; their tooltips say what
                    // kind of markers they are (0.33.0: in a few words).
                    this.shownState = this.ReadShownState();
                    var here = kinds == 0 ? 0 : this.routeParts.Kinds(this.achievement.Id, this.currentMapService.MapId);
                    this.badgeLabel.Visible = kinds == 0;
                    this.SyncRoutePartButton(this.pointsButton, RouteParts.PointsOnly, kinds, here, this.shownState.Lit);
                    this.SyncRoutePartButton(this.pathsButton, RouteParts.PathsOnly, kinds, here, this.shownState.Lit);
                    this.PlaceBadge();
                }

                if (packBacked)
                {
                    this.refreshBadge = RefreshBadge;
                    this.pointsButton = this.BuildRoutePartButton(IconStyle.RoutePointsFile, RouteParts.PointsOnly, RefreshBadge);
                    this.pathsButton = this.BuildRoutePartButton(IconStyle.RoutePathsFile, RouteParts.PathsOnly, RefreshBadge);
                }

                RefreshBadge();
                this.badgeLabel.MouseEntered += (s, e) => RefreshBadge();
                this.badgeLabel.Click += (s, e) =>
                {
                    RefreshBadge();

                    if (badgeAction == BadgeAction.ShowPackHint)
                    {
                        Windows.PackHintWindow.ShowFor(this.textureService, shownPackName);
                    }
                    else if (badgeAction == BadgeAction.ShowPathingHint)
                    {
                        Windows.PackHintWindow.ShowPathingUnavailable(this.textureService);
                    }
                };
            }

            if (this.hereCardActions != null)
            {
                this.BuildHereCardActions();
            }
            else
            {
                // Every other card still gets a right-click menu: just Copy name. (hereMenu is simply the
                // card's one menu; DisposeControl already cleans it up.)
                this.hereMenu = new ContextMenuStrip();
                this.AddCopyNameItem(this.hereMenu);
                this.Menu = this.hereMenu;
            }

            if (!this.isComplete)
            {
                this.eye = this.BuildEye(IconStyle.EyeOnFile, IconStyle.EyeOffFile);
                this.allEye = this.BuildEye(IconStyle.AllEyeOnFile, IconStyle.AllEyeOffFile);
                this.SyncEye();
            }
        }

        private GlowButton BuildEye(string activeIcon, string icon)
        {
            var button = new GlowButton
            {
                Parent = this,
                Width = EyeSize,
                Height = EyeSize,
                ActiveIcon = this.textureService.GetRefTexture(activeIcon),
                Icon = this.textureService.GetRefTexture(icon),
                ToggleGlow = true,
            };

            // The card's own click does the tracking; the button also flips itself on a click, which
            // could leave it out of step. Re-read the real state once both have run.
            button.Click += (s, e) => this.QueueEyeSync();
            return button;
        }

        private RoutePartButton BuildRoutePartButton(string iconFile, RouteParts part, Action refresh)
        {
            var button = new RoutePartButton(this.textureService.GetRefTexture(iconFile))
            {
                Parent = this,
                Visible = false,
            };

            button.MouseEntered += (s, e) => refresh();
            button.Click += (s, e) =>
            {
                this.routeParts.Toggle(this.achievement.Id, part);
                refresh();
            };

            return button;
        }

        private void SyncRoutePartButton(RoutePartButton button, RouteParts part, RouteParts kinds, RouteParts here, RouteParts lit)
        {
            if (button == null)
            {
                return;
            }

            button.Visible = (kinds & part) != 0;
            button.Lit = (lit & part) != 0;

            var name = part == RouteParts.PointsOnly ? "points" : "paths";
            var state = (this.routeParts.DoneHere(this.achievement.Id) & part) != 0 ? RoutePartsService.DoneText(name, button.Lit)
                : button.Lit ? $"This route's {name} are on in Pathing. Click to hide them." : $"Click to show this route's {name} in Pathing.";
            button.BasicTooltipText = state + "\n" + ((here & part) == 0 ? $"It has no {name} on this map." : this.guidance.DescribeMarkers(part == RouteParts.PathsOnly));
        }

        private void BuildHereCardActions()
        {
            var isHidden = this.hereCardActions.IsHidden(this.achievement.Id);

            if (isHidden)
            {
                this.Opacity = 0.55f;
                this.BasicTooltipText = this.hereCardActions.DescribeExclusion(this.achievement.Id);
            }

            // Built eagerly because Control.Menu drives the right-click path; disposed in DisposeControl,
            // since a ContextMenuStrip reparents itself to SpriteScreen when shown and nothing else cleans
            // it up (Phase 31).
            this.hereMenu = new ContextMenuStrip();

            if (isHidden)
            {
                var unhide = this.hereMenu.AddMenuItem("Unhide");
                unhide.Click += (s, e) => this.hereCardActions.Unhide(this.achievement.Id);
            }
            else
            {
                var notToday = this.hereMenu.AddMenuItem("Not today");
                notToday.BasicTooltipText = "Hide from Here until the daily reset (00:00 UTC).";
                notToday.Click += (s, e) => this.hereCardActions.SnoozeUntilReset(this.achievement.Id);

                var notInterested = this.hereMenu.AddMenuItem("Not interested");
                notInterested.BasicTooltipText = "Hide from Here until you un-hide it.";
                notInterested.Click += (s, e) => this.hereCardActions.HideIndefinitely(this.achievement.Id);
            }

            this.AddCopyNameItem(this.hereMenu);
            this.Menu = this.hereMenu;

            this.hideLabel = new Label
            {
                Parent = this,
                Text = isHidden ? IconStyle.UnhideGlyph : IconStyle.HideGlyph,
                Font = UiStyle.BodyFont,
                HorizontalAlignment = HorizontalAlignment.Center,
                Width = HideGlyphSize,
                Height = HideGlyphSize,
                BasicTooltipText = isHidden ? "Show this achievement in Here again" : "Hide this from Here (also on right-click)",
            };

            UiStyle.ApplyShadow(this.hideLabel, UiStyle.Rank);

            this.hideLabel.Click += (s, e) => this.hereMenu.Show(GameService.Input.Mouse.Position);
        }

        public override void RecalculateLayout()
        {
            base.RecalculateLayout();

            var width = this.Width;

            if (this.hideLabel != null)
            {
                this.hideLabel.Location = new Point(width - Pad - HideGlyphSize, Pad - 2);
            }

            if (this.eye != null)
            {
                this.eye.Location = new Point(width - Pad - EyeSize, this.Height - Pad - EyeSize);
            }

            if (this.allEye != null)
            {
                this.allEye.Location = new Point(width - Pad - (2 * EyeSize) - EyeGap, this.Height - Pad - EyeSize);
            }

            this.PlaceBadge();
        }

        // The eyes that show, each with the gap to its left.
        private int EyesWidth()
            => (this.eye != null ? EyeSize + EyeGap : 0) + (this.allEye?.Visible == true ? EyeSize + EyeGap : 0);

        private void PlaceBadge()
        {
            var right = this.Width - Pad - this.EyesWidth();

            if (this.badgeLabel != null)
            {
                this.badgeLabel.Location = new Point(right - this.badgeLabel.Width, this.Height - Pad - 18);
            }

            foreach (var button in new[] { this.pathsButton, this.pointsButton })
            {
                if (button != null && button.Visible)
                {
                    right -= RoutePartButton.ButtonSize;
                    button.Location = new Point(right, this.Height - Pad - RoutePartButton.ButtonSize);
                    right -= RoutePartGap;
                }
            }
        }

        // What the badge or the switches take from the pips.
        private int BadgeWidth()
        {
            var buttons = (this.pointsButton?.Visible == true ? 1 : 0) + (this.pathsButton?.Visible == true ? 1 : 0);
            return buttons > 0 ? buttons * (RoutePartButton.ButtonSize + RoutePartGap) : this.badgeLabel?.Width ?? 0;
        }

        private void Tracker_AchievementTracked(int achievementId)
        {
            if (this.achievement.Id == achievementId)
            {
                this.QueueEyeSync();
            }
        }

        private void Tracker_AchievementUntracked(int achievementId)
        {
            if (this.achievement.Id == achievementId)
            {
                this.QueueEyeSync();
            }
        }

        // A switch, the setting going on or off, or an item that moved between the lists. Can come from a background thread.
        private void CharacterLists_Changed()
        {
            if (this.eye != null)
            {
                GameService.Overlay.QueueMainThreadUpdate(_ => this.SyncEye());
            }
        }

        private void QueueEyeSync()
        {
            GameService.Overlay.QueueMainThreadUpdate(_ =>
            {
                this.SyncEye();
                this.SyncBadge();
            });
        }

        private void QueueBadgeSync()
        {
            if (this.refreshBadge != null)
            {
                GameService.Overlay.QueueMainThreadUpdate(_ => this.SyncBadge());
            }
        }

        // Every card hears every change, so only one whose own route changed re-reads Pathing.
        private void SyncBadge()
        {
            if (this.refreshBadge != null && !this.disposedCard && this.ReadShownState() != this.shownState)
            {
                this.refreshBadge();
            }
        }

        private (RouteParts Lit, bool CanPeek) ReadShownState()
            => (this.routeParts.Lit(this.achievement.Id), this.huntService.CanPeek);

        private void SyncEye()
        {
            if (this.eye == null || this.disposedCard)
            {
                return;
            }

            var where = this.characterSwitchService.Where(this.achievement.Id);
            this.eye.Checked = where == TrackedOn.ThisCharacter;
            this.eye.BasicTooltipText = where == TrackedOn.ThisCharacter ? "Drop this"
                : where == TrackedOn.AllCharacters ? CharacterLists.TrackOnlyHere
                : "Target this";

            this.allEye.Checked = where == TrackedOn.AllCharacters;
            this.allEye.BasicTooltipText = where == TrackedOn.AllCharacters
                ? "Drop this for all characters. It comes off every character."
                : CharacterLists.TrackForAll;

            if (this.allEye.Visible != this.characterSwitchService.IsOn)
            {
                this.allEye.Visible = this.characterSwitchService.IsOn;
                this.PlaceBadge();
            }
        }

        private void AchievementCard_Click(object sender, Blish_HUD.Input.MouseEventArgs e)
        {
            // The route badge and switches have their own action; a click on one must not also track/untrack the card.
            if (this.badgeLabel?.MouseOver == true || this.pointsButton?.MouseOver == true || this.pathsButton?.MouseOver == true)
            {
                return;
            }

            // An eye is one list or the other; the rest of the card tracks on this character, or untracks from wherever it is.
            if (this.allEye?.Visible == true && this.allEye.MouseOver)
            {
                this.characterSwitchService.ClickEye(this.achievement.Id, all: true);
            }
            else if (this.eye?.MouseOver == true)
            {
                this.characterSwitchService.ClickEye(this.achievement.Id, all: false);
            }
            else if (this.achievementTrackerService.IsBeingTracked(this.achievement.Id))
            {
                this.achievementTrackerService.RemoveAchievement(this.achievement.Id);
            }
            else
            {
                this.achievementTrackerService.TrackAchievement(this.achievement.Id);
            }

            this.SyncEye();
        }

        public override void PaintBeforeChildren(SpriteBatch spriteBatch, Rectangle bounds)
        {
            var background = this.isComplete ? UiStyle.Complete : (this.hovering ? UiStyle.CardBackgroundHover : UiStyle.CardBackground);
            spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(0, TierEdgeHeight, bounds.Width, bounds.Height - TierEdgeHeight), background);

            // The 2px tier-colour top edge, or a hairline card border when there's no guidance to show --
            // colour is never the only carrier of the tier (the word badge always shows too).
            var edgeColor = IconStyle.LineColor(this.guidance);
            spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(0, 0, bounds.Width, TierEdgeHeight), edgeColor);
            spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(0, TierEdgeHeight, 1, bounds.Height - TierEdgeHeight), UiStyle.CardBorder);
            spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(bounds.Width - 1, TierEdgeHeight, 1, bounds.Height - TierEdgeHeight), UiStyle.CardBorder);
            spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(0, bounds.Height - 1, bounds.Width, 1), UiStyle.CardBorder);

            // Icon, 56px, never upscaled from the render service's 64px source.
            // 0.8.7: a locked achievement shows the game's lock in place of its icon.
            if (!this.isComplete && (this.lockReason != null || this.achievementService.IsLocked(this.achievement.Id, out _)))
            {
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(Pad, Pad, IconSize, IconSize), UiStyle.CardBackground);
                AchievementLock.Draw(spriteBatch, this, new Rectangle(Pad, Pad, IconSize, IconSize));
            }
            else if (this.icon != null && this.icon.HasTexture)
            {
                spriteBatch.DrawOnCtrl(this, this.icon, new Rectangle(Pad, Pad, IconSize, IconSize));
            }

            var textX = Pad + IconSize + 10;
            var rankWidth = 0;

            if (this.rank.HasValue)
            {
                var rankText = this.rank.Value.ToString();
                rankWidth = (int)UiStyle.BodyFont.MeasureString(rankText).Width + 6;
                spriteBatch.DrawStringOnCtrl(this, rankText, UiStyle.BodyFont, new Rectangle(textX, Pad, rankWidth, 18), UiStyle.Rank);
            }

            var hideReserve = this.hideLabel != null ? HideGlyphSize + 6 : 0;
            var titleWidth = System.Math.Max(40, bounds.Width - textX - rankWidth - Pad - hideReserve);
            var trimmedTitle = StringUtils.TrimNameToWidth(this.title, titleWidth, UiStyle.TitleFont);

            DrawShadowed(spriteBatch, trimmedTitle, UiStyle.TitleFont, new Rectangle(textX + rankWidth, Pad, titleWidth, 20), UiStyle.TextPrimary);

            // Place row.
            var placeColor = this.placeIsBold ? UiStyle.TextSecondary : UiStyle.Rank;
            var placeWidth = bounds.Width - textX - Pad;
            var placeShown = this.lockReason != null && !this.isComplete ? StringUtils.TrimNameToWidth(this.placeText, placeWidth, UiStyle.BodyFont) : this.placeText;
            DrawShadowed(spriteBatch, placeShown, UiStyle.BodyFont, new Rectangle(textX, Pad + 20, placeWidth, 18), placeColor);


            // Numerals / Complete, bottom-left.
            var numeralY = bounds.Height - Pad - 18;

            if (this.isComplete)
            {
                DrawShadowed(spriteBatch, "Complete", UiStyle.NumeralFont, new Rectangle(textX, numeralY, 140, 20), UiStyle.Complete);
            }
            else
            {
                var numeralColor = this.progress.Fraction >= 0.75 ? UiStyle.NearDone : UiStyle.TextPrimary;
                var numeralText = this.progress.Text ?? string.Empty;
                DrawShadowed(spriteBatch, numeralText, UiStyle.NumeralFont, new Rectangle(textX, numeralY, 70, 20), numeralColor);

                // No numerals, no pips: a single task not yet done shows nothing.
                if (this.progress.Text != null && this.progress.Max > 0)
                {
                    var numeralWidth = (int)UiStyle.NumeralFont.MeasureString(numeralText).Width + 10;
                    var badgeReserve = this.badgeLabel != null ? this.BadgeWidth() + 6 : 0;
                    var eyeReserve = this.eye != null ? this.EyesWidth() + 2 : 0;
                    var pipsX = textX + numeralWidth;
                    var pipsWidth = bounds.Width - pipsX - badgeReserve - eyeReserve - Pad;

                    this.DrawPips(spriteBatch, pipsX, numeralY + 8, pipsWidth);
                }
            }
        }

        // One pip per remaining bit (Current/Max, same semantics the old vignette fill used) when there's
        // room for at least a couple of pixels each; a plain fraction bar above ~40, so a 38-bit
        // achievement (Spiritual Childcare) still reads as pips while a 300-count one doesn't turn to mush.
        private void DrawPips(SpriteBatch spriteBatch, int x, int y, int width)
        {
            if (width <= 0)
            {
                return;
            }

            var max = this.progress.Max;
            var current = System.Math.Min(this.progress.Current, max);
            var pipColor = this.progress.Fraction >= 0.75 ? UiStyle.NearDone : UiStyle.TextPrimary;

            if (max > MaxDiscretePips)
            {
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(x, y, width, PipHeight), UiStyle.PipTodo);
                var filledWidth = (int)(width * this.progress.Fraction);
                if (filledWidth > 0)
                {
                    spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(x, y, filledWidth, PipHeight), pipColor);
                }

                return;
            }

            var pipWidth = System.Math.Max(1, (width - ((max - 1) * PipGap)) / max);

            for (var i = 0; i < max; i++)
            {
                var pipX = x + (i * (pipWidth + PipGap));
                if (pipX + pipWidth > x + width)
                {
                    break;
                }

                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(pipX, y, pipWidth, PipHeight), i < current ? pipColor : UiStyle.PipTodo);
            }
        }

        private void DrawShadowed(SpriteBatch spriteBatch, string text, MonoGame.Extended.BitmapFonts.BitmapFont font, Rectangle destRect, Color color)
        {
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            var shadowRect = new Rectangle(destRect.X + 1, destRect.Y + 1, destRect.Width, destRect.Height);
            spriteBatch.DrawStringOnCtrl(this, text, font, shadowRect, UiStyle.ShadowColor);
            spriteBatch.DrawStringOnCtrl(this, text, font, destRect, color);
        }

        private void AddCopyNameItem(ContextMenuStrip menu)
        {
            var copyName = menu.AddMenuItem("Copy name");
            copyName.BasicTooltipText = "Copies the achievement's name. Paste it into the achievement window's search box.";
            copyName.Click += (s, e) =>
            {
                _ = Blish_HUD.ClipboardUtil.WindowsClipboardService.SetTextAsync(this.achievement.Name.Trim());
                ScreenNotification.ShowNotification("Achievement name copied");
            };
        }

        protected override void DisposeControl()
        {
            this.disposedCard = true;
            this.badges.Changed -= this.Badges_Changed;
            this.achievementService.TargetCountsLoaded -= this.AchievementService_TargetCountsLoaded;
            this.achievementTrackerService.AchievementTracked -= this.Tracker_AchievementTracked;
            this.achievementTrackerService.AchievementUntracked -= this.Tracker_AchievementUntracked;
            this.characterSwitchService.Changed -= this.CharacterLists_Changed;
            this.characterSwitchService.ForAllChanged -= this.CharacterLists_Changed;
            this.huntService.RevealsChanged -= this.QueueBadgeSync;
            this.routeParts.Changed -= this.QueueBadgeSync;

            this.hereMenu?.Dispose();
            this.hereMenu = null;

            base.DisposeControl();
        }
    }
}
