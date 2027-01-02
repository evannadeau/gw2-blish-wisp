using Blish_HUD;
using Blish_HUD.Controls;
using Blish_HUD.Graphics.UI;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.Services;
using Wisp.UserInterface.Controls;
using Wisp.WikiData.Achievement;
using Gw2Sharp.WebApi.V2.Models;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.UserInterface.Views
{

    public class AchievementTrackerView : View
    {
        private static readonly Logger Logger = Logger.GetLogger<AchievementTrackerView>();

        private readonly SemaphoreSlim searchSemaphore = new SemaphoreSlim(1, 1);

        private readonly IAchievementItemOverviewFactory achievementItemOverviewFactory;
        private readonly IAchievementService achievementService;
        private readonly ITextureService textureService;
        private readonly AchievementBadges badges;
        private readonly BadgeFilterChoice filterChoice;
        private readonly PlayerActions playerActions;
        private Panel menuPanel;
        private Label nothingLeftLabel;

        // The list as it shows now; null before the first.
        private volatile CategoryList shown;
        private int listTicket;

        // Also of groups the filter leaves out for now.
        private readonly HashSet<Guid> openGroups = new HashSet<Guid>();
        private volatile bool closed;

        // The category on the right; null while that's a search, or nothing. isSearching: typed, and not shown yet.
        private AchievementCategory openCategory;
        private bool isSearching;
        private bool isPuttingUpList;

        // The text is new since the last search: another filter does the same search again, and that isn't one of the player's.
        private bool isNewText;

        // The page on the right as it was shown last. No title: there's none.
        private (string Title, IReadOnlyList<int> Ids) page;
        private ViewContainer selectedMenuItemView;

        private Task delayTask;
        private CancellationTokenSource delayCancellationToken;
        private TextBox searchBar;
        private const string LoadingMessage = "Loading achievements from the Guild Wars 2 API...";
        private const string LoadFailedMessage = "Couldn't get achievement data from the Guild Wars 2 API. Trying again in 5 minutes. Details are in the Blish log.";

        private Action apiAchievementsLoadedHandler;
        private Action apiAchievementsLoadFailedHandler;

        public AchievementTrackerView(
            IAchievementItemOverviewFactory achievementItemOverviewFactory,
            IAchievementService achievementService,
            ITextureService textureService,
            AchievementBadges badges,
            BadgeFilterChoice filterChoice,
            PlayerActions playerActions)
        {
            this.playerActions = playerActions;
            this.badges = badges;
            this.filterChoice = filterChoice;
            this.achievementItemOverviewFactory = achievementItemOverviewFactory;
            this.achievementService = achievementService;
            this.textureService = textureService;
        }

        protected override void Build(Container buildPanel)
        {
            // 0.12.19: the shared heading box, as on the other tabs. It replaces the category menu's "Achievements" panel
            // title, which would only repeat it.
            _ = new HeadingBar(buildPanel, MainWindowTabs.AllAchievements);
            var top = HeadingBarLayout.BodyTop;

            this.searchBar = new TextBox()
            {
                PlaceholderText = "Search (3 letters or more)",
                Width = Panel.MenuStandard.Size.X,
                Location = new Point(0, top),
                Parent = buildPanel,
            };

            this.searchBar.TextChanged += this.SearchBar_TextChanged;

            this.menuPanel = new Panel()
            {
                ShowBorder = true,
                Width = Panel.MenuStandard.Size.X,
                Height = buildPanel.ContentRegion.Height - top - this.searchBar.Height - 10,
                Location = new Point(0, top + this.searchBar.Height + 10),
                Parent = buildPanel,
                CanScroll = true,
            };

            this.nothingLeftLabel = new Label()
            {
                Parent = this.menuPanel,
                Location = new Point(10, 10),
                Width = this.menuPanel.ContentRegion.Width - 20,
                WrapText = true,
                AutoSizeHeight = true,
                Font = UiStyle.BodyFont,
                Visible = false,
            };

            UiStyle.ApplyShadow(this.nothingLeftLabel, UiStyle.TextSecondary);

            this.selectedMenuItemView = new ViewContainer()
            {
                FadeView = true,
                Parent = buildPanel,
                Size = new Point(buildPanel.ContentRegion.Width - this.menuPanel.Width, buildPanel.ContentRegion.Height - top),
                Location = new Point(this.menuPanel.Width, top),
            };

            // After the page, whose top row it shares, so it's the one that gets the clicks there.
            var filterDropdown = new BadgeFilterDropdown(this.filterChoice, BadgeFilterPlace.AllAchievements)
            {
                Parent = buildPanel,
                Location = new Point(this.menuPanel.Width, top),
            };

            filterDropdown.ValueChanged += (s, e) => this.ShowFiltered();

            this.achievementService.PlayerAchievementsLoaded += this.RefreshCounts;
            this.badges.Changed += this.Badges_Changed;

            var apiErrorLabel = new Label()
            {
                Text = LoadingMessage,
                Parent = buildPanel,
                Font = GameService.Content.DefaultFont18,
                AutoSizeHeight = true,
                Width = 250,
                WrapText = true,
                TextColor = Microsoft.Xna.Framework.Color.White,
            };

            apiErrorLabel.Visible = false;

            apiErrorLabel.Location = new Point(((this.selectedMenuItemView.Width - apiErrorLabel.Width) / 2) + this.selectedMenuItemView.Location.X, ((this.selectedMenuItemView.Height - apiErrorLabel.Height) / 2) + this.selectedMenuItemView.Location.Y);

            if (this.achievementService.AchievementGroups is null || this.achievementService.AchievementCategories is null)
            {
                this.apiAchievementsLoadedHandler = () =>
                {
                    // Fires on the API background thread; InitializeAchievementElements builds ~355
                    // MenuItems, so marshal to the main thread before touching any controls.
                    GameService.Overlay.QueueMainThreadUpdate(gameTime =>
                    {
                        apiErrorLabel.Visible = false;
                        this.searchBar.Enabled = true;
                        this.InitializeAchievementElements();
                    });
                };

                this.achievementService.ApiAchievementsLoaded += this.apiAchievementsLoadedHandler;

                // Loading is the normal state at startup; only a failed attempt turns it into an error.
                void ShowApiState()
                {
                    var failed = this.achievementService.ApiAchievementsFailed;
                    apiErrorLabel.Text = failed ? LoadFailedMessage : LoadingMessage;
                    apiErrorLabel.TextColor = failed ? Microsoft.Xna.Framework.Color.Red : Microsoft.Xna.Framework.Color.White;
                }

                this.apiAchievementsLoadFailedHandler = () => GameService.Overlay.QueueMainThreadUpdate(gameTime => ShowApiState());
                this.achievementService.ApiAchievementsLoadFailed += this.apiAchievementsLoadFailedHandler;

                ShowApiState();
                this.searchBar.Enabled = false;
                apiErrorLabel.Visible = true;
            }
            else
            {
                this.InitializeAchievementElements();
            }
        }

        protected override void Unload()
        {
            this.closed = true;
            this.achievementService.PlayerAchievementsLoaded -= this.RefreshCounts;
            this.badges.Changed -= this.Badges_Changed;

            if (this.apiAchievementsLoadedHandler != null)
            {
                this.achievementService.ApiAchievementsLoaded -= this.apiAchievementsLoadedHandler;
            }

            if (this.apiAchievementsLoadFailedHandler != null)
            {
                this.achievementService.ApiAchievementsLoadFailed -= this.apiAchievementsLoadFailedHandler;
            }

            this.delayCancellationToken?.Cancel();
            this.delayCancellationToken?.Dispose();
            this.searchSemaphore.Dispose();

            // Blish only takes the page with the cards off the window, without closing it.
            this.selectedMenuItemView?.Clear();

            base.Unload();
        }

        private void InitializeAchievementElements()
        {
            this.categories = this.achievementService.AchievementCategories.ToDictionary(x => x.Id, y => y);
            this.RefreshCategories();
        }

        // What matches isn't the same any more, so neither is the page beside the list. On any thread.
        private void Badges_Changed()
        {
            this.RefreshCounts();

            GameService.Overlay.QueueMainThreadUpdate(gameTime =>
            {
                var filter = this.filterChoice.Of(BadgeFilterPlace.AllAchievements);

                if (this.closed || filter == BadgeFilter.Everything)
                {
                    return;
                }

                if (this.openCategory is null || this.isSearching)
                {
                    this.StartSearch();
                }
                else if (!this.AchievementsOf(this.openCategory, filter).Select(a => a.Id).SequenceEqual(this.page.Ids))
                {
                    this.ShowOpenCategory();
                }
            });
        }

        // Something was finished. On any thread.
        private void RefreshCounts()
        {
            if (this.closed)
            {
                // Closed while Build was still running: Unload came before Build started listening.
                this.achievementService.PlayerAchievementsLoaded -= this.RefreshCounts;
                this.badges.Changed -= this.Badges_Changed;
                return;
            }

            if (this.filterChoice.Of(BadgeFilterPlace.AllAchievements) != BadgeFilter.Everything)
            {
                this.RefreshCategories();
            }
        }

        // Goes through every achievement and makes up to 366 menu items, so on a pool thread; the main thread only puts the list up.
        private void RefreshCategories()
        {
            if (this.categories is null)
            {
                return;
            }

            var ticket = Interlocked.Increment(ref this.listTicket);
            var filter = this.filterChoice.Of(BadgeFilterPlace.AllAchievements);

            _ = Task.Run(() =>
            {
                try
                {
                    var groups = this.ReadGroups(filter);
                    var before = this.shown;

                    // Only the counts are new: the player may be in the middle of the list.
                    var made = before != null && before.IsFor(groups) ? null : this.MakeList(groups, filter);

                    GameService.Overlay.QueueMainThreadUpdate(gameTime =>
                    {
                        if (this.closed || ticket != this.listTicket)
                        {
                            made?.Menu.Dispose();
                        }
                        else if (made != null)
                        {
                            this.ShowList(made, filter);
                        }
                        else if (this.shown == before)
                        {
                            foreach (var entry in groups.SelectMany(g => g.Categories))
                            {
                                before.CategoryItems[entry.Category.Id].Text = BadgeFilterRule.CategoryText(entry.Category.Name, filter, entry.Left);
                            }

                            // Two filters can both have nothing left.
                            this.SayNothingLeft(filter);
                        }
                        else
                        {
                            this.RefreshCategories();
                        }
                    });
                }
                catch (Exception ex)
                {
                    Logger.Warn(ex, "All achievements: the list of categories couldn't be worked out.");
                }
            });
        }

        private List<(AchievementGroup Group, List<(AchievementCategory Category, int Left)> Categories)> ReadGroups(BadgeFilter filter)
        {
            var groups = this.achievementService.AchievementGroups
                .OrderBy(x => x.Order)
                .Select(x => (Group: x, Categories: x.Categories.Where(this.categories.ContainsKey).Select(id => this.categories[id]).OrderBy(c => c.Order).AsEnumerable()))
                .ToList();

            if (filter == BadgeFilter.Everything)
            {
                return groups.Select(x => (x.Group, x.Categories.Select(c => (c, 0)).ToList())).ToList();
            }

            this.badges.LookUp(this.categories.Values.SelectMany(c => c.Achievements));

            var known = this.achievementService.AchievementsById;
            var hasProgress = this.achievementService.HasProgress;
            return BadgeFilterRule.Categories(
                groups,
                c => c.Achievements,
                id => known.ContainsKey(id) && this.badges.Of(id).Matches(filter),
                id => hasProgress && this.achievementService.HasFinishedAchievement(id));
        }

        // Not on the window yet.
        private CategoryList MakeList(List<(AchievementGroup Group, List<(AchievementCategory Category, int Left)> Categories)> groups, BadgeFilter filter)
        {
            var list = new CategoryList(
                new Menu()
                {
                    Size = this.menuPanel.ContentRegion.Size,
                    MenuItemHeight = MenuLineHeight,
                    CanSelect = true,
                },
                groups.Select(g => (g.Group.Id, (IEnumerable<int>)g.Categories.Select(c => c.Category.Id).ToList())).ToList());

            foreach (var (group, entries) in groups)
            {
                var groupItem = list.Menu.AddMenuItem(group.Name);
                list.GroupItems[group.Id] = groupItem;

                foreach (var (category, left) in entries)
                {
                    var item = new MenuItem(BadgeFilterRule.CategoryText(category.Name, filter, left), this.textureService.GetTexture(category.Icon))
                    {
                        Parent = groupItem
                    };

                    list.CategoryItems[category.Id] = item;
                    item.ItemSelected += (sender, e) => this.OpenCategory(category);
                }
            }

            return list;
        }

        // A new list each time: Blish's menu keeps room for entries that are hidden, and can't put one back in its place.
        private void ShowList(CategoryList list, BadgeFilter filter)
        {
            var before = this.shown;
            var linesBefore = new List<(Guid, int?)>();

            if (before != null)
            {
                this.openGroups.ExceptWith(before.GroupItems.Keys);
                this.openGroups.UnionWith(before.GroupItems.Where(g => !g.Value.Collapsed).Select(g => g.Key));
                linesBefore = CategoryListPlace.Lines(before.Groups, this.openGroups.Contains);
            }

            var lines = CategoryListPlace.Lines(list.Groups, this.openGroups.Contains);
            var offset = CategoryListPlace.Offset(linesBefore, lines, this.menuPanel.VerticalScrollOffset, MenuLineHeight);
            list.Menu.Parent = this.menuPanel;

            if (this.openCategory != null && list.CategoryItems.TryGetValue(this.openCategory.Id, out var open))
            {
                // Its page is open already.
                this.isPuttingUpList = true;
                open.Select();
                this.isPuttingUpList = false;
            }

            // Last, because selecting a category opens its group, which the player may have closed.
            foreach (var group in list.GroupItems)
            {
                group.Value.Collapsed = !this.openGroups.Contains(group.Key);
                group.Value.Invalidate();
            }

            before?.Menu.Dispose();
            this.shown = list;
            this.SayNothingLeft(filter);
            this.ScrollTo(offset, lines.Count * MenuLineHeight);
        }

        private void SayNothingLeft(BadgeFilter filter)
        {
            this.nothingLeftLabel.Visible = this.shown.GroupItems.Count == 0;
            this.nothingLeftLabel.Text = BadgeFilterRule.NothingLeft(filter);
        }

        // Blish's scroll bar goes to the top when the height of the list changes. It has to do that first, or it does it after the offset
        // is set (as in StoryView). The menu gets its height only with the next frame, so it's given here.
        private void ScrollTo(int offset, int listHeight)
        {
            this.shown.Menu.Height = listHeight;
            this.shown.Menu.Invalidate();

            var bar = this.menuPanel.Parent?.Children.ToArray().OfType<Scrollbar>().FirstOrDefault(b => b.AssociatedContainer == this.menuPanel);
            bar?.Invalidate();

            var range = listHeight - this.menuPanel.ContentRegion.Height;

            if (bar != null && offset > 0 && range > 0)
            {
                bar.ScrollDistance = MathHelper.Clamp((offset + 0.5f) / range, 0f, 1f);
            }
        }

        private List<AchievementTableEntry> AchievementsOf(AchievementCategory category, BadgeFilter filter)
        {
            var known = this.achievementService.AchievementsById;
            return category.Achievements
                .Where(id => known.ContainsKey(id) && this.badges.Of(id).Matches(filter))
                .Distinct()
                .Select(id => known[id])
                .ToList();
        }

        private void OpenCategory(AchievementCategory category)
        {
            if (this.isPuttingUpList)
            {
                return;
            }

            // A search still on its way would take this page's place.
            this.CancelSearch();
            this.isNewText = false;
            this.openCategory = category;
            var achievements = this.AchievementsOf(category, this.filterChoice.Of(BadgeFilterPlace.AllAchievements));
            this.ShowPage(category.Name, achievements.Select(x => (category, x)).ToList());
        }

        private void ShowPage(string title, List<(AchievementCategory Category, AchievementTableEntry Achievement)> achievements)
        {
            this.page = (title, achievements.Select(x => x.Achievement.Id).ToList());
            this.selectedMenuItemView.Clear();
            this.selectedMenuItemView.Show(this.achievementItemOverviewFactory.Create(achievements, title));
        }

        private void ClearPage()
        {
            this.openCategory = null;
            this.page = default;
            this.selectedMenuItemView.Clear();
        }

        // Another filter: the list, and what's open beside it.
        private void ShowFiltered()
        {
            this.RefreshCategories();

            if (this.openCategory is null || this.isSearching)
            {
                this.StartSearch();
            }
            else
            {
                this.ShowOpenCategory();
            }
        }

        // Again, or nothing if it has no match.
        private void ShowOpenCategory()
        {
            if (this.AchievementsOf(this.openCategory, this.filterChoice.Of(BadgeFilterPlace.AllAchievements)).Count > 0)
            {
                this.OpenCategory(this.openCategory);
            }
            else
            {
                this.ClearPage();
            }
        }

        private void SearchBar_TextChanged(object sender, System.EventArgs e)
        {
            this.isNewText = true;
            this.playerActions?.Typed();
            this.StartSearch();
        }

        private void StartSearch()
        {
            if (!this.searchBar.Enabled)
            {
                return;
            }

            this.CancelSearch();

            // Phase 56 (review item 5): read the TextBox here, on the main thread, rather than from the
            // worker the search runs on.
            var searchText = this.searchBar.Text;
            var filter = this.filterChoice.Of(BadgeFilterPlace.AllAchievements);

            this.isSearching = true;
            this.delayCancellationToken = new CancellationTokenSource();
            var token = this.delayCancellationToken.Token;
            this.delayTask = Task.Run(() => this.DelaySeach(searchText, filter, token), token);
        }

        private void CancelSearch()
        {
            this.isSearching = false;

            if (this.delayTask != null)
            {
                this.delayCancellationToken.Cancel();
                this.delayCancellationToken.Dispose();
                this.delayTask = null;
                this.delayCancellationToken = null;
            }
        }

        private async Task DelaySeach(string searchText, BadgeFilter filter, CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(300, cancellationToken);
                await this.SearchAsync(searchText, filter, cancellationToken);
            }
            catch (OperationCanceledException) { }
        }

        private const int MenuLineHeight = 40;
        private const int MinSearchLength = 3;
        private const int MaxSearchResults = 200;

        private Dictionary<int, AchievementCategory> categories;

        private async Task SearchAsync(string searchText, BadgeFilter filter, CancellationToken cancellationToken)
        {
            await this.searchSemaphore.WaitAsync(cancellationToken);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                // A letter or two is in most names, and every card takes time to build.
                if (searchText is null || searchText.Trim().Length < MinSearchLength)
                {
                    GameService.Overlay.QueueMainThreadUpdate(gameTime =>
                    {
                        if (!cancellationToken.IsCancellationRequested)
                        {
                            this.isSearching = false;
                            this.ClearPage();
                        }
                    });
                    return;
                }

                var searchedAchievements = new List<(AchievementCategory Category, AchievementTableEntry Achievement)>();

                foreach (var category in this.categories.Values)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    foreach (var categoryAchievement in this.AchievementsOf(category, filter).Where(x => x.Name.ToUpper().Contains(searchText.ToUpper())))
                    {
                        searchedAchievements.Add((category, categoryAchievement));
                    }
                }

                var title = searchText;

                if (searchedAchievements.Count > MaxSearchResults)
                {
                    title = $"{searchText} (first {MaxSearchResults} of {searchedAchievements.Count})";
                    searchedAchievements = searchedAchievements
                        .OrderBy(x => !x.Achievement.Name.StartsWith(searchText, StringComparison.OrdinalIgnoreCase))
                        .ThenBy(x => x.Achievement.Name)
                        .Take(MaxSearchResults)
                        .ToList();
                }

                // Phase 56 (review item 5): the filtering above is fine on the worker; showing the view
                // builds a Dropdown, a CardGrid and every card, which is main-thread work -- same hop the
                // ApiAchievementsLoaded handler in Build already makes.
                GameService.Overlay.QueueMainThreadUpdate(gameTime =>
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        return;
                    }

                    this.isSearching = false;

                    if (this.isNewText)
                    {
                        this.isNewText = false;
                        this.playerActions?.Searched();
                    }

                    // The same results are up already: the player may be in the middle of them.
                    if (this.openCategory is null && this.page.Title == title && this.page.Ids.SequenceEqual(searchedAchievements.Select(x => x.Achievement.Id)))
                    {
                        return;
                    }

                    this.openCategory = null;
                    this.ShowPage(title, searchedAchievements);
                });
            }
            finally
            {
                _ = this.searchSemaphore.Release();
            }
        }

        private sealed class CategoryList
        {
            public CategoryList(Menu menu, IReadOnlyList<(Guid Group, IEnumerable<int> Categories)> groups)
            {
                this.Menu = menu;
                this.Groups = groups;
            }

            // In the order of the list.
            public IReadOnlyList<(Guid Group, IEnumerable<int> Categories)> Groups { get; }

            public Menu Menu { get; }

            public Dictionary<int, MenuItem> CategoryItems { get; } = new Dictionary<int, MenuItem>();

            public Dictionary<Guid, MenuItem> GroupItems { get; } = new Dictionary<Guid, MenuItem>();

            public bool IsFor(List<(AchievementGroup Group, List<(AchievementCategory Category, int Left)> Categories)> groups)
                => this.CategoryItems.Keys.ToHashSet().SetEquals(groups.SelectMany(g => g.Categories).Select(c => c.Category.Id));
        }
    }
}
