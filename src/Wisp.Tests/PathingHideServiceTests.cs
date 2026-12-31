using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Wisp.Models;
using Wisp.Services;
using Wisp.Tests.Fakes;
using Xunit;

namespace Wisp.Tests
{
    public class PathingHideServiceTests
    {
        private const int A = 100;

        private static readonly string[] All = { "a", "a.b", "a.b.c", "a.b.d", "a.x", "f", "f.g" };

        private readonly FakePathingBridge pathing = new FakePathingBridge();
        private readonly FakePackIndex index = new FakePackIndex();
        private readonly FakeTracker tracker = new FakeTracker();
        private readonly FakeMap map = new FakeMap();
        private readonly FakeSnapshotStore store = new FakeSnapshotStore();
        private readonly List<string> log = new List<string>();
        private PackItemsMode mode = PackItemsMode.Off;
        private ICollection<int> journal = new HashSet<int>();
        private HuntService hunt;

        public PathingHideServiceTests()
        {
            // Everything on (the pack default), as on the tester's install. A's route is a.b.c and a.b.d.
            this.index.Add(A, "a.b.c", "a.b.d");
            this.pathing.AddTree(All);
            foreach (var ns in All)
            {
                _ = this.pathing.Known.Add(ns);
            }
        }

        private PathingHideService Create()
        {
            this.hunt = new HuntService(this.pathing, this.index, this.tracker, this.map, () => this.mode, null, null);
            return new PathingHideService(this.pathing, this.hunt, this.store, () => Task.FromResult(this.journal), () => this.mode, () => Task.CompletedTask, this.log.Add);
        }

        private bool On(string ns) => this.pathing.IsOn(ns);

        // ---- Hide all ----

        [Fact]
        public async Task HideAll_SetsAnExplicitOffOnEveryCategory_AndRecordsTheStartState()
        {
            _ = this.pathing.Inactive.Add("f.g");
            var hide = this.Create();

            var result = await hide.HideAllAsync();

            Assert.Equal("Hid 6 items", result);
            Assert.All(All, ns => Assert.False(this.On(ns)));
            Assert.Equal(6, this.pathing.Sets.Count(s => s.Inactive));
            Assert.Equal(All.Where(ns => ns != "f.g").OrderBy(x => x), this.store.Stored.WasOn.OrderBy(x => x));
            Assert.Equal(new[] { "f.g" }, this.store.Stored.WasOff);
            Assert.Contains(this.log, l => l.Contains("ms"));
        }

        [Fact]
        public async Task HideAll_WritesTheSnapshotBeforeTurningAnythingOff()
        {
            var setsAtSave = -1;
            this.store.OnSave = () => setsAtSave = setsAtSave < 0 ? this.pathing.Sets.Count : setsAtSave;
            var hide = this.Create();

            _ = await hide.HideAllAsync();

            Assert.Equal(0, setsAtSave);
        }

        [Fact]
        public async Task HideAll_SnapshotCantBeSaved_HidesNothing()
        {
            this.store.FailSave = true;
            var hide = this.Create();

            var result = await hide.HideAllAsync();

            Assert.Empty(this.pathing.Sets);
            Assert.Contains("snapshot", result);
        }

        [Fact]
        public async Task HideAll_ThenReveal_TurnsOnTheLeafAndItsAncestorsOnly()
        {
            var hide = this.Create();
            _ = await hide.HideAllAsync();

            this.hunt.Peek(A);

            Assert.True(this.On("a") && this.On("a.b") && this.On("a.b.c") && this.On("a.b.d"));
            Assert.False(this.On("a.x"));
            Assert.False(this.On("f") || this.On("f.g"));
        }

