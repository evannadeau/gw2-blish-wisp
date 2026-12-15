using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Models;

namespace Wisp.Services
{
    // Story tab (0.2.0): the pure maths behind the tab, kept free of Blish so it can be checked offline
    // against the public endpoints.
    //
    // What the data can and can't say: /v2/characters/{name}/quests is a flat list of quest ids with no
    // completed-vs-active flag. So per story we can count how many of its quests are on record, and
    // whether any are, but never whether the story is finished. Personal-story stories also branch
    // (choices pick between quests), so even a finished one rarely reaches "all of its quests".
    public static class StoryProgressCalculator
    {
        public static StoryProgressSnapshot Compute(StoryData data, IEnumerable<int> characterQuestIds, string characterName, string race)
        {
            var ids = new HashSet<int>(characterQuestIds ?? Enumerable.Empty<int>());
            var questsByStory = new Dictionary<int, List<int>>();
            var knownQuestIds = new HashSet<int>();

            foreach (var quest in data?.Quests ?? new List<QuestInfo>())
            {
                _ = knownQuestIds.Add(quest.Id);
                if (!questsByStory.TryGetValue(quest.StoryId, out var list))
                {
                    list = new List<int>();
                    questsByStory[quest.StoryId] = list;
                }

                list.Add(quest.Id);
            }

            var storiesById = (data?.Stories ?? new List<StoryInfo>()).GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
            var seasons = new List<SeasonProgress>();

            foreach (var season in (data?.Seasons ?? new List<StorySeasonInfo>()).OrderBy(s => s.Order))
            {
                var stories = new List<StoryProgress>();

                foreach (var storyId in season.Stories ?? new List<int>())
                {
                    if (!storiesById.TryGetValue(storyId, out var story))
                    {
                        continue;
                    }

                    var questIds = questsByStory.TryGetValue(storyId, out var q) ? q : new List<int>();
                    var progress = new StoryProgress
                    {
                        Id = story.Id,
                        Name = story.Name,
                        Order = story.Order,
                        SeasonOrder = season.Order,
                        TotalQuests = questIds.Count,
                        QuestsWithProgress = questIds.Count(ids.Contains),
                        Races = story.Races ?? new List<string>(),
                    };

                    if (!IsVisibleForRace(progress, race))
                    {
                        continue;
                    }

                    stories.Add(progress);
                }

                if (stories.Count == 0)
                {
                    // Seasons the API lists with no stories (Scarlet's War, 2026-12-15) say nothing useful.
                    continue;
                }

                seasons.Add(new SeasonProgress
                {
                    Id = season.Id,
                    Name = season.Name,
                    Order = season.Order,
                    Stories = stories.OrderBy(s => s.Order).ThenBy(s => s.Id).ToList(),
                    HasProgress = stories.Any(s => s.HasProgress),
                });
            }

            var (guessId, reason) = GuessCurrentStory(seasons);

            return new StoryProgressSnapshot
            {
                CharacterName = characterName,
                Seasons = seasons,
                GuessedStoryId = guessId,
                GuessReason = reason,
                QuestIdCount = ids.Count,
                UnknownQuestIdCount = ids.Count(id => !knownQuestIds.Contains(id)),
            };
        }

        // The five race-specific "My Story" entries: show the one for the character's race (from Mumble),
        // and any other that somehow has progress. Race unknown: only race stories with progress show.
        private static bool IsVisibleForRace(StoryProgress story, string race)
        {
            if (story.Races.Count == 0 || story.HasProgress)
            {
                return true;
            }

            return !string.IsNullOrEmpty(race) && story.Races.Any(r => string.Equals(r, race, StringComparison.OrdinalIgnoreCase));
        }

        // "Current story" heuristic. Kept simple on purpose, because the data can't tell finished from
        // in progress:
        //   1. Find the highest-order season with any quest on record.
        //   2. In it, take the highest-order story with any quest on record -- the furthest story the
        //      character has reached.
        //   3. If that story still has quests not on record, it's the guess ("furthest story reached").
        //   4. If every one of its quests is on record, it's probably finished, so the guess moves to the
        //      next story in (season order, story order) among the visible ones. If there is none, the
        //      character looks caught up and the guess stays on the last story.
        // Branching stories (the personal story) almost never reach step 4, so a character who finished
        // one of those reads as still in it. Seasons are ordered by the API's own season order, which is
        // release order, not necessarily the order a player chose to play them.
        public static (int? StoryId, string Reason) GuessCurrentStory(IReadOnlyList<SeasonProgress> seasons)
        {
            var ordered = seasons
                .OrderBy(s => s.Order)
                .SelectMany(s => s.Stories.OrderBy(st => st.Order).ThenBy(st => st.Id))
                .ToList();

            var furthestSeason = seasons.Where(s => s.HasProgress).OrderByDescending(s => s.Order).FirstOrDefault();
            if (furthestSeason is null)
            {
                return (null, "No story quests on record for this character yet.");
            }

            var furthest = furthestSeason.Stories.Where(s => s.HasProgress).OrderByDescending(s => s.Order).ThenByDescending(s => s.Id).First();

            if (furthest.QuestsWithProgress < furthest.TotalQuests)
            {
                return (furthest.Id, $"Guess: {furthest.Name} ({furthestSeason.Name}), the furthest story with quests on record.");
            }

            var index = ordered.FindIndex(s => s.Id == furthest.Id);
            var next = index >= 0 && index + 1 < ordered.Count ? ordered[index + 1] : null;

            return next is null
                ? (furthest.Id, $"Guess: caught up. Every quest of {furthest.Name} is on record and nothing comes after it.")
                : (next.Id, $"Guess: {next.Name}, next after {furthest.Name}, which has every quest on record.");
        }
    }
}
