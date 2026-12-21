using System.Collections.Generic;
using System.Linq;
using Wisp.Models;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class ChunkedPassTests
    {
        private static List<PathingCategoryInfo> Items(int n)
            => Enumerable.Range(0, n).Select(i => new PathingCategoryInfo("c" + i, null, PathingCategoryInfo.NoAchievement, false)).ToList();

        [Fact]
        public void Step_DoesOneChunkPerCall_ThenCompletes()
        {
            var seen = new List<string>();
            var pass = new ChunkedPass(Items(5), c => { seen.Add(c.Namespace); return true; }, 2);

            Assert.False(pass.Step());
            Assert.Equal(2, seen.Count);
            Assert.False(pass.Completion.IsCompleted);
            Assert.False(pass.Step());
            Assert.True(pass.Step());

            Assert.True(pass.Completion.IsCompleted);
            Assert.Equal(5, pass.Completion.Result.Done);
            Assert.Equal(3, pass.Completion.Result.Chunks);
            Assert.Empty(pass.Completion.Result.Failed);
        }

        [Fact]
        public void Failures_AndThrows_AreRecorded()
        {
            var pass = new ChunkedPass(Items(3), c => c.Namespace == "c1" ? throw new System.InvalidOperationException() : c.Namespace != "c2", 10);

            Assert.True(pass.Step());

            Assert.Equal(1, pass.Completion.Result.Done);
            Assert.Equal(new[] { "c1", "c2" }, pass.Completion.Result.Failed.OrderBy(x => x));
        }

        [Fact]
        public void Empty_CompletesOnFirstStep()
        {
            var pass = new ChunkedPass(Items(0), c => true, 10);

            Assert.True(pass.Step());
            Assert.Equal(0, pass.Completion.Result.Done);
        }

        [Fact]
        public void Cancel_MarksTheRestFailed()
        {
            var pass = new ChunkedPass(Items(5), c => true, 2);
            _ = pass.Step();

            pass.Cancel();

            Assert.True(pass.Completion.IsCompleted);
            Assert.Equal(2, pass.Completion.Result.Done);
            Assert.Equal(new[] { "c2", "c3", "c4" }, pass.Completion.Result.Failed);
        }
    }
}
