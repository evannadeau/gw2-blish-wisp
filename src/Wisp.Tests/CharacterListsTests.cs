using System.Collections.Generic;
using System.Linq;
using Wisp.Models.Persistence;
using Wisp.Services;
using Wisp.Tests.Fakes;
using Xunit;

namespace Wisp.Tests
{
    public class CharacterListsTests
    {
        private readonly FakeTracker tracker = new FakeTracker();

        [Fact]
        public void TheRowsAndTheirCounts()
        {
            var others = new Dictionary<string, CharacterList>
            {
                ["Cy"] = new CharacterList(),
                ["bo"] = new CharacterList { Tracked = { 1, 5, 6 } },
            };

            // 1 is for all, and Bo has one of its own too.
            var rows = CharacterLists.Rows("Ann", new[] { 3, 1, 2 }, new[] { 1 }, others);
            Assert.Equal(new[] { "All characters", "Ann (you)", "bo", "Cy" }, rows.Select(r => r.Label));
            Assert.Equal(new[] { 1, 2, 2, 0 }, rows.Select(r => r.Ids.Count));
            Assert.Equal(new[] { 5, 6 }, rows[2].Ids);
        }

        [Fact]
        public void CopyAddsOnly()
        {
            _ = this.tracker.TrackAchievement(1);
            _ = this.tracker.TrackAchievement(9);
            var result = CharacterLists.Copy(new[] { 1, 2, 3, 4 }, this.tracker, id => id == 3);
            Assert.Equal(new[] { 1, 9, 2, 4 }, this.tracker.ActiveAchievements);
            Assert.Equal((2, 1, 1, 0), (result.Added, result.AlreadyThere, result.Finished, result.LeftOut));
            Assert.Equal("Copied 2. 1 already tracked. 1 done.", result.Describe());
        }

        [Fact]
        public void CopyStopsAtTheLimit_AndSaysWhatDidntFit()
        {
            _ = this.tracker.TrackAchievement(1);
            this.tracker.Limit = 3;
            var result = CharacterLists.Copy(new[] { 2, 3, 4, 5 }, this.tracker, _ => false);
            Assert.Equal(new[] { 1, 2, 3 }, this.tracker.ActiveAchievements);
            Assert.Equal("Copied 2. 2 didn't fit: the Target List is full.", result.Describe());
            Assert.Equal(4, CharacterLists.Copy(new[] { 2, 3, 4, 5, 6, 7 }, this.tracker, _ => false).LeftOut);
        }
    }
}
