using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Wisp.Models;
using Wisp.Models.Persistence;
using Wisp.Services;
using Wisp.Tests.Fakes;
using Xunit;

namespace Wisp.Tests
{
    public class PathingProfileServiceTests
    {
        private const int Route = 1;
        private const int Other = 2;

        private static readonly string[] All = { "a", "a.b", "a.c", "s", "s.t", "r", "r.x", "r.y" };

        private readonly FakePathingBridge pathing = new FakePathingBridge();
        private readonly FakePackIndex packs = new FakePackIndex();
        private readonly FakeMap map = new FakeMap();
        private readonly FakeProfileStore store = new FakeProfileStore();
        private readonly FakeSnapshotStore snapshots = new FakeSnapshotStore();
        private readonly List<string> log = new List<string>();
        private FakeTracker tracker = new FakeTracker();
        private PackItemsMode mode = PackItemsMode.Tracked;
        private string name = "Ann";
        private HuntService hunt;
        private PathingHideService hide;
        private PathingProfileService service;

        public PathingProfileServiceTests()
        {
            // Everything on except the routes' own folder.
            this.pathing.AddTree(All);
            this.pathing.Inactive.UnionWith(new[] { "r", "r.x", "r.y" });
            this.packs.Add(Route, "r.x");
            this.packs.Add(Other, "r.y");
            this.Start();
        }

        // Wisp starting: new services over what's in Pathing and in the files.
        private void Start()
        {
            this.service?.Dispose();
            var hunt = new HuntService(this.pathing, this.packs, this.tracker, this.map, () => this.mode, null, null);

            if (this.hunt != null)
            {
                hunt.Load(this.hunt.HuntEnabledNamespaces, this.hunt.PackItemsRevealed, false, this.hunt.RevealedIds);
                this.hunt.Dispose();
            }

            this.hunt = hunt;
            this.hide = new PathingHideService(this.pathing, this.hunt, this.snapshots, null, () => this.mode, null, this.log.Add);
            this.service = new PathingProfileService(this.pathing, this.hunt, this.hide, this.store, () => this.mode, () => this.name, null, this.log.Add);
            this.service.Load();
            this.hunt.SettleLastSession();
        }

        private async Task Tick(double seconds = 0.1)
        {
            this.service.Update(seconds);
            await this.hide.WaitIdleAsync();
        }

        private async Task Play(string character)
        {
            this.name = character;
            await this.Tick();
        }

        // The player's own clicks in Pathing.
        private void TurnOff(params string[] namespaces) => this.pathing.Inactive.UnionWith(namespaces);

        private void TurnOn(params string[] namespaces) => this.pathing.Inactive.ExceptWith(namespaces);

        private void AssertOff(params string[] off) => Assert.Equal(off.OrderBy(x => x, StringComparer.Ordinal), this.pathing.Inactive.OrderBy(x => x, StringComparer.Ordinal));

        private string Id(string profile) => this.service.Profiles.Single(p => p.Name == profile).Id;

        private async Task WaitForPass()
        {
            for (var i = 0; i < 500 && this.pathing.PassesWaiting == 0; i++)
            {
                await Task.Delay(10);
            }

            Assert.Equal(1, this.pathing.PassesWaiting);
        }

        private async Task WaitUntil(Func<bool> done)
        {
            for (var i = 0; i < 500 && !done(); i++)
            {
                await Task.Delay(10);
            }

            Assert.True(done());
        }

        // ---- One profile for everyone ----

        [Fact]
        public async Task NothingHappensUntilItsUsed()
        {
            foreach (var character in new[] { "Ann", "Bo", null, "Ann" })
            {
                await this.Play(character);
            }

            Assert.Equal(0, this.store.Writes);
            Assert.Empty(this.pathing.Sets);
            Assert.Equal("Main", this.service.Loaded.Name);
        }

        [Fact]
        public async Task EachProfileKeepsWhatWasChangedInIt()
        {
            _ = await this.service.CopyAsync();
            Assert.Equal("Main copy", this.service.Loaded.Name);
            Assert.Empty(this.pathing.Sets);
            this.TurnOff("s", "s.t");

            Assert.Equal("Loaded Main", await this.service.LoadProfileAsync(this.Id("Main")));
            this.AssertOff("r", "r.x", "r.y");
            this.TurnOff("a.b");
            this.TurnOn("r");

            _ = await this.service.LoadProfileAsync(this.Id("Main copy"));
            this.AssertOff("r", "r.x", "r.y", "s", "s.t");
            _ = await this.service.LoadProfileAsync(this.Id("Main"));
            this.AssertOff("a.b", "r.x", "r.y");
        }

        [Fact]
        public async Task OnlyWhatDiffersIsSet_ParentsFirst()
        {
            _ = await this.service.CopyAsync();
            this.TurnOff("s", "s.t");
            _ = await this.service.LoadProfileAsync(this.Id("Main"));
            Assert.Equal(new[] { ("s", false), ("s.t", false) }, this.pathing.Sets);
        }

        [Theory]
        [InlineData(true, false, false, false)]
        [InlineData(false, true, false, false)]
        [InlineData(false, false, true, false)]
        [InlineData(false, false, false, true)]
        public async Task AFileThatCantBeUsedNowChangesNothing(bool save, bool indexSave, bool load, bool snapshot)
        {
            _ = await this.service.CopyAsync();
            this.TurnOff("s");
            _ = await this.hide.HideAllAsync();
            this.TurnOn("s");
            this.pathing.Sets.Clear();
            (this.store.FailSave, this.store.FailIndexSave, this.store.FailLoad, this.snapshots.FailSave) = (save, indexSave, load, snapshot);

            // Main has nothing to restore, so its snapshot is a delete.
            this.snapshots.FailDelete = snapshot;
            var line = await this.service.LoadProfileAsync(this.Id("Main"));

            Assert.Contains("nothing was changed", line);
            Assert.Empty(this.pathing.Sets);
            Assert.Equal("Main copy", this.service.Loaded.Name);
            Assert.True(this.hide.HasSnapshot);
            Assert.Equal(this.Id("Main copy"), this.store.Index.Live);

            (this.store.FailSave, this.store.FailIndexSave, this.store.FailLoad, this.snapshots.FailSave, this.snapshots.FailDelete) = (false, false, false, false, false);
            _ = await this.service.LoadProfileAsync(this.Id("Main"));
            this.AssertOff("r", "r.x", "r.y");
            _ = await this.service.LoadProfileAsync(this.Id("Main copy"));
            this.AssertOff(All.Where(ns => ns != "s").ToArray());
        }

