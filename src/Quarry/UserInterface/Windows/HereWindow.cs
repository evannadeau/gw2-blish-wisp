using Blish_HUD;
using Blish_HUD.Content;
using Blish_HUD.Controls;
using Blish_HUD.Modules.Managers;
using Blish_HUD.Settings;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Quarry.Interfaces;
using Quarry.Models;
using Quarry.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UiStyle = Quarry.UserInterface.UiStyle;

namespace Quarry.UserInterface.Windows
{
    // The "Here" list (what's nearly done on this map) in a window of its own, so it isn't always at the
    // bottom of the Target List. Pulses gold when the set of nearby achievements changes (map change).
    public class HereWindow : WindowBase2
    {
        private const int WindowWidth = 320;
        private const int RowHeight = 24;
        private const int HeaderHeight = 24;
        private const int TopPad = 34;
        private const int AddWidth = 22;
        private const int Cap = 3;
        private const double PulseSeconds = 4;

        private readonly IHereService hereService;
        private readonly IHereExclusionService hereExclusionService;
        private readonly IAchievementTrackerService trackerService;
        private readonly ICurrentMapService currentMapService;
        private readonly IInspectorWindowManager inspectorWindowManager;
        private readonly SettingEntry<int> hereCap;
        private readonly Logger logger;
        private readonly Label headerLabel;
        private readonly List<(Panel Row, ContextMenuStrip Menu)> rows = new List<(Panel, ContextMenuStrip)>();
        private readonly CancellationTokenSource cts = new CancellationTokenSource();
        private long requestSequence;
        private string lastShownKey;
        private DateTime pulseUntilUtc = DateTime.MinValue;
        private bool hiddenByCombat;

        public HereWindow(
            ContentsManager contentsManager,
            IHereService hereService,
            IHereExclusionService hereExclusionService,
            IAchievementTrackerService trackerService,
            ICurrentMapService currentMapService,
            IInspectorWindowManager inspectorWindowManager,
            SettingEntry<int> hereCap,
            Logger logger)
        {
            this.hereService = hereService;
            this.hereExclusionService = hereExclusionService;
            this.trackerService = trackerService;
            this.currentMapService = currentMapService;
            this.inspectorWindowManager = inspectorWindowManager;
            this.hereCap = hereCap;
            this.logger = logger;

            var texture = contentsManager.GetTexture("window_blank.png");
            this.ConstructWindow(texture, new Rectangle(0, 0, WindowWidth, 120), new Rectangle(0, 30, WindowWidth, 90));
            this.Emblem = contentsManager.GetTexture("achievement_icon.png");
            this.Title = string.Empty;
            this.Id = "Quarry_HereWindow";
            this.SavesPosition = true;
            this.CanResize = false;

            this.headerLabel = new Label
            {
                Parent = this,
                Location = new Point(6, 2),
                Width = WindowWidth - 12,
                Height = HeaderHeight,
                Font = UiStyle.SectionFont,
                StrokeText = true,
            };

            UiStyle.ApplyShadow(this.headerLabel, UiStyle.Accent);

            this.hereService.CandidatesInvalidated += this.Refresh;
            this.hereExclusionService.Changed += this.Refresh;
            this.trackerService.AchievementTracked += this.OnTrackedChanged;
            this.trackerService.AchievementUntracked += this.OnTrackedChanged;
            this.Refresh();
        }

        private void OnTrackedChanged(int id) => this.Refresh();

        // Hide while in combat (when asked to) and restore afterwards, only if combat hid it.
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

        private void Refresh()
        {
            var id = Interlocked.Increment(ref this.requestSequence);
            var token = this.cts.Token;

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
                    this.logger.Warn(ex, "Here window: the candidates lookup failed.");
                    result = null;
                }

                if (token.IsCancellationRequested || id != Interlocked.Read(ref this.requestSequence))
                {
                    return;
                }

