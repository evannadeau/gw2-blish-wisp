using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Wisp.UserInterface.Controls;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.WikiData.Achievement;
using Gw2Sharp.WebApi.V2.Models;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Wisp.UserInterface.Views
{
    public class AchievementItemOverview : View
    {
        private const string SortByName = "Name";
        private const string SortByNearestToDone = "Nearest to done";

        // Static so the choice persists for the Blish session across every category/search opened -- not saved to Storage.
        private static string currentSortMode = SortByName;

        private readonly IAchievementService achievementService;
        private readonly IEnumerable<(AchievementCategory Category, AchievementTableEntry Achievement)> achievements;
        private readonly IAchievementCardFactory achievementCardFactory;
        private readonly IBitAlignmentService bitAlignmentService;
        private readonly string title;

        private CardGrid panel;
        private bool apiDataRequested;
        // Blish's Control exposes Disposed as an event, not a flag -- this is the flag.
        private volatile bool panelDisposed;
        // Blish only takes the cards off the window, and each listens to the tracker until it's disposed. Whichever comes last of Build (on a
        // pool thread) and Unload does that.
        private readonly object closing = new object();
        private bool isBuilt;
        // 0.27.0: the progress the cards were built from while the account's own isn't in; null once they're built from that.
        private string builtFrom;
        // 1.1.0: IAchievementService.AccountSwitches then.
        private int builtForAccount;

        public AchievementItemOverview(
            IEnumerable<(AchievementCategory, AchievementTableEntry)> achievements,
            string title,
            IAchievementService achievementService,
            IAchievementCardFactory achievementCardFactory,
            IBitAlignmentService bitAlignmentService)
        {
            this.achievements = achievements;
            this.title = title;
            this.achievementService = achievementService;
            this.achievementCardFactory = achievementCardFactory;
            this.bitAlignmentService = bitAlignmentService;
        }

        protected override void Build(Container buildPanel)
        {
            var sortDropdown = new Dropdown()
            {
                Parent = buildPanel,
                // The page's badge filter is in front of it.
                Location = new Point(BadgeFilterDropdown.BoxWidth + UiStyle.Gutter, 0),
                Width = 160,
                Height = 30,
            };

            sortDropdown.Items.Add(SortByName);
            sortDropdown.Items.Add(SortByNearestToDone);
            sortDropdown.SelectedItem = currentSortMode;

            this.panel = new CardGrid()
            {
                Title = this.title,
                ShowBorder = true,
                Parent = buildPanel,
                Location = new Point(0, sortDropdown.Height),
                // Phase 42: Fill instead of a fixed pixel Size, so the grid tracks the window's
                // ContentRegion when the user drags the Wisp window's corner (CanResize, Phase 42).
                WidthSizingMode = SizingMode.Fill,
                HeightSizingMode = SizingMode.Fill,
                CanScroll = true,
            };

            this.panel.Disposed += (s, e) => this.panelDisposed = true;

            // Noted before the cards are built: what lands meanwhile shows as a difference in the check at the end of this method.
            this.builtForAccount = this.achievementService.AccountSwitches;
            this.builtFrom = this.achievementService.ApiStatus == AchievementApiStatus.Ok ? null : this.ProgressSignature();
            this.Populate();
            this.EnsureApiDataForSort();

            sortDropdown.ValueChanged += (s, e) =>
            {
                currentSortMode = e.CurrentValue;
                this.Populate();
                this.EnsureApiDataForSort();
            };

            // Blish runs Build on a pool thread and the rebuild runs on the main thread. Listening only now, so the two are never in the
            // grid at once; the check catches up on an answer that came in before.
            this.achievementService.PlayerAchievementsLoaded += this.AchievementService_PlayerAchievementsLoaded;
            this.AchievementService_PlayerAchievementsLoaded();

            bool closed;

            lock (this.closing)
            {
                this.isBuilt = true;
                closed = this.panelDisposed;
            }

            if (closed)
            {
                this.achievementService.PlayerAchievementsLoaded -= this.AchievementService_PlayerAchievementsLoaded;
                this.panel.ClearItems();
            }
        }

        protected override void Unload()
        {
            this.achievementService.PlayerAchievementsLoaded -= this.AchievementService_PlayerAchievementsLoaded;

            bool built;

            lock (this.closing)
            {
                this.panelDisposed = true;
                built = this.isBuilt;
            }

            if (built)
            {
                this.panel.ClearItems();
            }

            base.Unload();
        }

        // A card keeps the progress it was built with. That's fine for a poll, but not for saved progress: something done then can be
        // open now. Built again when the account's own is in, if that differs for what's listed here, and when another account logs in.
        // Raised on a background thread.
        private void AchievementService_PlayerAchievementsLoaded()
            => Blish_HUD.GameService.Overlay.QueueMainThreadUpdate(gameTime =>
            {
                if (this.panelDisposed)
                {
                    // Closed while Build was still running: Unload came before Build started listening.
                    this.achievementService.PlayerAchievementsLoaded -= this.AchievementService_PlayerAchievementsLoaded;
                    return;
                }

                var account = this.achievementService.AccountSwitches;

                if (this.builtFrom is null && account == this.builtForAccount)
                {
                    return;
                }

                this.builtForAccount = account;
                var accountsOwn = this.achievementService.ApiStatus == AchievementApiStatus.Ok;
                var now = this.ProgressSignature();
                var changed = now != this.builtFrom;
                this.builtFrom = accountsOwn ? null : now;

                if (changed)
                {
                    this.Populate();
                }
            });

        private string ProgressSignature()
            => string.Join(",", this.achievements.Select(x =>
            {
                _ = this.achievementService.PlayerAchievementsById.TryGetValue(x.Achievement.Id, out var record);
                return $"{this.achievementService.HasFinishedAchievement(x.Achievement.Id)}{record?.Current}/{record?.Unlocked}/{string.Join(" ", record?.Bits ?? System.Array.Empty<int>())}";
            }));

        private void Populate()
        {
            this.panel.ClearItems();

            foreach (var achievement in this.GetOrderedAchievements())
            {
                if (this.panelDisposed)
                {
                    return;
                }

                var card = this.achievementCardFactory.Create(achievement.Achievement, achievement.Category.Icon);
                card.Size = this.panel.CardSize;
                this.panel.Add(card);
            }
        }

        // Completion-first grouping stays fixed; the dropdown only changes how incomplete achievements
        // are ordered within that group. Phase 25 gave this view the API data it previously lacked
        // (BitAlignmentService's shared id->Achievement cache), so "Nearest to done" now matches the Here
        // ranking: IgnoreNearlyComplete demoted, then progress, then achievement points as the tie-break.
        private IEnumerable<(AchievementCategory Category, AchievementTableEntry Achievement)> GetOrderedAchievements()
        {
            var withCompletion = this.achievements.Select(x => (Done: this.achievementService.HasFinishedAchievement(x.Achievement.Id), x.Category, x.Achievement));

            if (currentSortMode == SortByNearestToDone)
            {
                return withCompletion
                    .OrderBy(x => x.Done)
                    .ThenBy(x => this.IgnoresNearlyComplete(x.Achievement.Id))
                    .ThenByDescending(x => this.GetProgressRatio(x.Achievement.Id))
                    .ThenByDescending(x => this.GetAchievementPoints(x.Achievement.Id))
                    .ThenBy(x => x.Achievement.Name)
                    .Select(x => (x.Category, x.Achievement));
            }

            return withCompletion
                .OrderBy(x => x.Done)
                .ThenBy(x => x.Category.Name)
                .ThenBy(x => x.Achievement.Name)
                .Select(x => (x.Category, x.Achievement));
        }

        // ANet's own "don't show this as nearly done" hint (424 of the 1,112 table achievements carry it,
        // measured 2026-09-09) -- repeatable dailies and the like, whose progress number says nothing
        // about being close to finished. Demoted rather than hidden: unlike Here, a category listing is a
        // browse surface, and hiding an achievement the user navigated to would be wrong.
        private bool IgnoresNearlyComplete(int achievementId)
            => this.bitAlignmentService.TryGetCachedAchievement(achievementId, out var apiAchievement)
                && apiAchievement.Flags.Select(f => f.Value).Contains(AchievementFlag.IgnoreNearlyComplete);

        // AP for an achievement is the sum of its tiers' points -- NOT tiers[].count, which is the
        // progress threshold.
        private int GetAchievementPoints(int achievementId)
            => this.bitAlignmentService.TryGetCachedAchievement(achievementId, out var apiAchievement)
                ? apiAchievement.Tiers?.Sum(t => t.Points) ?? 0
                : 0;

        // Both of the above read a cache only, so the first paint of a category can order without API
        // data rather than blocking on it. This fills the cache in the background and re-sorts once, and
        // only when the sort that actually uses it is selected.
        private void EnsureApiDataForSort()
        {
            if (this.apiDataRequested || currentSortMode != SortByNearestToDone)
            {
                return;
            }

            this.apiDataRequested = true;
            var ids = this.achievements.Select(x => x.Achievement.Id).Distinct().ToList();

            _ = Task.Run(async () =>
            {
                _ = await this.bitAlignmentService.GetAchievementsAsync(ids);
                Blish_HUD.GameService.Overlay.QueueMainThreadUpdate(gameTime =>
                {
                    if (this.panel != null && !this.panelDisposed)
                    {
                        this.Populate();
                    }
                });
            });
        }

        private double GetProgressRatio(int achievementId)
        {
            this.achievementService.PlayerAchievementsById.TryGetValue(achievementId, out var playerAchievement);

            if (playerAchievement is null || playerAchievement.Max <= 0)
            {
                return 0;
            }

            return (double)playerAchievement.Current / playerAchievement.Max;
        }
    }
}
