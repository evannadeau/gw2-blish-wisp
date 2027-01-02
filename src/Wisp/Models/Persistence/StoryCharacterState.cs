using System;
using System.Collections.Generic;

namespace Wisp.Models.Persistence
{
    // 0.3.0: what the Story tab remembers about one character between sessions.
    public class StoryCharacterState
    {
        // The story the user said they're on ("I'm here"); null means use the automatic guess.
        public int? PinnedStoryId { get; set; }

        // Set when a refresh showed quest ids that weren't there last time.
        public int? DetectedStoryId { get; set; }

        public string DetectedReason { get; set; }

        // The quest ids seen on the last refresh, to spot new ones on the next. Null until the first.
        public List<int> SeenQuestIds { get; set; }

        // 0.3.1: the character's creation time from /v2/characters/{name}/core. A different one under the
        // same name means the character was deleted and a new one made, so the state above is dropped.
        public DateTime? CreatedUtc { get; set; }

        // 1.1.0: the account it's on (AccountKey), once the game's API has listed it there. Null in older files.
        public string Account { get; set; }

        public StoryCharacterState Clone() => new StoryCharacterState
        {
            Account = this.Account,
            CreatedUtc = this.CreatedUtc,
            PinnedStoryId = this.PinnedStoryId,
            DetectedStoryId = this.DetectedStoryId,
            DetectedReason = this.DetectedReason,
            SeenQuestIds = this.SeenQuestIds is null ? null : new List<int>(this.SeenQuestIds),
        };
    }
}