        [Fact]
        public async Task HideAll_TrackedRoutesStayVisible_EvenWithAStaleEvaluatedView()
        {
            this.mode = PackItemsMode.Tracked;
            var hide = this.Create();
            this.tracker.TrackAchievement(A);

            // Pathing's evaluated view still says everything is on for the next 100 ms.
            this.pathing.StaleEvaluated = new HashSet<string>();
            _ = await hide.HideAllAsync();

            Assert.True(this.On("a") && this.On("a.b") && this.On("a.b.c") && this.On("a.b.d"));
            Assert.False(this.On("a.x") || this.On("f"));
        }

        [Fact]
        public async Task HideAll_OpenRevealStaysVisible_AndWispHeldNamespacesSnapshotAsWasOff()
        {
            foreach (var ns in new[] { "a", "a.b", "a.b.c", "a.b.d" })
            {
                _ = this.pathing.Inactive.Add(ns);
            }

            var hide = this.Create();
            this.hunt.Peek(A);

            _ = await hide.HideAllAsync();

            Assert.True(this.On("a.b.c") && this.On("a"));
            Assert.Contains("a.b.c", this.store.Stored.WasOff);
            Assert.DoesNotContain("a.b.c", this.store.Stored.WasOn);
            Assert.True(this.hunt.IsRevealed(A));
        }

        // ---- Restore ----

        [Fact]
        public async Task Restore_TurnsBackOnOnlyWhatWasOn_AndNeverTurnsAnythingOff()
        {
            // The data.bak case: a few explicit offs before the hide.
            _ = this.pathing.Inactive.Add("a.x");
            _ = this.pathing.Inactive.Add("f.g");
            var hide = this.Create();
            _ = await hide.HideAllAsync();

            // The player turns f.g on in Pathing meanwhile.
            _ = this.pathing.Inactive.Remove("f.g");
            this.pathing.Sets.Clear();

            var result = await hide.RestoreAsync();

            Assert.Equal("Restored 5 items", result);
            Assert.DoesNotContain(this.pathing.Sets, s => s.Inactive);
            Assert.False(this.On("a.x"));
            Assert.True(this.On("f.g"));
            Assert.True(this.On("a") && this.On("a.b.c") && this.On("f"));
            Assert.Null(this.store.Stored);
            Assert.False(hide.HasSnapshot);
        }

        [Fact]
        public async Task Restore_SkipsPacksThatArentLoaded_AndKeepsThemForLater()
        {
            var hide = this.Create();
            _ = await hide.HideAllAsync();
            _ = this.pathing.Tree.RemoveAll(t => t.Namespace.StartsWith("f"));

            var result = await hide.RestoreAsync();

            Assert.StartsWith("Restored 5 items", result);
            Assert.Contains("not loaded", result);
            Assert.DoesNotContain(this.pathing.Sets, s => s.Namespace == "f" && !s.Inactive);
            Assert.Equal(new[] { "f", "f.g" }, this.store.Stored.WasOn.OrderBy(x => x));
            Assert.True(hide.HasSnapshot);
        }

        [Fact]
        public async Task Restore_DropsWhatWasOnFromWispsRecords_SoAHideLaterLeavesItOn()
        {
            var hide = this.Create();
            _ = await hide.HideAllAsync();
            this.hunt.Peek(A);

            _ = await hide.RestoreAsync();
            this.hunt.Hide(A);

            Assert.True(this.On("a") && this.On("a.b") && this.On("a.b.c"));
        }

        [Fact]
        public async Task Restore_NothingStored_SaysSo()
        {
            var hide = this.Create();

            Assert.Equal("Nothing to restore", await hide.RestoreAsync());
            Assert.Empty(this.pathing.Sets);
        }

        // ---- Hide story items ----

        private void StoryTree()
        {
            this.pathing.Tree.Clear();
            this.pathing.Tree.AddRange(new[]
            {
                ("p", "Pack", -1),
                ("p.story", "Story", -1),
                ("p.story.e1", "Episode 1", -1),
                ("p.history", "A History Most Violent", -1),
                ("p.m", "Map", 1),
                ("p.m.c", "Child", -1),
                ("p.ins", "Mastery Insight", 2),
            });
            this.journal = new HashSet<int> { 1, 2 };
        }

