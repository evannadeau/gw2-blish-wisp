using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Wisp.Models;
using Wisp.Models.Persistence;
using Wisp.Services;

namespace Wisp.Interfaces
{
    // Story tab (0.2.0): which part of the GW2 story the current character is in. Read-only for now --
    // the groundwork for suggesting achievements along the way.
    public interface IStoryService : IDisposable
    {
        StoryStatus Status { get; }

        // Mumble's current character name, or null at character select / without GW2.
        string CharacterName { get; }

        // The last computed progress for CharacterName; null until one has loaded.
        StoryProgressSnapshot Snapshot { get; }

        // Raised (off the main thread) whenever Status, CharacterName or Snapshot may have changed.
        event Action Changed;

        // 0.4.0: story id -> related achievement ids (story_achievements.json from the wisp-data repo).
        // Empty until loaded, and stays empty if the file can't be fetched. Replaced, never mutated.
        IReadOnlyDictionary<int, IReadOnlyList<int>> StoryAchievements { get; }

        // 0.7.2: achievement id -> place in wiki order, lower first (from wiki_order.json). Same rules.
        IReadOnlyDictionary<int, int> WikiRanks { get; }

        // 0.8.0: achievement id -> the story quest it belongs to (story_instances.json). Same rules.
        IReadOnlyDictionary<int, StoryInstance> Instances { get; }

        // 0.8.4: achievement id -> its items and the instance each is in (story_instance_items.json). Same rules.
        IReadOnlyDictionary<int, IReadOnlyList<StoryItem>> InstanceItems { get; }

        // 0.3.0: the story the tab treats as current for the snapshot's character: a pin beats a detected
        // move, which beats the heuristic guess. 0.12.23: a new quest clears the pin (StoryPinRule).
        StorySelection Selection { get; }

        // 0.3.0: raised when per-character state worth saving changed (pin, detected move, seen quests).
        event Action StateChanged;

        // 0.3.0: the Story tab's expanded/collapsed nodes, kept for the module's lifetime so reopening
        // the tab finds the tree as it was left. Main thread only.
        IDictionary<string, bool> SessionExpandState { get; }

        // 0.3.0: pins storyId as "I'm here" for the current character; null clears the pin.
        void PinStory(int? storyId);

        // 0.3.0: deep copy of the per-character state, for PersistenceService.Save.
        Dictionary<string, StoryCharacterState> SnapshotState();

        // 0.30.0: every character by the game's API, of every account of this session, so a problem report can replace the names. Empty
        // until it's known.
        IReadOnlyCollection<string> AccountCharacters { get; }

        // 0.3.0: restores the per-character state from persistanceStorage.json.
        void LoadState(IPersistenceService persistenceService);

        // Loads the public story data: from the cache under the data folder, refetched when stale.
        Task LoadAsync(CancellationToken cancellationToken = default);

        // Module forwards Blish's SubtokenUpdated here.
        void OnSubtokenUpdated();

        // Module's subtoken wait ran out without one.
        void OnSubtokenWaitExpired();

        // The Story tab calls this when it opens: fetches the current character's quests unless a copy
        // younger than the cache window exists (or force is set; force, and the first fetch per character
        // this session, also skip Gw2Sharp's HTTP cache). Also marks that someone is looking, so
        // later character changes fetch too.
        Task RequestCharacterProgressAsync(bool force = false);

        // 0.8.3: downloads the data files again, applies them, then fetches the character's quests. A call
        // while one is running returns that one. A failed or unusable download keeps the copy held.
        Task RefreshAsync();

        bool IsRefreshing { get; }
    }
}
