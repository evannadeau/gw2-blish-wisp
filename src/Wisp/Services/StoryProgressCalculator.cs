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
        public static StoryProgressSnapshot Compute(StoryData data, IEnumerable<int> characterQuestIds, string characterName, string race, IReadOnlyDictionary<int, QuestOrder> questOrder = null, ISet<string> unownedSeasonIds = null, IReadOnlyDictionary<int, QuestLinks> questPaths = null, ISet<int> unavailableQuestIds = null)
        {
            var ids = new HashSet<int>(characterQuestIds ?? Enumerable.Empty<int>());
            var questsByStory = new Dictionary<int, List<QuestInfo>>();
            var knownQuestIds = new HashSet<int>();

            foreach (var quest in data?.Quests ?? new List<QuestInfo>())
            {
                _ = knownQuestIds.Add(quest.Id);
                if (!questsByStory.TryGetValue(quest.StoryId, out var list))
                {
                    list = new List<QuestInfo>();
                    questsByStory[quest.StoryId] = list;
                }

                list.Add(quest);
            }

            var storiesById = (data?.Stories ?? new List<StoryInfo>()).GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
            var seasons = new List<SeasonProgress>();

            // The personal-story season is the one holding race-specific stories (checked 2026-12-15:
            // only "My Story" does). Every story in it branches, so it gets no "of Y" denominator.
            var branchingSeasonIds = new HashSet<string>(
                storiesById.Values.Where(s => s.Races?.Count > 0 && s.SeasonId != null).Select(s => s.SeasonId),
                StringComparer.OrdinalIgnoreCase);

            foreach (var season in (data?.Seasons ?? new List<StorySeasonInfo>()).OrderBy(s => s.Order))
            {
                var stories = new List<StoryProgress>();
                var notOwned = season.Id != null && unownedSeasonIds != null && unownedSeasonIds.Contains(season.Id);

                foreach (var storyId in season.Stories ?? new List<int>())
                {
                    if (!storiesById.TryGetValue(storyId, out var story))
                    {
                        continue;
                    }

                    var storyQuests = questsByStory.TryGetValue(storyId, out var q) ? q : new List<QuestInfo>();

                    // 0.3.4: quests the game doesn't offer leave the story entirely (rows, totals, guess,
                    // paths), unless this character has one on record.
                    if (unavailableQuestIds != null && unavailableQuestIds.Count > 0)
                    {
                        storyQuests = storyQuests.Where(x => !unavailableQuestIds.Contains(x.Id) || ids.Contains(x.Id)).ToList();
                    }
                    var progress = new StoryProgress
                    {
                        Id = story.Id,
                        Name = story.Name,
                        Order = story.Order,
                        SeasonOrder = season.Order,
                        SeasonId = season.Id,
                        SeasonName = season.Name,
                        IsBranching = season.Id != null && branchingSeasonIds.Contains(season.Id),
                        NotOwned = notOwned,
                        TotalQuests = storyQuests.Count,
                        QuestsWithProgress = storyQuests.Count(x => ids.Contains(x.Id)),
                        Races = story.Races ?? new List<string>(),
                        Quests = OrderQuests(storyQuests, questOrder)
                            .Select(x => new QuestProgress
                            {
                                Id = x.Id,
                                Name = x.Name,
                                Level = x.Level,
                                Done = ids.Contains(x.Id),
                                Goals = x.Goals ?? new List<QuestGoalInfo>(),
                            })
                            .ToList(),
                    };

                    if (!IsVisibleForRace(progress, race))
                    {
                        continue;
                    }

                    ApplyPaths(progress, questPaths);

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
                    NotOwned = notOwned,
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
        // Branching stories (the personal story) skip step 4 (0.3.0): their totals add every branch
        // together, so "every quest on record" never happens, and a character who finished one reads as
        // still in it. The Story tab's "I'm here" pin is the way out of that. Seasons are ordered by the API's own season order, which is
        // release order, not necessarily the order a player chose to play them.
        // Expansion seasons the account doesn't own (0.3.2) take no part.
        public static (int? StoryId, string Reason) GuessCurrentStory(IReadOnlyList<SeasonProgress> allSeasons)
        {
            var seasons = allSeasons.Where(s => !s.NotOwned).ToList();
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

            if (furthest.IsBranching || furthest.QuestsWithProgress < furthest.TotalQuests)
            {
                return (furthest.Id, $"{furthest.Name} ({furthestSeason.Name}), the furthest story with quests on record.");
            }

            var index = ordered.FindIndex(s => s.Id == furthest.Id);
            var next = index >= 0 && index + 1 < ordered.Count ? ordered[index + 1] : null;

            return next is null
                ? (furthest.Id, $"Caught up. Every quest of {furthest.Name} is on record and nothing comes after it.")
                : (next.Id, $"{next.Name}, next after {furthest.Name}, which has every quest on record.");
        }
            // 0.3.0: a refresh showed quest ids that weren't on the last one. The new quest furthest along
        // (season order, story order, level, id) says where the character just was. If that finished a
        // non-branching story (every quest on record), the character has moved on to the next one.
        // Null when nothing new maps to a visible story, or when there's no previous set to compare.
        public static (int StoryId, string Reason)? DetectMove(StoryProgressSnapshot snapshot, IEnumerable<int> previousIds, IEnumerable<int> currentIds)
        {
            if (snapshot is null || previousIds is null || currentIds is null)
            {
                return null;
            }

            var previous = new HashSet<int>(previousIds);
            if (previous.Count == 0)
            {
                return null;
            }

            var fresh = new HashSet<int>(currentIds.Where(id => !previous.Contains(id)));
            if (fresh.Count == 0)
            {
                return null;
            }

            var ordered = Ordered(snapshot.Seasons);
            var hit = ordered
                .SelectMany(story => story.Quests.Where(quest => fresh.Contains(quest.Id)).Select(quest => (story, quest)))
                .OrderByDescending(x => x.story.SeasonOrder)
                .ThenByDescending(x => x.story.Order)
                .ThenByDescending(x => x.story.Id)
                .ThenByDescending(x => x.quest.Level)
                .ThenByDescending(x => x.quest.Id)
                .FirstOrDefault();

            if (hit.story is null)
            {
                return null;
            }

            var finished = !hit.story.IsBranching && hit.story.TotalQuests > 0 && hit.story.QuestsWithProgress >= hit.story.TotalQuests;
            if (finished)
            {
                // The story after it, skipping expansions the account doesn't own (0.3.2).
                var index = ordered.FindIndex(s => s.Id == hit.story.Id);
                var next = index >= 0 ? ordered.Skip(index + 1).FirstOrDefault(s => !s.NotOwned) : null;
                if (next != null)
                {
                    return (next.Id, $"Moved to {next.Name} after finishing {hit.story.Name} (new quest: {hit.quest.Name}).");
                }
            }

            return (hit.story.Id, $"Moved to {hit.story.Name} after completing a quest ({hit.quest.Name}).");
        }

        // 0.3.0: an explicit pin wins, then a detected move, then the heuristic guess. Since 0.12.23 a new quest clears
        // the pin (StoryPinRule), so a pin wins only until the next new quest. A pin or a
        // detection pointing at a story this snapshot doesn't show (another race's, say) is skipped.
        public static StorySelection Resolve(StoryProgressSnapshot snapshot, int? pinnedStoryId, int? detectedStoryId, string detectedReason)
        {
            if (snapshot is null)
            {
                return new StorySelection { Source = StorySelectionSource.None };
            }

            var stories = snapshot.Seasons.SelectMany(s => s.Stories).ToList();
            StoryProgress Find(int? id) => id.HasValue ? stories.FirstOrDefault(s => s.Id == id.Value) : null;

            var pinned = Find(pinnedStoryId);
            if (pinned != null)
            {
                return new StorySelection
                {
                    StoryId = pinned.Id,
                    Source = StorySelectionSource.Pinned,
                    Reason = $"You picked: {pinned.Name} ({pinned.SeasonName}).",
                };
            }

            var detected = Find(detectedStoryId);
            if (detected != null)
            {
                return new StorySelection
                {
                    StoryId = detected.Id,
                    Source = StorySelectionSource.Detected,
                    Reason = "Auto guess: " + (string.IsNullOrEmpty(detectedReason) ? detected.Name + "." : detectedReason),
                };
            }

            if (snapshot.GuessedStoryId.HasValue)
            {
                return new StorySelection
                {
                    StoryId = snapshot.GuessedStoryId,
                    Source = StorySelectionSource.Heuristic,
                    Reason = "Auto guess: " + (snapshot.GuessReason ?? "furthest story with quests on record."),
                };
            }

            return new StorySelection { Source = StorySelectionSource.None, Reason = snapshot.GuessReason };
        }

        // 0.3.3: marks quests on branches the character provably didn't take. Only stories with a branch
        // point (a quest linking to several next quests within the story) are touched; the rest, and any
        // story where the done set doesn't decide, keep the plain ordered list.
        public static void ApplyPaths(StoryProgress story, IReadOnlyDictionary<int, QuestLinks> questPaths)
        {
            if (questPaths is null || questPaths.Count == 0 || story.Quests.Count == 0)
            {
                return;
            }

            var done = new HashSet<int>(story.Quests.Where(q => q.Done).Select(q => q.Id));
            var notTaken = FindNotTaken(story.Quests.Select(q => q.Id).ToList(), done, questPaths, out var branching);
            story.HasPathBranches = branching;

            foreach (var quest in story.Quests)
            {
                quest.NotTaken = !quest.Done && notTaken.Contains(quest.Id);
            }

            story.NotTakenCount = story.Quests.Count(q => q.NotTaken);
        }

        // The graph is the story's own quests, with an edge a -> b when quest_paths.json lists b as a's
        // next or a as b's previous (the file isn't always symmetric: 26 -> 27 is only on 27's side).
        // For every branch point b and every ordered pair of its next quests (ci, cj): the quests reachable
        // from ci but not from cj are ci's own branch. If a done quest sits on cj's own branch and none on
        // ci's, ci's branch wasn't taken. Quests after the branches merge are reachable from both, so they
        // stay. No done quest, or done quests on both sides, proves nothing.
        public static HashSet<int> FindNotTaken(IReadOnlyCollection<int> storyQuestIds, ISet<int> done, IReadOnlyDictionary<int, QuestLinks> questPaths, out bool branching)
        {
            var result = new HashSet<int>();
            var inStory = new HashSet<int>(storyQuestIds);
            var next = inStory.ToDictionary(id => id, id => new SortedSet<int>());

            foreach (var id in inStory)
            {
                if (!questPaths.TryGetValue(id, out var links))
                {
                    continue;
                }

                foreach (var n in links.Next ?? Array.Empty<int>())
                {
                    if (n != id && inStory.Contains(n))
                    {
                        _ = next[id].Add(n);
                    }
                }

                foreach (var p in links.Previous ?? Array.Empty<int>())
                {
                    if (p != id && inStory.Contains(p))
                    {
                        _ = next[p].Add(id);
                    }
                }
            }

            var branchPoints = next.Where(kv => kv.Value.Count > 1).Select(kv => kv.Key).ToList();
            branching = branchPoints.Count > 0;
            if (!branching || done is null || done.Count == 0)
            {
                return result;
            }

            var reach = new Dictionary<int, HashSet<int>>();
            HashSet<int> Reach(int start)
            {
                if (!reach.TryGetValue(start, out var seen))
                {
                    seen = new HashSet<int>();
                    var stack = new Stack<int>();
                    stack.Push(start);
                    while (stack.Count > 0)
                    {
                        var x = stack.Pop();
                        if (seen.Add(x))
                        {
                            foreach (var n in next[x])
                            {
                                stack.Push(n);
                            }
                        }
                    }

                    reach[start] = seen;
                }

                return seen;
            }

            foreach (var b in branchPoints)
            {
                foreach (var ci in next[b])
                {
                    foreach (var cj in next[b])
                    {
                        if (ci == cj)
                        {
                            continue;
                        }

                        var own = new HashSet<int>(Reach(ci));
                        own.ExceptWith(Reach(cj));
                        var other = new HashSet<int>(Reach(cj));
                        other.ExceptWith(Reach(ci));

                        if (other.Overlaps(done) && !own.Overlaps(done))
                        {
                            result.UnionWith(own);
                        }
                    }
                }
            }

            result.ExceptWith(done);
            return result;
        }

        // 0.3.1: quests with a wiki play order first, by (chapter, sort key, step), nulls last in each;
        // the rest after them in the old (level, id) order. Level and id also break ties among the first.
        public static IEnumerable<QuestInfo> OrderQuests(IEnumerable<QuestInfo> quests, IReadOnlyDictionary<int, QuestOrder> questOrder)
        {
            QuestOrder Entry(QuestInfo q) => questOrder != null && questOrder.TryGetValue(q.Id, out var o) ? o : null;

            return quests
                .Select(q => (Quest: q, Order: Entry(q)))
                .OrderBy(x => x.Order is null ? 1 : 0)
                .ThenBy(x => x.Order?.Chapter ?? double.MaxValue)
                .ThenBy(x => x.Order?.SortKey ?? double.MaxValue)
                .ThenBy(x => x.Order?.Step ?? double.MaxValue)
                .ThenBy(x => x.Quest.Level)
                .ThenBy(x => x.Quest.Id)
                .Select(x => x.Quest);
        }

        private static List<StoryProgress> Ordered(IEnumerable<SeasonProgress> seasons) => seasons
            .OrderBy(s => s.Order)
            .SelectMany(s => s.Stories.OrderBy(st => st.Order).ThenBy(st => st.Id))
            .ToList();
    }
}