        [Fact]
        public async Task HideStory_HidesStoryFoldersAndStoryJournalAchievements_Only()
        {
            this.StoryTree();
            var hide = this.Create();

            var result = await hide.HideStoryAsync();

            Assert.Equal("Hid 4 story items", result);
            Assert.Equal(new[] { "p.m", "p.m.c", "p.story", "p.story.e1" }, this.pathing.Sets.Select(s => s.Namespace).OrderBy(x => x));
            Assert.True(this.On("p") && this.On("p.history") && this.On("p.ins"));
        }

        [Fact]
        public async Task HideStory_NoStoryList_FallsBackToFolders()
        {
            this.StoryTree();
            this.journal = null;
            var hide = this.Create();

            var result = await hide.HideStoryAsync();

            Assert.StartsWith("Hid 2 story items", result);
            Assert.Contains("folder", result);
            Assert.True(this.On("p.m"));
        }

        [Fact]
        public async Task HideStory_ThenRestore_UndoesIt()
        {
            this.StoryTree();
            var hide = this.Create();
            _ = await hide.HideStoryAsync();

            _ = await hide.RestoreAsync();

            Assert.All(new[] { "p", "p.story", "p.story.e1", "p.m", "p.m.c" }, ns => Assert.True(this.On(ns)));
        }

        // ---- Not ready, Leave alone ----

        [Fact]
        public async Task PathingNotReady_NothingRecordedOrChanged()
        {
            this.pathing.TreeReady = false;
            var hide = this.Create();

            var result = await hide.HideAllAsync();

            Assert.NotNull(hide.Unavailable);
            Assert.Contains("Pathing", result);
            Assert.Empty(this.pathing.Sets);
            Assert.Equal(0, this.store.Saves);
        }

        [Fact]
        public async Task LeaveAlone_ButtonsDoNothing()
        {
            this.mode = PackItemsMode.LeaveAlone;
            var hide = this.Create();

            _ = await hide.HideAllAsync();
            _ = await hide.HideStoryAsync();

            Assert.NotNull(hide.Unavailable);
            Assert.Empty(this.pathing.Sets);
        }

        [Fact]
        public async Task SwitchingToLeaveAlone_RestoresTheSnapshot()
        {
            var hide = this.Create();
            _ = await hide.HideAllAsync();

            this.mode = PackItemsMode.LeaveAlone;
            hide.ModeChanged(PackItemsMode.Off, PackItemsMode.LeaveAlone);
            await hide.WaitIdleAsync();

            Assert.All(All, ns => Assert.True(this.On(ns)));
            Assert.Null(this.store.Stored);
        }

        [Fact]
        public async Task SwitchingToLeaveAlone_PathingNotReady_RestoresOnceItIs()
        {
            var hide = this.Create();
            _ = await hide.HideAllAsync();
            this.pathing.TreeReady = false;

            this.mode = PackItemsMode.LeaveAlone;
            hide.ModeChanged(PackItemsMode.Off, PackItemsMode.LeaveAlone);
            hide.Update();
            await hide.WaitIdleAsync();
            Assert.False(this.On("a"));

            this.pathing.TreeReady = true;
            hide.Update();
            await hide.WaitIdleAsync();

            Assert.All(All, ns => Assert.True(this.On(ns)));
        }

        // 0.31.0: for the usage stats.
        [Fact]
        public async Task EachButtonSaysItWasUsed_UnlessItCantRun()
        {
            var service = this.Create();
            var used = new List<UsageAction>();
            service.Used += used.Add;
            _ = await service.HideAllAsync();
            _ = await service.HideStoryAsync();
            _ = await service.RestoreAsync();
            this.mode = PackItemsMode.LeaveAlone;
            _ = await service.HideAllAsync();
            Assert.Equal(new[] { UsageAction.HideAll, UsageAction.HideStory, UsageAction.Restore }, used);
        }
    }
}
