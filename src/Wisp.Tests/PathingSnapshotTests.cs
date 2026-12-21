using System.Collections.Generic;
using System.Linq;
using Wisp.Models;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class PathingSnapshotTests
    {
        private static PathingCategoryInfo C(string ns, bool off) => new PathingCategoryInfo(ns, ns, PathingCategoryInfo.NoAchievement, off);

        private static readonly HashSet<string> NoneHeld = new HashSet<string>();

        [Fact]
        public void RecordForHide_RecordsRawState_ReturnsOnlyWhatIsOn()
        {
            var s = new PathingSnapshot();

            var toHide = s.RecordForHide(new[] { C("a", false), C("b", true), C("c", false) }, NoneHeld);

            Assert.Equal(new[] { "a", "c" }, toHide.Select(c => c.Namespace));
            Assert.Equal(new[] { "a", "c" }, s.WasOn.OrderBy(x => x));
            Assert.Equal(new[] { "b" }, s.WasOff);
        }

        [Fact]
        public void RecordForHide_WispHeld_IsWasOff()
        {
            var s = new PathingSnapshot();

            var toHide = s.RecordForHide(new[] { C("a", false) }, new HashSet<string> { "a" });

            Assert.Single(toHide);
            Assert.Empty(s.WasOn);
            Assert.Equal(new[] { "a" }, s.WasOff);
        }

        [Fact]
        public void RecordForHide_Again_KeepsFirstStateButLearnsWhatThePlayerTurnedOn()
        {
            var s = new PathingSnapshot();
            _ = s.RecordForHide(new[] { C("a", false), C("b", true), C("held", false) }, new HashSet<string> { "held" });

            // Everything is off now. The player turns b on; a is still off from the first hide.
            _ = s.RecordForHide(new[] { C("a", true), C("b", false), C("held", false) }, new HashSet<string> { "held" });

            Assert.Equal(new[] { "a", "b" }, s.WasOn.OrderBy(x => x));
            Assert.Equal(new[] { "held" }, s.WasOff);
        }

        [Fact]
        public void PlanRestore_OnlyWasOnAndStillOff()
        {
            var s = new PathingSnapshot();
            s.WasOn.UnionWith(new[] { "a", "b" });
            s.WasOff.Add("c");

            var plan = s.PlanRestore(new[] { C("a", true), C("b", false), C("c", true), C("new", true) });

            Assert.Equal(new[] { "a" }, plan.Select(c => c.Namespace));
        }

        // #105: Restore turns parents on before their children, whatever order it was given.
        [Fact]
        public void PlanRestore_ParentsBeforeChildren()
        {
            var s = new PathingSnapshot();
            s.WasOn.UnionWith(new[] { "p", "p.a", "p.a.b", "q" });

            var plan = s.PlanRestore(new[] { C("p.a.b", true), C("q", true), C("p.a", true), C("p", true) });

            Assert.True(plan.FindIndex(c => c.Namespace == "p") < plan.FindIndex(c => c.Namespace == "p.a"));
            Assert.True(plan.FindIndex(c => c.Namespace == "p.a") < plan.FindIndex(c => c.Namespace == "p.a.b"));
        }

        [Fact]
        public void CommitRestore_KeepsUnloadedAndFailed()
        {
            var s = new PathingSnapshot();
            s.WasOn.UnionWith(new[] { "a", "b", "unloaded" });
            s.WasOff.UnionWith(new[] { "c", "unloadedOff" });

            s.CommitRestore(new[] { "a", "b", "c" }, new HashSet<string> { "b" });

            Assert.Equal(new[] { "b", "unloaded" }, s.WasOn.OrderBy(x => x));
            Assert.Equal(new[] { "unloadedOff" }, s.WasOff);
            Assert.False(s.IsEmpty);
        }
    }
}