                GameService.Overlay.QueueMainThreadUpdate(gt => this.Render(result));
            }, token);
        }

        private void Render(HereResult result)
        {
            foreach (var r in this.rows)
            {
                r.Menu?.Dispose();
                r.Row.Dispose();
            }

            this.rows.Clear();

            var mapName = this.currentMapService.MapName ?? "this map";
            var shown = new List<HereCandidate>();

            if (result is null)
            {
                this.headerLabel.Text = "NEARBY  couldn't load, try again shortly";
            }
            else if (result.Reason == HereResultReason.NotLoaded)
            {
                this.headerLabel.Text = "NEARBY  loading...";
            }
            else if (result.Reason == HereResultReason.NoCategoryForMap)
            {
                this.headerLabel.Text = $"NEARBY  {mapName}: no guided achievements yet";
            }
            else if (result.Reason == HereResultReason.NoPermission || result.Reason == HereResultReason.ApiUnreachable)
            {
                this.headerLabel.Text = "NEARBY  " + AchievementApiStatusText.For(result.Reason == HereResultReason.NoPermission ? AchievementApiStatus.NoPermission : AchievementApiStatus.ApiUnreachable);
            }
            else
            {
                var pool = result.RankedUncapped.Count > 0 ? result.RankedUncapped : result.Candidates;
                shown = pool.Where(c => !this.trackerService.IsBeingTracked(c.Achievement.Id)).Take(Cap).ToList();
                this.headerLabel.Text = $"NEARBY  {mapName} · {shown.Count}";
            }

            // Pulse when the set of nearby achievements changed (a map change, or something finished), not on every refresh.
            var key = string.Join(",", shown.Select(c => c.Achievement.Id));
            if (key != this.lastShownKey)
            {
                if (this.lastShownKey != null && shown.Count > 0)
                {
                    this.pulseUntilUtc = DateTime.UtcNow.AddSeconds(PulseSeconds);
                }

                this.lastShownKey = key;
            }

            var y = TopPad;
            foreach (var candidate in shown)
            {
                this.CreateRow(candidate, y);
                y += RowHeight;
            }

            this.Size = new Point(WindowWidth, 40 + y + 6);
        }

        private void CreateRow(HereCandidate candidate, int y)
        {
            var achievement = candidate.Achievement;
            var achievementId = achievement.Id;

            var row = new Panel { Parent = this, Location = new Point(8, y), Width = WindowWidth - 16, Height = RowHeight };

            var add = new Label
            {
                Parent = row,
                Text = "+",
                Width = AddWidth,
                Height = RowHeight,
                Location = new Point(row.Width - AddWidth, 0),
                Font = UiStyle.NumeralFont,
                HorizontalAlignment = HorizontalAlignment.Center,
                BasicTooltipText = "Target this",
                StrokeText = true,
            };

            UiStyle.ApplyShadow(add, UiStyle.NearDone);
            add.Click += (s, e) =>
            {
                if (!this.trackerService.TrackAchievement(achievementId))
                {
                    ScreenNotification.ShowNotification("Target list full");
                }
            };

            var progress = new Label
            {
                Parent = row,
                Text = $"{candidate.Current}/{candidate.Max}",
                Width = 60,
                Height = RowHeight,
                Location = new Point(add.Location.X - 64, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                Font = UiStyle.BodyFont,
                StrokeText = true,
            };

            UiStyle.ApplyShadow(progress, candidate.Max > 0 && (double)candidate.Current / candidate.Max >= 0.75 ? UiStyle.NearDone : UiStyle.TextPrimary);

            var nameWidth = Math.Max(progress.Location.X - 8, 20);
            var name = new Label
            {
                Parent = row,
                Text = StringUtils.TrimNameToWidth(achievement.Name.Trim(), nameWidth),
                Width = nameWidth,
                Height = RowHeight,
                Location = new Point(4, 0),
                Font = UiStyle.BodyFont,
                StrokeText = true,
            };

            UiStyle.ApplyTextPrimary(name);
            void Open(object s, Blish_HUD.Input.MouseEventArgs e) => this.inspectorWindowManager.ShowAchievement(achievement);
            name.Click += Open;
            progress.Click += Open;

            var menu = new ContextMenuStrip();
            menu.AddMenuItem("Not today").Click += (s, e) => this.hereExclusionService.Snooze(achievementId);
            menu.AddMenuItem("Not interested").Click += (s, e) => this.hereExclusionService.Hide(achievementId);
            row.Menu = menu;

            this.rows.Add((row, menu));
        }

        public override void PaintBeforeChildren(SpriteBatch spriteBatch, Rectangle bounds)
        {
            WindowBodyPainter.PaintBody(spriteBatch, this, WindowBodyPainter.BodyRegion(this), showLeftAccent: false);
            base.PaintBeforeChildren(spriteBatch, bounds);
        }

        public override void PaintAfterChildren(SpriteBatch spriteBatch, Rectangle bounds)
        {
            base.PaintAfterChildren(spriteBatch, bounds);

            spriteBatch.DrawStringOnCtrl(this, "Nearby", UiStyle.SectionFont, new Rectangle(58, 6, 200, 26), UiStyle.TextPrimary);

            if (DateTime.UtcNow < this.pulseUntilUtc)
            {
                var alpha = 0.35f + 0.35f * (float)Math.Sin(DateTime.UtcNow.Ticks / 1.0e7 * 6.0);
                var c = UiStyle.NearDone * alpha;
                var body = WindowBodyPainter.BodyRegion(this);
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(body.X, body.Y, body.Width, 3), c);
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(body.X, body.Bottom - 3, body.Width, 3), c);
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(body.X, body.Y, 3, body.Height), c);
                spriteBatch.DrawOnCtrl(this, ContentService.Textures.Pixel, new Rectangle(body.Right - 3, body.Y, 3, body.Height), c);
            }
        }

        protected override void DisposeControl()
        {
            this.cts.Cancel();
            this.hereService.CandidatesInvalidated -= this.Refresh;
            this.hereExclusionService.Changed -= this.Refresh;
            this.trackerService.AchievementTracked -= this.OnTrackedChanged;
            this.trackerService.AchievementUntracked -= this.OnTrackedChanged;
            foreach (var r in this.rows)
            {
                r.Menu?.Dispose();
            }

            base.DisposeControl();
        }
    }
}
