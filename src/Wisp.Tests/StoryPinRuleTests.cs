using Wisp.Services;
using Xunit;

namespace Wisp.Tests
{
    public class StoryPinRuleTests
    {
        [Fact]
        public void NewQuestWithAPinClearsIt()
        {
            Assert.True(StoryPinRule.NewQuestClearsPin(pinnedStoryId: 7, previousIds: new[] { 1, 2 }, currentIds: new[] { 1, 2, 3 }, newQuestMovesStory: true));
        }

        [Fact]
        public void NewQuestInThePinnedStoryStillClearsIt()
        {
            // The pinned story being the one the quest moves to changes nothing: the pin goes.
            Assert.True(StoryPinRule.NewQuestClearsPin(pinnedStoryId: 3, previousIds: new[] { 1 }, currentIds: new[] { 1, 2 }, newQuestMovesStory: true));
        }

        [Fact]
        public void NoNewQuestsKeepsThePin()
        {
            Assert.False(StoryPinRule.NewQuestClearsPin(pinnedStoryId: 7, previousIds: new[] { 1, 2 }, currentIds: new[] { 2, 1 }, newQuestMovesStory: false));
        }

        [Fact]
        public void FirstRefreshWithNoPreviousIdsKeepsThePin()
        {
            Assert.False(StoryPinRule.NewQuestClearsPin(pinnedStoryId: 7, previousIds: null, currentIds: new[] { 1, 2 }, newQuestMovesStory: false));
            Assert.False(StoryPinRule.NewQuestClearsPin(pinnedStoryId: 7, previousIds: new int[0], currentIds: new[] { 1, 2 }, newQuestMovesStory: false));
        }

        [Fact]
        public void NewQuestOutsideAnyShownStoryKeepsThePin()
        {
            Assert.False(StoryPinRule.NewQuestClearsPin(pinnedStoryId: 7, previousIds: new[] { 1 }, currentIds: new[] { 1, 99 }, newQuestMovesStory: false));
        }

        [Fact]
        public void NoPinHasNothingToClear()
        {
            Assert.False(StoryPinRule.NewQuestClearsPin(pinnedStoryId: null, previousIds: new[] { 1 }, currentIds: new[] { 1, 2 }, newQuestMovesStory: true));
        }

        [Fact]
        public void ClearedReasonAddsTheNoteToTheMove()
        {
            var text = StoryPinRule.ClearedReason("Moved to Flashpoint after completing a quest (Rising Flames).");
            Assert.Equal("Moved to Flashpoint after completing a quest (Rising Flames). Pin cleared by this new quest.", text);
            Assert.DoesNotContain("\u2014", text);
        }
    }
}