        [Fact]
        public async Task RenameKeepsNamesApart()
        {
            _ = await this.service.CopyAsync();
            _ = await this.service.RenameAsync(this.service.Loaded.Id, "  main ");
            Assert.Equal("main 2", this.service.Loaded.Name);
            _ = await this.service.RenameAsync(this.service.Loaded.Id, "Story   run");
            Assert.Equal("Story run", this.service.Loaded.Name);
            _ = await this.service.RenameAsync(this.service.Loaded.Id, "  ");
            Assert.Equal("Story run", this.service.Loaded.Name);
            Assert.Equal(new[] { "Main", "Story run" }, this.store.Index.Profiles.Select(p => p.Name));
        }

        [Fact]
        public async Task DeleteLoadsTheFirstOfTheOthers()
        {
            _ = await this.service.CopyAsync();
            this.TurnOff("s");
            _ = await this.service.DeleteAsync();
            this.AssertOff("r", "r.x", "r.y");
            Assert.Equal("Main", Assert.Single(this.service.Profiles).Name);
            Assert.Equal(this.Id("Main"), Assert.Single(this.store.Files).Key);

            Assert.Contains("can't be deleted", await this.service.DeleteAsync());
            Assert.Single(this.service.Profiles);
        }

        // ---- A layer per character ----

        [Fact]
        public async Task CharactersShareAProfileWithTheirOwnChangesOnTop()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            this.TurnOff("s");
            await this.Play("Bo");
            this.AssertOff("r", "r.x", "r.y");
            this.TurnOff("a.b");
            this.TurnOn("r");

            await this.Play("Ann");
            this.AssertOff("r", "r.x", "r.y", "s");
            await this.Play("Bo");
            this.AssertOff("a.b", "r.x", "r.y");
        }

        [Fact]
        public async Task AddToTheProfileReachesTheOthers_ExceptWhereTheyDiffer()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            await this.Play("Bo");
            this.TurnOff("a.b");
            this.TurnOn("r.y");
            await this.Play("Cy");
            this.TurnOff("s", "a.b");
            this.TurnOn("r");

            _ = await this.service.AddLayerToProfileAsync();
            this.AssertOff("a.b", "r.x", "r.y", "s");
            this.service.PollLayerCount();
            Assert.Equal(0, this.service.LayerCount);

            // Ann has nothing of her own; Bo keeps r.y.
            await this.Play("Ann");
            this.AssertOff("a.b", "r.x", "r.y", "s");
            await this.Play("Bo");
            this.AssertOff("a.b", "r.x", "s");

