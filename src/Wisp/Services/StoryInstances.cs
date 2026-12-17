using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Wisp.Services
{
    // 0.8.0: what story_instances.json says of an achievement: the story quest it belongs to, and whether
    // the instance gives it just for completing or attending it.
    public sealed class StoryInstance
    {
        public StoryInstance(string name, bool finishOnly)
        {
            this.Name = name;
            this.FinishOnly = finishOnly;
        }

        public string Name { get; }

        public bool FinishOnly { get; }
    }

    // 0.8.4: one item (API bit) of an achievement whose items are found in particular instances, from
    // story_instance_items.json. Instance is the story quest's name, empty where it is tied to none.
    public sealed class StoryItem
    {
        public StoryItem(int bit, string instance, string name)
        {
            this.Bit = bit;
            this.Instance = instance;
            this.Name = name;
        }

        public int Bit { get; }

        public string Instance { get; }

        public string Name { get; }
    }

    // 0.8.0: where one story shows its achievements.
    public sealed class StoryPlacement
    {
        // Parent achievements (Mastery, Completionist): progress lines, not containers.
        public List<int> Metas { get; } = new List<int>();

        public Dictionary<int, List<int>> ByQuest { get; } = new Dictionary<int, List<int>>();

        // Tied to none of this story's quests.
        public List<int> Outside { get; } = new List<int>();

        // 0.8.4: quest id -> achievement id -> the items found in that instance, for achievements in
        // ByQuest that are spread over instances; and the items of those in Outside that no instance has.
        public Dictionary<int, Dictionary<int, IReadOnlyList<StoryItem>>> QuestItems { get; } = new Dictionary<int, Dictionary<int, IReadOnlyList<StoryItem>>>();

        public Dictionary<int, IReadOnlyList<StoryItem>> OutsideItems { get; } = new Dictionary<int, IReadOnlyList<StoryItem>>();
    }

    // 0.8.0: each achievement in one place, except (0.8.4) one whose items are spread over instances,
    // which shows under each with that instance's items. Free of Blish types so it can be exercised outside Blish.
    public static class StoryInstances
    {
        // 0.8.2: where to go for an achievement a story instance gives: null when it has none, or this
        // map already is it. A numbered name ("6. Tower of Secrets") is a chapter's, whose other
        // achievements may be out in the open world: only the finish-only ones send you to it.
        public static string GoTo(IReadOnlyDictionary<int, StoryInstance> instances, int achievementId, string currentMapName)
            => instances.TryGetValue(achievementId, out var instance) && !string.IsNullOrWhiteSpace(instance.Name)
                    && (instance.FinishOnly || !Regex.IsMatch(instance.Name, @"^\d+\. "))
                    && !string.Equals(instance.Name, currentMapName, StringComparison.OrdinalIgnoreCase)
                ? $"Go to {instance.Name}"
                : null;

        // Stories and their quests are in the order shown: where two could take an achievement, the first
        // does. childIdsOf returns null for an achievement that isn't a parent.
        public static Dictionary<int, StoryPlacement> Place(
            IReadOnlyList<(int StoryId, IReadOnlyList<(int Id, string Name)> Quests)> stories,
            IReadOnlyDictionary<int, IReadOnlyList<int>> links,
            IReadOnlyDictionary<int, StoryInstance> instances,
            Func<int, IReadOnlyList<int>> childIdsOf,
            IReadOnlyDictionary<int, IReadOnlyList<StoryItem>> items)
        {
            var storiesWithQuest = stories
                .SelectMany(s => s.Quests.Select(q => (q.Name, s.StoryId)))
                .GroupBy(x => x.Name, x => x.StoryId)
                .ToDictionary(g => g.Key, g => new HashSet<int>(g));
            var linked = new HashSet<int>(links.Values.SelectMany(ids => ids));
            var placed = new HashSet<(int Id, string Instance)>();
            var result = new Dictionary<int, StoryPlacement>();

            foreach (var (storyId, quests) in stories)
            {
                var placement = result[storyId] = new StoryPlacement();
                var ids = new List<int>(links.TryGetValue(storyId, out var own) ? own : Array.Empty<int>());

                // A parent's children that no story links to come with it.
                var seen = new HashSet<int>(ids);
                for (var i = 0; i < ids.Count; i++)
                {
                    ids.AddRange((childIdsOf(ids[i]) ?? Array.Empty<int>()).Where(c => !linked.Contains(c) && seen.Add(c)).ToList());
                }

                // And what names one of this story's quests, where no other story has a quest so named.
                ids.AddRange(instances
                    .Where(kv => !linked.Contains(kv.Key) && storiesWithQuest.TryGetValue(kv.Value.Name, out var at) && at.Count == 1 && at.Contains(storyId) && seen.Add(kv.Key))
                    .Select(kv => kv.Key)
                    .OrderBy(id => id));

                // 0.8.4: and what has items in one of them.
                ids.AddRange(items
                    .Where(kv => kv.Value.Any(i => storiesWithQuest.TryGetValue(i.Instance, out var at) && at.Count == 1 && at.Contains(storyId)) && seen.Add(kv.Key))
                    .Select(kv => kv.Key)
                    .OrderBy(id => id));

                foreach (var id in ids)
                {
                    if (childIdsOf(id) is null && items.TryGetValue(id, out var spread))
                    {
                        PlaceItems(placement, storyId, id, spread);
                        continue;
                    }

                    var name = instances.TryGetValue(id, out var instance) ? instance.Name : null;
                    var isMeta = childIdsOf(id) != null;
                    var quest = isMeta || name is null ? default : quests.FirstOrDefault(q => q.Name == name);

                    // Another story's instance, and that story lists it: it shows there.
                    if (!isMeta && quest.Name is null && name != null && storiesWithQuest.TryGetValue(name, out var homes)
                        && (linked.Contains(id) ? homes.Any(h => links.TryGetValue(h, out var theirs) && theirs.Contains(id)) : homes.Count == 1))
                    {
                        continue;
                    }

                    if (!placed.Add((id, null)))
                    {
                        continue;
                    }

                    if (isMeta)
                    {
                        placement.Metas.Add(id);
                    }
                    else if (quest.Name is null)
                    {
                        placement.Outside.Add(id);
                    }
                    else
                    {
                        if (!placement.ByQuest.TryGetValue(quest.Id, out var list))
                        {
                            placement.ByQuest[quest.Id] = list = new List<int>();
                        }

                        list.Add(id);
                    }
                }
            }

            return result;

            // Under each of this story's quests that has items of it. A name more than one story has goes
            // by the links. What no quest anywhere has stays with the stories that link the achievement.
            void PlaceItems(StoryPlacement placement, int storyId, int id, IReadOnlyList<StoryItem> spread)
            {
                var isLinkedHere = links.TryGetValue(storyId, out var own) && own.Contains(id);
                var quests = stories.First(s => s.StoryId == storyId).Quests;
                var outside = new List<StoryItem>();
                foreach (var group in spread.GroupBy(i => i.Instance))
                {
                    if (!storiesWithQuest.TryGetValue(group.Key, out var homes))
                    {
                        if (isLinkedHere)
                        {
                            outside.AddRange(group);
                        }

                        continue;
                    }

                    var quest = quests.FirstOrDefault(q => q.Name == group.Key);
                    if (quest.Name is null || (homes.Count > 1 && !isLinkedHere) || !placed.Add((id, group.Key)))
                    {
                        continue;
                    }

                    if (!placement.ByQuest.TryGetValue(quest.Id, out var list))
                    {
                        placement.ByQuest[quest.Id] = list = new List<int>();
                    }

                    list.Add(id);
                    if (!placement.QuestItems.TryGetValue(quest.Id, out var at))
                    {
                        placement.QuestItems[quest.Id] = at = new Dictionary<int, IReadOnlyList<StoryItem>>();
                    }

                    at[id] = group.ToList();
                }

                // Once, however many stories link it.
                if (outside.Count > 0 && placed.Add((id, string.Empty)))
                {
                    placement.Outside.Add(id);
                    placement.OutsideItems[id] = outside.OrderBy(i => i.Bit).ToList();
                }
            }
        }
    }
}
