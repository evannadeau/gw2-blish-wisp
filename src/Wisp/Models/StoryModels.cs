using System;
using System.Collections.Generic;

namespace Wisp.Models
{
    // Story tab (0.2.0). Plain DTOs, kept free of Blish and Gw2Sharp types so StoryService can write them
    // to disk as JSON and StoryProgressCalculator can be exercised outside Blish.

    // The public story data (/v2/stories, /v2/stories/seasons, /v2/quests), cached as one file under the
    // module's data folder.
    public class StoryData
    {
        public int SchemaVersion { get; set; }

        public DateTime FetchedUtc { get; set; }

        public List<StorySeasonInfo> Seasons { get; set; } = new List<StorySeasonInfo>();

        public List<StoryInfo> Stories { get; set; } = new List<StoryInfo>();

        public List<QuestInfo> Quests { get; set; } = new List<QuestInfo>();
    }

    public class StorySeasonInfo
    {
        // A GUID in the API; kept as a string so the cache doesn't care which type Gw2Sharp uses.
        public string Id { get; set; }

        public string Name { get; set; }

        public int Order { get; set; }

        public List<int> Stories { get; set; } = new List<int>();
    }

    public class StoryInfo
    {
        public int Id { get; set; }

        public string SeasonId { get; set; }

        public string Name { get; set; }

        public int Order { get; set; }

        public int Level { get; set; }

        // Empty for stories every race plays; the five race "My Story" entries carry one race each.
        public List<string> Races { get; set; } = new List<string>();
    }

    public class QuestInfo
    {
        public int Id { get; set; }

        public int StoryId { get; set; }

        public string Name { get; set; }

        // 0.3.0 (cache schema 2): shown in the Story tab's quest rows.
        public int Level { get; set; }

        public List<QuestGoalInfo> Goals { get; set; } = new List<QuestGoalInfo>();
    }

    // 0.3.1: a quest's place in the wiki's play order (quest_order.json in the wisp-data repo). Any part
    // may be null; quests without an entry fall back to level, then id.
    public class QuestOrder
    {
        public double? Chapter { get; set; }

        public double? SortKey { get; set; }

        public double? Step { get; set; }
    }

    // 0.3.3: a quest's links in the wiki's quest graph (quest_paths.json in the wisp-data repo): the
    // quests that lead into it and the ones it leads to. Several next ids make it a branch point.
    public class QuestLinks
    {
        public IReadOnlyList<int> Previous { get; set; } = Array.Empty<int>();

        public IReadOnlyList<int> Next { get; set; } = Array.Empty<int>();
    }

    // 0.3.3: the last /v2/characters/{name}/quests result for one character, kept on disk so the Story
    // tab can show something the moment Blish starts, before the API answers.
    public class CharacterQuestsCacheEntry
    {
        public DateTime FetchedUtc { get; set; }

        public List<int> Ids { get; set; } = new List<int>();
    }

    // One goal of a quest: the journal line while it's open, and the line once it's done.
    public class QuestGoalInfo
    {
        public string Active { get; set; }

        public string Complete { get; set; }
    }

    // What the Story tab shows: computed from StoryData plus one character's quest ids.
    public class StoryProgressSnapshot
    {
        public string CharacterName { get; set; }

        public IReadOnlyList<SeasonProgress> Seasons { get; set; } = Array.Empty<SeasonProgress>();

        // Null when the character has no story quests on record at all.
        public int? GuessedStoryId { get; set; }

        // One short line saying why the guess is what it is, shown under the header and logged.
        public string GuessReason { get; set; }

        public int QuestIdCount { get; set; }

        // Quest ids the character has that /v2/quests (as cached) doesn't know -- a sign the cache is
        // older than a game release.
        public int UnknownQuestIdCount { get; set; }
    }

    public class SeasonProgress
    {
        public string Id { get; set; }

        public string Name { get; set; }

        public int Order { get; set; }

        public IReadOnlyList<StoryProgress> Stories { get; set; } = Array.Empty<StoryProgress>();

        public bool HasProgress { get; set; }

        // 0.3.2: an expansion season the account hasn't bought (/v2/account access). Still listed, greyed
        // and collapsed, but left out of the auto guess. Living World seasons are never flagged.
        public bool NotOwned { get; set; }
    }

    public class StoryProgress
    {
        public int Id { get; set; }

        public string Name { get; set; }

        public int Order { get; set; }

        public int SeasonOrder { get; set; }

        public int TotalQuests { get; set; }

        // Quests of this story whose id the character's /quests list contains. That list has no
        // completed-vs-active flag, so this is "on record", not "finished".
        public int QuestsWithProgress { get; set; }

        public bool HasProgress => this.QuestsWithProgress > 0;

        public IReadOnlyList<string> Races { get; set; } = Array.Empty<string>();

        public string SeasonId { get; set; }

        public string SeasonName { get; set; }

        // 0.3.0: stories in the personal-story season (the one holding the race "My Story" entries).
        // Those branch by race, biography and choices, and /v2 has no data saying which branch a
        // character took, so TotalQuests is every branch added together and "X of Y" would mislead.
        public bool IsBranching { get; set; }

        // 0.3.2: copied from the season (SeasonProgress.NotOwned) so a story row can grey itself.
        public bool NotOwned { get; set; }

        // 0.3.1: ordered by the wiki play order (chapter, sort key, step) where known; quests without one
        // follow, by level then id.
        public IReadOnlyList<QuestProgress> Quests { get; set; } = Array.Empty<QuestProgress>();

        // 0.3.3: the story has a branch point in quest_paths.json (My Story, The Orders of Tyria, Zhaitan).
        public bool HasPathBranches { get; set; }

        // 0.3.3: quests marked NotTaken. Zero means the plain ordered list.
        public int NotTakenCount { get; set; }
    }

    public class QuestProgress
    {
        public int Id { get; set; }

        public string Name { get; set; }

        public int Level { get; set; }

        // On the character's /quests list ("on record"); the API has no finer state.
        public bool Done { get; set; }

        // 0.3.3: on a branch the character provably didn't take: a done quest sits on a sibling branch of
        // the same branch point and nothing on this one is done. Never set on a done quest.
        public bool NotTaken { get; set; }

        public IReadOnlyList<QuestGoalInfo> Goals { get; set; } = Array.Empty<QuestGoalInfo>();
    }

    // Where the Story tab says the character is, and why.
    public enum StorySelectionSource
    {
        None,

        // The user pinned this story ("I'm here").
        Pinned,

        // A refresh showed a new quest id; its story (or the next one, if that finished it).
        Detected,

        // StoryProgressCalculator.GuessCurrentStory's furthest-story heuristic.
        Heuristic,
    }

    public class StorySelection
    {
        public int? StoryId { get; set; }

        public StorySelectionSource Source { get; set; }

        public string Reason { get; set; }
    }

    public enum StoryStatus
    {
        // Public story data hasn't loaded yet (first run downloads it).
        LoadingData,

        // Public story data couldn't be fetched and no cached copy exists.
        DataUnavailable,

        // No subtoken yet; Blish usually hands one over within a few seconds of startup.
        WaitingForApi,

        // No subtoken after the module's wait: no API key in Blish, or an invalid one.
        NoApiKey,

        // A key, but without the account + characters permissions.
        NoPermission,

        // Mumble has no character name (character select, or GW2 not running).
        NoCharacter,

        LoadingCharacter,

        CharacterFetchFailed,

        Ok,
    }
}