            // Bo's a.b says the same as the profile by now, so it's no change of Bo's any more.
            this.service.PollLayerCount();
            Assert.Equal(1, this.service.LayerCount);
        }

        [Fact]
        public async Task DropGoesBackToTheProfile_AndStaysDropped()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            this.TurnOff("s");
            await this.Play("Bo");
            await this.Play("Ann");
            this.AssertOff("r", "r.x", "r.y", "s");

            _ = await this.service.DropLayerAsync();
            this.AssertOff("r", "r.x", "r.y");
            await this.Play("Bo");
            await this.Play("Ann");
            this.AssertOff("r", "r.x", "r.y");
        }

        [Fact]
        public async Task AnotherProfileStartsAnEmptyLayer_AndTheOldOneIsKept()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            this.TurnOff("s");
            _ = await this.service.CopyAsync();
            this.service.PollLayerCount();
            Assert.Equal(0, this.service.LayerCount);
            this.TurnOff("a");

            _ = await this.service.LoadProfileAsync(this.Id("Main"));
            this.AssertOff("r", "r.x", "r.y", "s");
            this.service.PollLayerCount();
            Assert.Equal(1, this.service.LayerCount);

            // Bo is on Main, Ann goes back to the copy she used last.
            _ = await this.service.LoadProfileAsync(this.Id("Main copy"));
            await this.Play("Bo");
            _ = await this.service.LoadProfileAsync(this.Id("Main"));
            this.AssertOff("r", "r.x", "r.y");
            await this.Play("Ann");
            Assert.Equal("Main copy", this.service.Loaded.Name);
            this.AssertOff("a", "r", "r.x", "r.y", "s");
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ANewCharacterGetsThePickedProfile_OrTheLoadedOne(bool picked)
        {
            _ = await this.service.CopyAsync();
            this.TurnOff("s");
            _ = await this.service.SetPerCharacterAsync(true);
            _ = await this.service.SetNewCharactersAsync(picked ? this.Id("Main") : null);
            await this.Play("New");
            Assert.Equal(picked ? "Main" : "Main copy", this.service.Loaded.Name);
            this.AssertOff(picked ? new[] { "r", "r.x", "r.y" } : new[] { "r", "r.x", "r.y", "s" });
        }

        [Fact]
        public async Task DeletingAProfileMovesEveryCharacterOffIt()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            _ = await this.service.CopyAsync();
            _ = await this.service.SetNewCharactersAsync(this.Id("Main copy"));
            this.TurnOff("s");
            await this.Play("Bo");
            this.TurnOff("a");
            Assert.Equal("Main copy", this.service.Loaded.Name);

            _ = await this.service.DeleteAsync();
            Assert.Null(this.service.NewCharacters);
            await this.Play("Ann");
            Assert.Equal("Main", this.service.Loaded.Name);
            this.AssertOff("r", "r.x", "r.y");
            Assert.Single(this.store.Files);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        public async Task NoCharacterChangesNothing(string none)
        {
            _ = await this.service.SetPerCharacterAsync(true);
            var writes = this.store.Writes;
            await this.Play(none);
            Assert.Equal(writes, this.store.Writes);
        }

        [Fact]
        public async Task TurnedOnAtCharacterSelect_TheFirstCharacterKeepsWhatsOn()
        {
            this.name = null;
            _ = await this.service.SetPerCharacterAsync(true);
            this.TurnOff("s");
            await this.Play("Ann");
            this.AssertOff("r", "r.x", "r.y", "s");
            await this.Play("Bo");
            this.AssertOff("r", "r.x", "r.y");
        }

        [Fact]
        public async Task CloseOnOneCharacterAndStartOnAnother()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            await this.Play("Bo");
            this.TurnOff("a.b");
            await this.Play("Ann");
            await this.Tick(11);
            this.TurnOff("s");

            this.name = "Bo";
            this.Start();
            await this.Tick();
            this.AssertOff("a.b", "r", "r.x", "r.y");
            await this.Play("Ann");
            this.AssertOff("r", "r.x", "r.y", "s");
        }

        [Fact]
        public async Task ASwitchWaitsForPathing()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            this.TurnOff("s");
            this.pathing.IsLoading = true;
            await this.Play("Bo");
            this.AssertOff("r", "r.x", "r.y", "s");
            this.pathing.IsLoading = false;
            await this.Tick();
            this.AssertOff("r", "r.x", "r.y");
        }

        // ---- 0.28.0: off on one character and on again, the table in docs/PROFILES-PAGE-DESIGN.md ----

        private const string Main = "Main";

        private int Count()
        {
            this.service.PollLayerCount();
            return this.service.LayerCount ?? -1;
        }

        // Bo has a.b off, and Ann s. Ann is on.
        private async Task TwoLayersOnAnn()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            await this.Play("Bo");
            this.TurnOff("a.b");
            await this.Play("Ann");
            this.TurnOff("s");
            await this.Tick(11);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task OffOnOneAndOnAgainOnAnother_ItsChangesComeBack(bool restart)
        {
            await this.TwoLayersOnAnn();
            _ = await this.service.SetPerCharacterAsync(false);
            this.AssertOff("r", "r.x", "r.y", "s");
            await this.Play("Bo");
            this.AssertOff("r", "r.x", "r.y", "s");

            if (restart)
            {
                this.Start();
                await this.Tick();
            }

            _ = await this.service.SetPerCharacterAsync(true);
            this.AssertOff("a.b", "r", "r.x", "r.y", "s");
            Assert.Equal(1, this.Count());

            // Ann's change is the profile's, and not hers any more.
            await this.Play("Ann");
            this.AssertOff("r", "r.x", "r.y", "s");
            Assert.Equal(0, this.Count());
            await this.Play("Bo");
            this.AssertOff("a.b", "r", "r.x", "r.y", "s");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task OffAndOnAgainOnTheSameOne_WhatsOnNowStays(bool restart)
        {
            await this.TwoLayersOnAnn();
            _ = await this.service.SetPerCharacterAsync(false);
            this.TurnOn("s");
            this.TurnOff("a.c");

            if (restart)
            {
                this.Start();
                await this.Tick();
            }

            _ = await this.service.SetPerCharacterAsync(true);
            this.AssertOff("a.c", "r", "r.x", "r.y");
            Assert.Equal(0, this.Count());
            await this.Play("Bo");
            this.AssertOff("a.b", "a.c", "r", "r.x", "r.y");
        }

        // The changes on a profile that wasn't loaded when it was turned off were never part of anything.
        [Fact]
        public async Task OffAndOnAgainWithAnotherProfileLoaded_TheChangesOnThatOneComeBack()
        {
            await this.TwoLayersOnAnn();
            _ = await this.service.CopyAsync();
            _ = await this.service.SetPerCharacterAsync(false);
            _ = await this.service.LoadProfileAsync(this.Id(Main));
            this.AssertOff("r", "r.x", "r.y");
            _ = await this.service.SetPerCharacterAsync(true);
            Assert.Equal(Main, this.service.Loaded.Name);
            this.AssertOff("r", "r.x", "r.y", "s");
            Assert.Equal(1, this.Count());
        }

        // Turned on at character select, so what's changed before the character is there is that character's, along with its own.
        [Fact]
        public async Task OnAgainAtCharacterSelect_WhatChangedSinceStaysToo()
        {
            await this.TwoLayersOnAnn();
            _ = await this.service.SetPerCharacterAsync(false);
            this.name = null;
            _ = await this.service.SetPerCharacterAsync(true);
            this.AssertOff("r", "r.x", "r.y", "s");
            this.TurnOff("a.c");
            this.TurnOn("s");
            await this.Play("Bo");
            this.AssertOff("a.b", "a.c", "r", "r.x", "r.y");
            Assert.Equal(3, this.Count());
            await this.Play("Ann");
            this.AssertOff("r", "r.x", "r.y", "s");
        }

        [Fact]
        public async Task OnAgain_WhatRestoreGoesByComesBack()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            await this.Play("Bo");
            _ = await this.hide.HideAllAsync();
            await this.Play("Ann");
            _ = await this.service.SetPerCharacterAsync(false);
            Assert.False(this.hide.HasSnapshot);
            this.name = null;
            _ = await this.service.SetPerCharacterAsync(true);
            this.pathing.AddTree("n");
            _ = await this.hide.HideAllAsync();

            await this.Play("Bo");
            this.AssertOff(All.Append("n").ToArray());
            _ = await this.hide.RestoreAsync();
            this.AssertOff("r", "r.x", "r.y");
        }

        // Bo hid everything before the box was turned off, and "n" is new and was hidden while it was off. Restore on Bo brings all of it
        // back, whichever way he gets there.
        [Theory]
        [InlineData("on Bo")]
        [InlineData("after a restart")]
        [InlineData("at character select")]
        [InlineData("on Ann, then to Bo")]
        [InlineData("cut off halfway")]
        public async Task HiddenWhileOff_RestoreBringsItBackToo(string onAgain)
        {
            _ = await this.service.SetPerCharacterAsync(true);
            await this.Play("Bo");
            _ = await this.hide.HideAllAsync();
            await this.Play("Ann");
            _ = await this.service.SetPerCharacterAsync(false);
            this.pathing.AddTree("n");
            _ = await this.hide.HideAllAsync();
            this.name = onAgain.StartsWith("on Ann") ? "Ann" : onAgain == "at character select" ? null : "Bo";

            if (onAgain == "after a restart")
            {
                await this.Tick(11);
                this.Start();
                await this.Tick();
            }

            if (onAgain == "cut off halfway")
            {
                // Something for the pass to turn off.
                this.TurnOn("s");
                this.pathing.HoldPasses = true;
                _ = this.service.SetPerCharacterAsync(true);
                await this.WaitForPass();
                this.pathing.HoldPasses = false;
                this.Start();
                await this.Tick();
            }
            else
            {
                _ = await this.service.SetPerCharacterAsync(true);
            }

            await this.Play("Bo");
            this.AssertOff(this.pathing.Tree.Select(t => t.Namespace).ToArray());
            _ = await this.hide.RestoreAsync();
            this.AssertOff("r", "r.x", "r.y");

            // And Ann can still restore hers.
            await this.Play("Ann");
            _ = await this.hide.RestoreAsync();
            Assert.False(this.pathing.Inactive.Contains("n"));
            Assert.False(this.pathing.Inactive.Contains("a"));
        }

        // A profile that wasn't loaded when the box was turned off, with a Hide of the character's own on it.
        [Fact]
        public async Task HiddenWhileOffOnAnotherProfile_RestoreBringsItBackToo()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            _ = await this.hide.HideAllAsync();
            _ = await this.service.CopyAsync();
            _ = await this.service.SetPerCharacterAsync(false);
            _ = await this.service.LoadProfileAsync(this.Id(Main));
            this.AssertOff("r", "r.x", "r.y");
            this.pathing.AddTree("n");
            _ = await this.hide.HideAllAsync();
            _ = await this.service.SetPerCharacterAsync(true);
            _ = await this.hide.RestoreAsync();
            this.AssertOff("r", "r.x", "r.y");
        }

        // Bo restored the profile's Hide for himself, so what he keeps is an empty record. It says nothing about a later Hide.
        [Fact]
        public async Task HiddenWhileOff_AfterARestoreOfHisOwn_RestoreBringsItBack()
        {
            _ = await this.hide.HideAllAsync();
            _ = await this.service.SetPerCharacterAsync(true);
            await this.Play("Bo");
            _ = await this.hide.RestoreAsync();
            this.TurnOff("a.b");
            await this.Play("Ann");
            _ = await this.service.SetPerCharacterAsync(false);
            this.pathing.AddTree("n");
            _ = await this.hide.HideAllAsync();
            await this.Play("Bo");
            _ = await this.service.SetPerCharacterAsync(true);
            Assert.True(this.pathing.Inactive.Contains("n"));
            Assert.True(this.hide.HasSnapshot);
            _ = await this.hide.RestoreAsync();
            Assert.False(this.pathing.Inactive.Contains("n"));
        }

        // What Bo turned off himself, before anything was hidden, isn't something a Hide turned off for him.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task HiddenWhileOff_RestoreLeavesWhatHeTurnedOffHimself(bool hidBefore)
        {
            _ = await this.service.SetPerCharacterAsync(true);
            await this.Play("Bo");
            this.TurnOff("a.b");
            _ = hidBefore ? await this.hide.HideAllAsync() : null;
            await this.Play("Ann");
            _ = await this.service.SetPerCharacterAsync(false);
            _ = await this.hide.HideAllAsync();
            await this.Play("Bo");
            _ = await this.service.SetPerCharacterAsync(true);
            _ = await this.hide.RestoreAsync();
            this.AssertOff("a.b", "r", "r.x", "r.y");
        }

        // Known gap (docs/BACKLOG.md), not what's wanted: once Bo's changes are saved again, his own a.b and the Hide's look the same, so
        // Restore turns a.b on. When this fails because a.b stays off, the gap is closed: change the test and the docs.
        [Fact]
        public async Task KnownGap_AfterASecondSave_RestoreTurnsOnWhatHeTurnedOffHimself()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            await this.Play("Bo");
            this.TurnOff("a.b");
            _ = await this.hide.HideAllAsync();
            await this.Play("Ann");
            _ = await this.service.SetPerCharacterAsync(false);
            _ = await this.hide.HideAllAsync();
            await this.Play("Bo");
            _ = await this.service.SetPerCharacterAsync(true);

            // Away and back before Restore.
            await this.Play("Ann");
            await this.Play("Bo");
            _ = await this.hide.RestoreAsync();
            this.AssertOff("r", "r.x", "r.y");
        }

        // The steps the operator tries in game: M1 is a.c, which went into the profile from Ann, and M2 is a.b, Bo's own.
        [Fact]
        public async Task HiddenOnBothCharacters_TheInGameSteps()
        {
            _ = await this.service.CopyAsync();
            _ = await this.service.SetPerCharacterAsync(true);
            this.TurnOff("a.c");
            await this.Play("Bo");
            this.TurnOff("a.b");
            await this.Play("Ann");
            _ = await this.service.SetPerCharacterAsync(false);
            await this.Play("Bo");
            _ = await this.service.SetPerCharacterAsync(true);
            await this.Play("Ann");

            await this.Play("Bo");
            _ = await this.hide.HideAllAsync();
            await this.Play("Ann");
            Assert.Equal(0, this.Count());
            _ = await this.service.SetPerCharacterAsync(false);
            _ = await this.hide.HideAllAsync();
            await this.Play("Bo");
            _ = await this.service.SetPerCharacterAsync(true);
            _ = await this.hide.RestoreAsync();
            this.AssertOff("a.b", "a.c", "r", "r.x", "r.y");
        }

        // A new category that's hidden before the other profile has seen it: the Hide belongs to the one it was made on.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ANewCategoryHiddenOnOneProfile_IsOnInTheOther(bool restart)
        {
            _ = await this.service.CopyAsync();
            this.pathing.AddTree("n");
            _ = await this.hide.HideAllAsync();

            if (restart)
            {
                await this.Tick(11);
                this.Start();
                await this.Tick();
            }

            _ = await this.service.LoadProfileAsync(this.Id(Main));
            this.AssertOff("r", "r.x", "r.y");
            _ = await this.service.LoadProfileAsync(this.Id("Main copy"));
            this.AssertOff(All.Append("n").ToArray());
            _ = await this.hide.RestoreAsync();
            this.AssertOff("r", "r.x", "r.y");
        }

        [Fact]
        public async Task ANewCategoryHiddenOnOneProfile_IsOnInTheOther_AlsoWhenTheSwitchIsCutOff()
        {
            _ = await this.service.CopyAsync();
            this.pathing.AddTree("n");
            _ = await this.hide.HideAllAsync();
            this.pathing.HoldPasses = true;
            _ = this.service.LoadProfileAsync(this.Id(Main));
            await this.WaitForPass();
            this.pathing.HoldPasses = false;
            this.Start();
            await this.Tick();
            this.AssertOff("r", "r.x", "r.y");
        }

        // Closed right after a switch, the profile is put on again at the next start. What was hidden in between comes back with it.
        [Fact]
        public async Task HiddenJustBeforeARestart_NothingStaysOffForGood()
        {
            _ = await this.service.CopyAsync();
            _ = await this.service.LoadProfileAsync(this.Id(Main));
            this.pathing.AddTree("n");
            _ = await this.hide.HideAllAsync();
            this.Start();
            await this.Tick();
            this.AssertOff("r", "r.x", "r.y");
        }

        // A new category that Bo hides before Wisp has seen it on: it's hidden for Bo, and on for Ann.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task ANewCategoryHiddenOnOneCharacter_IsOnlyHiddenThere(bool atCharacterSelect)
        {
            _ = await this.service.SetPerCharacterAsync(true);
            await this.Play("Bo");
            this.TurnOff("s");

            if (atCharacterSelect)
            {
                await this.Play("Ann");
                _ = await this.service.SetPerCharacterAsync(false);
                this.name = null;
                _ = await this.service.SetPerCharacterAsync(true);
            }

            this.pathing.AddTree("n");
            _ = await this.hide.HideAllAsync();
            await this.Play("Bo");
            await this.Play("Ann");
            this.AssertOff("r", "r.x", "r.y");
            await this.Play("Bo");
            Assert.True(this.pathing.Inactive.Contains("n"));
            _ = await this.hide.RestoreAsync();
            this.AssertOff("r", "r.x", "r.y", "s");
        }

        // The pass that brings Bo's changes back is cut off after its first half, and Blish starts again.
        [Fact]
        public async Task OnAgain_CutOffHalfway_IsFinishedAtTheNextStart()
        {
            await this.TwoLayersOnAnn();
            await this.Play("Bo");
            this.TurnOn("r");
            await this.Play("Ann");
            _ = await this.service.SetPerCharacterAsync(false);
            this.name = "Bo";
            this.pathing.HoldPasses = true;
            _ = this.service.SetPerCharacterAsync(true);
            await this.WaitForPass();
            this.pathing.RunPass();
            this.pathing.HoldPasses = false;
            this.Start();
            await this.Tick();
            this.AssertOff("a.b", "r.x", "r.y", "s");
            Assert.Equal("Bo", this.service.LiveCharacter);
            Assert.Equal(2, this.Count());
            await this.Play("Ann");
            this.AssertOff("r", "r.x", "r.y", "s");
        }

        [Fact]
        public async Task OnAgain_TheCharacterChangesDuringIt()
        {
            await this.TwoLayersOnAnn();
            _ = await this.service.SetPerCharacterAsync(false);
            this.name = "Bo";
            this.pathing.HoldPasses = true;
            var on = this.service.SetPerCharacterAsync(true);
            await this.WaitForPass();
            this.name = "Ann";
            this.service.Update(0.1);
            this.pathing.HoldPasses = false;
            this.pathing.RunPass();
            await this.WaitUntil(() => on.IsCompleted);
            await this.Tick();
            this.AssertOff("r", "r.x", "r.y", "s");
            Assert.Equal(0, this.Count());
            await this.Play("Bo");
            this.AssertOff("a.b", "r", "r.x", "r.y", "s");
        }

        // Another program has the file open: nothing is decided from that, and it's tried again.
        [Fact]
        public async Task OnAgain_ChangesThatCantBeReadNow_ArentLost()
        {
            await this.TwoLayersOnAnn();
            _ = await this.service.SetPerCharacterAsync(false);
            this.name = "Bo";
            this.store.FailLoad = true;
            _ = await this.service.SetPerCharacterAsync(true);
            this.AssertOff("r", "r.x", "r.y", "s");
            Assert.Null(this.service.LiveCharacter);

            this.store.FailLoad = false;
            await this.Tick(31);
            this.AssertOff("a.b", "r", "r.x", "r.y", "s");
        }

        // Turning it off stops at each of its steps: it's still on then, and nobody's changes are gone.
        [Theory]
        [InlineData(true, false, false)]
        [InlineData(false, true, false)]
        [InlineData(false, false, true)]
        public async Task Off_StoppedHalfway_IsStillOn(bool save, bool delete, bool indexSave)
        {
            await this.TwoLayersOnAnn();
            (this.store.FailSave, this.store.FailDelete, this.store.FailIndexSave) = (save, delete, indexSave);
            Assert.StartsWith("Couldn't", await this.service.SetPerCharacterAsync(false));
            (this.store.FailSave, this.store.FailDelete, this.store.FailIndexSave) = (false, false, false);
            this.Start();
            await this.Tick();
            Assert.True(this.service.PerCharacter);
            this.AssertOff("r", "r.x", "r.y", "s");
            await this.Play("Bo");
            Assert.True(this.pathing.Inactive.Contains("a.b"));
            await this.Play("Ann");
            this.AssertOff("r", "r.x", "r.y", "s");
        }

        // ---- Packs ----

        [Fact]
        public async Task ANewPackGoesInTheProfile_NotInTheLayer()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            this.pathing.AddTree("n", "n.o");
            this.TurnOff("n.o");
            this.service.PollLayerCount();
            Assert.Equal(0, this.service.LayerCount);

            await this.Play("Bo");
            this.AssertOff("n.o", "r", "r.x", "r.y");
            var profile = this.store.Files[this.service.Loaded.Id].States;
            Assert.True(profile["n"]);
            Assert.False(profile["n.o"]);
        }

        [Fact]
        public async Task APackThatIsntLoadedKeepsItsChoices()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            this.TurnOff("s.t");
            await this.Play("Bo");
            this.pathing.Tree.RemoveAll(t => t.Namespace.StartsWith("s"));
            await this.Play("Ann");
            this.TurnOff("a");
            await this.Play("Bo");
            this.pathing.AddTree("s", "s.t");
            await this.Play("Ann");
            this.AssertOff("a", "r", "r.x", "r.y", "s.t");
        }

        // ---- Hide and Restore ----

        [Fact]
        public async Task RestoreBelongsToTheProfile()
        {
            _ = await this.service.CopyAsync();
            _ = await this.hide.HideAllAsync();
            _ = await this.service.LoadProfileAsync(this.Id("Main"));
            Assert.False(this.hide.HasSnapshot);
            Assert.Null(this.snapshots.Stored);

            _ = await this.service.LoadProfileAsync(this.Id("Main copy"));
            this.AssertOff(All);
            _ = await this.hide.RestoreAsync();
            this.AssertOff("r", "r.x", "r.y");
        }

        [Fact]
        public async Task ACharactersHideIsItsOwn_AndAProfilesIsEveryones()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            _ = await this.hide.HideAllAsync();
            await this.Play("Bo");
            Assert.False(this.hide.HasSnapshot);
            await this.Play("Ann");
            Assert.True(this.hide.HasSnapshot);

            _ = await this.service.AddLayerToProfileAsync();
            await this.Play("Bo");
            this.AssertOff(All);
            Assert.True(this.hide.HasSnapshot);
            _ = await this.hide.RestoreAsync();
            this.AssertOff("r", "r.x", "r.y");

            // Bo restored for Bo.
            await this.Play("Ann");
            this.AssertOff(All);
            Assert.True(this.hide.HasSnapshot);
            await this.Play("Bo");
            this.AssertOff("r", "r.x", "r.y");
            Assert.False(this.hide.HasSnapshot);
        }

        // ---- Wisp's routes ----

        [Fact]
        public async Task WispsRoutesStayOn_AndAreNeverSaved()
        {
            this.tracker.TrackAchievement(Route);
            this.hunt.Peek(Other);
            this.AssertOff();

            _ = await this.service.CopyAsync();
            this.TurnOff("s");
            _ = await this.service.LoadProfileAsync(this.Id("Main"));
            this.AssertOff();
            Assert.True(this.hunt.IsRevealed(Other));
            Assert.All(this.store.Files.Values, f => Assert.All(new[] { "r", "r.x", "r.y" }, ns => Assert.False(f.States[ns])));

            this.tracker.RemoveAchievement(Route);
            this.hunt.Hide(Other);
            this.AssertOff("r", "r.x", "r.y");
        }

        [Fact]
        public async Task ARouteThePlayerHasOnInTheOtherProfileStaysOnWhenUntracked()
        {
            _ = await this.service.CopyAsync();
            this.TurnOn("r", "r.x");
            _ = await this.service.LoadProfileAsync(this.Id("Main"));
            this.tracker.TrackAchievement(Route);
            _ = await this.service.LoadProfileAsync(this.Id("Main copy"));
            this.tracker.RemoveAchievement(Route);
            this.AssertOff("r.y");
        }

        [Fact]
        public async Task RoutesTrackedOrShownDuringTheSwapComeOnAfterIt()
        {
            _ = await this.service.CopyAsync();
            this.TurnOff("s");
            this.pathing.HoldPasses = true;
            var load = this.service.LoadProfileAsync(this.Id("Main"));
            await this.WaitForPass();
            this.tracker.TrackAchievement(Route);
            this.hunt.Peek(Other);
            this.map.Change();
            this.hunt.SettleLastSession();
            this.AssertOff("r", "r.x", "r.y", "s");
            Assert.True(this.hunt.IsRevealed(Other));

            this.pathing.RunPass();
            await this.WaitForPass();
            this.pathing.RunPass();
            _ = await load;
            this.AssertOff();
            this.tracker.RemoveAchievement(Route);
            this.hunt.Hide(Other);
            this.AssertOff("r", "r.x", "r.y");
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task ARouteHiddenOrUntrackedDuringTheSwapGoesOff(bool reveal)
        {
            _ = await this.service.CopyAsync();
            this.TurnOff("s");
            if (reveal)
            {
                _ = this.Peek(Route);
            }
            else
            {
                this.tracker.TrackAchievement(Route);
            }

            this.pathing.HoldPasses = true;
            var load = this.service.LoadProfileAsync(this.Id("Main"));
            await this.WaitForPass();

            if (reveal)
            {
                this.hunt.Hide(Route);
            }
            else
            {
                this.tracker.RemoveAchievement(Route);
            }

            this.pathing.RunPass();
            await this.WaitForPass();
            this.pathing.RunPass();
            _ = await load;
            this.hunt.SettleLastSession();
            this.AssertOff("r", "r.x", "r.y");
            Assert.Empty(this.hunt.HeldNamespaces);
        }

        private bool Peek(int achievementId)
        {
            this.hunt.Peek(achievementId);
            return true;
        }

        [Fact]
        public async Task ListAndProfileSwitchTogether()
        {
            var parts = new RoutePartsService(this.pathing, this.hunt, this.packs, this.tracker, () => RouteParts.PointsOnly);
            var lists = new CharacterSwitchService(this.tracker, this.hunt, parts, () => true, () => this.name, null);
            lists.Update();
            _ = await this.service.SetPerCharacterAsync(true);
            this.tracker.TrackAchievement(Route);
            this.TurnOff("s");

            this.name = "Bo";
            this.pathing.IsLoading = true;
            lists.Update();
            this.tracker.Replace(new[] { Other });
            await this.Tick();
            this.pathing.IsLoading = false;
            await this.Tick();
            this.hunt.SettleLastSession();
            this.AssertOff("r.x");

            this.name = "Ann";
            lists.Update();
            await this.Tick();
            this.AssertOff("r.y", "s");
        }

        // 0.24.0: a route both characters show stays on through the pass, and Wisp still knows it turned it on.
        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public async Task ARouteThatsStillShownIsntTurnedOffAndOnAgain(bool reveal, bool sharedParent)
        {
            var parts = new RoutePartsService(this.pathing, this.hunt, this.packs, this.tracker, () => RouteParts.PointsOnly);
            var lists = new CharacterSwitchService(this.tracker, this.hunt, parts, () => true, () => this.name, null);
            this.mode = reveal ? PackItemsMode.Off : PackItemsMode.Tracked;
            this.tracker.TrackAchievement(Route);
            if (reveal)
            {
                this.hunt.Peek(Route);
            }

            lists.Update();
            lists.SetForAll(Route, true);
            if (sharedParent)
            {
                this.tracker.TrackAchievement(Other);
            }

            _ = await this.service.SetPerCharacterAsync(true);
            this.TurnOff("s");
            this.pathing.Sets.Clear();

            this.name = "Bo";
            lists.Update();
            await this.Tick();
            this.AssertOff("r.y");
            Assert.DoesNotContain(this.pathing.Sets, set => set.Namespace == "r" || set.Namespace == "r.x");

            this.name = "Ann";
            lists.Update();
            await this.Tick();
            Assert.DoesNotContain(this.pathing.Sets, set => set.Namespace == "r" || set.Namespace == "r.x");

            this.tracker.Replace(Array.Empty<int>());
            this.AssertOff("r", "r.x", "r.y", "s");
        }

        // 0.28.0: the character changes while a profile is swapped. What ForgetRoutes left on for a hand-shown route is among the
        // tracked ones then, and has to go off with the route.
        [Theory]
        [InlineData(PackItemsMode.Tracked, false)]
        [InlineData(PackItemsMode.Off, false)]
        [InlineData(PackItemsMode.Tracked, true)]
        public async Task AHandShownRouteGoesOffWhenTheCharacterChangesDuringTheSwap(PackItemsMode packItems, bool forAll)
        {
            this.mode = packItems;
            var parts = new RoutePartsService(this.pathing, this.hunt, this.packs, this.tracker, () => RouteParts.PointsOnly);
            var lists = new CharacterSwitchService(this.tracker, this.hunt, parts, () => true, () => this.name, null);
            lists.Update();
            _ = await this.service.CopyAsync();
            this.TurnOff("s");

            if (forAll)
            {
                // Then it's shown on every character, and stays.
                this.mode = PackItemsMode.Off;
                this.tracker.TrackAchievement(Route);
                lists.SetForAll(Route, true);
            }

            this.hunt.Peek(Route);
            this.AssertOff("r.y", "s");

            this.pathing.HoldPasses = true;
            var load = this.service.LoadProfileAsync(this.Id("Main"));
            await this.WaitForPass();
            this.name = "Bo";
            lists.Update();
            this.pathing.RunPass();
            await this.WaitForPass();
            this.pathing.RunPass();
            _ = await load;
            this.hunt.SettleLastSession();

            if (forAll)
            {
                Assert.True(this.hunt.IsRevealed(Route));
                this.AssertOff("r.y");
                return;
            }

            this.AssertOff("r", "r.x", "r.y");
            Assert.Empty(this.hunt.HeldNamespaces);

            // Ann still has it.
            this.pathing.HoldPasses = false;
            this.name = "Ann";
            lists.Update();
            Assert.True(this.hunt.IsRevealed(Route));
            this.AssertOff("r.y");
        }

        // ---- Interrupted ----

        [Fact]
        public async Task ACrashInTheMiddle_IsFinishedAtTheNextStart()
        {
            _ = await this.service.CopyAsync();
            this.TurnOff("s", "s.t");
            this.TurnOn("r");
            this.pathing.HoldPasses = true;
            _ = this.service.LoadProfileAsync(this.Id("Main"));
            await this.WaitForPass();
            this.pathing.RunPass();
            this.AssertOff("r", "r.x", "r.y", "s", "s.t");

            // Blish is gone here: half is on.
            this.pathing.HoldPasses = false;
            this.Start();
            await this.Tick();
            this.AssertOff("r", "r.x", "r.y");
            Assert.Equal("Main", this.service.Loaded.Name);
            _ = await this.service.LoadProfileAsync(this.Id("Main copy"));
            this.AssertOff("r.x", "r.y", "s", "s.t");
        }

        [Fact]
        public async Task PathingLoadingInTheMiddle_IsDoneAgain()
        {
            _ = await this.service.CopyAsync();
            this.TurnOff("s", "s.t");
            this.pathing.HoldPasses = true;
            var load = this.service.LoadProfileAsync(this.Id("Main"));
            await this.WaitForPass();
            this.pathing.IsLoading = true;
            this.service.Update(0.1);
            this.pathing.RunPass();
            await this.WaitForPass();
            this.pathing.RunPass();
            Assert.Contains("follows", await load);

            // Pathing read its old choices back.
            this.pathing.HoldPasses = false;
            this.TurnOff("s", "s.t");
            this.pathing.IsLoading = false;
            await this.Tick(5);
            this.AssertOff("r", "r.x", "r.y");
        }

        [Fact]
        public async Task SwitchingAgainDuringASwitch_EndsOnTheLastOne()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            this.TurnOff("s");
            await this.Play("Bo");
            this.TurnOff("a.b");
            await this.Play("Cy");
            this.TurnOff("a.c");

            this.pathing.HoldPasses = true;
            this.name = "Ann";
            this.service.Update(0.1);
            await this.WaitForPass();
            this.name = "Bo";
            this.service.Update(0.1);
            this.pathing.RunPass();
            await this.WaitForPass();
            this.pathing.HoldPasses = false;
            this.pathing.RunPass();
            await this.hide.WaitIdleAsync();
            await this.Tick();
            this.AssertOff("a.b", "r", "r.x", "r.y");

            await this.Play("Ann");
            this.AssertOff("r", "r.x", "r.y", "s");
            await this.Play("Cy");
            this.AssertOff("a.c", "r", "r.x", "r.y");
        }

        [Fact]
        public async Task ItCountsAsDoneOnceEverythingHadTimeToSave()
        {
            _ = await this.service.CopyAsync();
            _ = await this.service.LoadProfileAsync(this.Id("Main"));
            Assert.True(this.store.Index.Applying);
            await this.Tick(9);
            this.pathing.IsLoading = true;
            await this.Tick(60);
            Assert.True(this.store.Index.Applying);
            this.pathing.IsLoading = false;
            await this.Tick(2);
            Assert.False(this.store.Index.Applying);

            // From here on a change is the player's, also after a restart.
            this.TurnOff("a");
            this.Start();
            await this.Tick();
            this.AssertOff("a", "r", "r.x", "r.y");
        }

        [Fact]
        public async Task UnloadingInTheMiddle_LeavesTheRoutesAlone()
        {
            this.tracker.TrackAchievement(Route);
            _ = await this.service.CopyAsync();
            this.TurnOff("s");
            this.pathing.HoldPasses = true;
            _ = this.service.LoadProfileAsync(this.Id("Main"));
            await this.WaitForPass();
            this.pathing.RunPass();
            await this.WaitForPass();
            Assert.True(this.pathing.IsOn("r.x"));
            this.tracker.TrackAchievement(Other);
            this.pathing.Sets.Clear();
            this.service.Dispose();
            this.pathing.HoldPasses = false;
            this.pathing.CancelPass();
            await this.hide.WaitIdleAsync();
            Assert.DoesNotContain(this.pathing.Sets, s => s.Namespace.StartsWith("r"));
        }

        [Fact]
        public async Task UnloadingWhileFilesAreWritten_TouchesNothing_AndTheNextStartFinishes()
        {
            _ = await this.service.CopyAsync();
            this.TurnOff("s");
            this.hunt.Peek(Route);
            this.pathing.Sets.Clear();
            this.store.OnIndexSave = () => this.service.Dispose();
            _ = await this.service.LoadProfileAsync(this.Id("Main"));
            Assert.Empty(this.pathing.Sets);
            Assert.NotEmpty(this.hunt.PackItemsRevealed[Route]);

            this.store.OnIndexSave = null;
            this.Start();
            await this.Tick();
            this.AssertOff("r.y");
            Assert.Equal("Main", this.service.Loaded.Name);
        }

        // ---- Lost files ----

        [Fact]
        public async Task ALostProfileTakesWhatsOnNow_AndSaysSo()
        {
            _ = await this.service.CopyAsync();
            this.TurnOff("s");
            _ = this.store.Unreadable.Add(this.Id("Main"));
            var line = await this.service.LoadProfileAsync(this.Id("Main"));
            Assert.Contains("couldn't be used", line);
            this.AssertOff("r", "r.x", "r.y", "s");
            Assert.False(this.store.Files[this.Id("Main")].States["s"]);
        }

        [Fact]
        public async Task ALostLiveProfileKeepsWhatsOn()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            this.TurnOff("s");
            await this.Play("Bo");
            await this.Play("Ann");
            await this.Tick(11);
            _ = this.store.Unreadable.Add(this.service.Loaded.Id);
            this.Start();
            this.name = "Bo";
            await this.Tick();
            this.AssertOff("r", "r.x", "r.y", "s");
            Assert.True(this.store.Files.ContainsKey(this.service.Loaded.Id));
        }

        [Fact]
        public async Task ALostLiveProfileIsSavedAgainWhenTheLayerIsDropped()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            await this.Tick(11);
            _ = this.store.Unreadable.Add(this.service.Loaded.Id);
            this.Start();
            this.service.PollLayerCount();
            await this.hide.WaitIdleAsync();
            Assert.Contains("couldn't be used", this.service.LastResult);
            _ = await this.service.DropLayerAsync();
            Assert.True(this.store.Files.ContainsKey(this.service.Loaded.Id));
        }

        [Fact]
        public async Task AListThatCantBeReadNowIsNeverOverwritten()
        {
            _ = await this.service.CopyAsync();
            var writes = this.store.Writes;
            this.store.FailIndexLoad = true;
            this.Start();
            Assert.NotNull(this.service.Unavailable);
            _ = await this.service.CopyAsync();
            Assert.Equal(writes, this.store.Writes);

            this.store.FailIndexLoad = false;
            await this.Tick(31);
            Assert.Null(this.service.Unavailable);
            Assert.Equal("Main copy", this.service.Loaded.Name);
        }

        // About what a full set of packs has.
        [Fact]
        public async Task ManyCategories()
        {
            this.pathing.AddTree(Enumerable.Range(0, 33000).Select(i => $"pack.folder{i % 300}.category{i}").ToArray());
            _ = await this.service.CopyAsync();
            _ = await this.hide.HideAllAsync();
            _ = await this.service.LoadProfileAsync(this.Id("Main"));
            this.AssertOff("r", "r.x", "r.y");
            _ = await this.service.LoadProfileAsync(this.Id("Main copy"));
            Assert.Equal(33000 + All.Length, this.pathing.Inactive.Count);
        }

        // Blish closed right after a switch, and Pack items was on Leave alone from the next start on.
        [Fact]
        public async Task LeaveAloneAfterACutOffSwitchKeepsWhatThePlayerDoesSince()
        {
            _ = await this.service.CopyAsync();
            _ = await this.service.LoadProfileAsync(this.Id("Main"));
            this.mode = PackItemsMode.LeaveAlone;
            this.Start();
            await this.Tick();
            Assert.False(this.store.Index.Applying);
            this.TurnOff("a");
            this.mode = PackItemsMode.Tracked;
            await this.Tick();
            this.Start();
            await this.Tick();
            this.AssertOff("a", "r", "r.x", "r.y");
        }

        [Fact]
        public async Task LeaveAloneTouchesNothing()
        {
            _ = await this.service.SetPerCharacterAsync(true);
            this.TurnOff("s");
            this.mode = PackItemsMode.LeaveAlone;
            await this.Play("Bo");
            Assert.NotNull(this.service.Unavailable);
            Assert.Empty(this.pathing.Sets);
        }
    }

    public class PathingChoicesTests
    {
        [Theory]
        [InlineData("Main", "Main 2")]
        [InlineData("  story   run ", "story run")]
        [InlineData("the loaded one", "the loaded one 2")]
        [InlineData(null, "Profile")]
        [InlineData("123456789012345678901234567890123", "123456789012345678901234567890")]
        public void UniqueName(string wanted, string expected) => Assert.Equal(expected, PathingChoices.UniqueName(wanted, new[] { "main" }));

        [Fact]
        public void ALongNameInUseStaysShort()
        {
            var name = new string('x', PathingChoices.MaxName);
            Assert.Equal(new string('x', PathingChoices.MaxName - 2) + " 2", PathingChoices.UniqueName(name, new[] { name }));
        }
    }
}
