using System.Collections.Generic;
using System.Linq;
using Wisp.Models;
using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class StoryCategoryRuleTests
    {
        private static PathingCategoryInfo C(string ns, string name = null, int id = PathingCategoryInfo.NoAchievement)
            => new PathingCategoryInfo(ns, name ?? ns.Split('.').Last(), id, false);

        [Theory]
        [InlineData("tw_guides.story", "Whatever")]
        [InlineData("leag.lw3_story", "Whatever")]
        [InlineData("leag.LW3_STORY", "Whatever")]
        [InlineData("leag.x", "Story")]
        [InlineData("leag.x", " story achievements ")]
        public void StoryFolder_Matches(string ns, string name)
            => Assert.True(StoryCategoryRule.IsStoryFolder(ns, name));

        [Theory]
        [InlineData("p.history", "A History Most Violent")]
        [InlineData("p.storyline", "Storyline")]
        [InlineData("p.story_choice", "Story Choice")]
        [InlineData("p.storytime", "Story time")]
        public void StoryFolder_IsAnchored(string ns, string name)
            => Assert.False(StoryCategoryRule.IsStoryFolder(ns, name));

        [Fact]
        public void JournalId_Matches_InsightExcluded()
        {
            var journal = new HashSet<int> { 1, 2 };

            Assert.True(StoryCategoryRule.Matches(C("p.rock", "Rock Collector", 1), journal));
            Assert.False(StoryCategoryRule.Matches(C("p.ins", "Mastery Insight: Lookout", 2), journal));
            Assert.False(StoryCategoryRule.Matches(C("p.other", "Other", 3), journal));
            Assert.False(StoryCategoryRule.Matches(C("p.none", "None"), journal));
        }

        [Fact]
        public void NoJournal_FoldersOnly()
        {
            Assert.True(StoryCategoryRule.Matches(C("p.story"), null));
            Assert.False(StoryCategoryRule.Matches(C("p.rock", "Rock Collector", 1), null));
        }

        [Fact]
        public void Scope_IsTopmostMatchAndItsWholeSubtree()
        {
            var tree = new List<PathingCategoryInfo>
            {
                C("p", "Pack"),
                C("p.story", "Story"),
                C("p.story.e1", "Episode 1"),
                C("p.story.e1.ins", "Mastery Insight", 2),
                C("p.history", "A History Most Violent"),
                C("p.m", "Map", 1),
                C("p.m.c", "Child"),
                C("p.ins", "Mastery Insight", 2),
                C("p.hero", "Hero points"),
            };

            var scope = StoryCategoryRule.Scope(tree, new HashSet<int> { 1, 2 }).Select(c => c.Namespace).ToList();

            Assert.Equal(new[] { "p.story", "p.story.e1", "p.story.e1.ins", "p.m", "p.m.c" }, scope);
        }
    }
}
