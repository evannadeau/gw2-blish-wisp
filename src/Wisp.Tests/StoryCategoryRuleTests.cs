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

            // #103: the Insight under the story folder stays out, and so do the folders above it (an off ancestor would
            // hide it anyway); their other children are turned off one by one.
            Assert.Equal(new[] { "p.m", "p.m.c" }, scope);
        }

        // #103: an Insight under a story folder is never hidden, nor its own children (the insight markers), nor the
        // folders between it and the story folder. Its siblings and the rest of the folder still are.
        [Fact]
        public void Scope_InsightUnderStoryFolder_StaysVisible()
        {
            var tree = new List<PathingCategoryInfo>
            {
                C("p", "Pack"),
                C("p.story", "Story"),
                C("p.story.e1", "Episode 1"),
                C("p.story.e1.ins", "Mastery Insights"),
                C("p.story.e1.ins.a", "Lookout"),
                C("p.story.e1.ach", "Chapter 1"),
                C("p.story.e1.ach.x", "Step"),
                C("p.story.e2", "Episode 2"),
                C("p.story.e2.a", "Chapter 2"),
            };

            var scope = StoryCategoryRule.Scope(tree, null).Select(c => c.Namespace).ToList();

            Assert.Equal(new[] { "p.story.e1.ach", "p.story.e1.ach.x", "p.story.e2", "p.story.e2.a" }, scope);
        }
    }
}
