using System;
using System.Threading;
using System.Threading.Tasks;
using Wisp.Models;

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

        // Loads the public story data: from the cache under the data folder, refetched when stale.
        Task LoadAsync(CancellationToken cancellationToken = default);

        // Module forwards Blish's SubtokenUpdated here.
        void OnSubtokenUpdated();

        // Module's 20 s subtoken wait ran out without one.
        void OnSubtokenWaitExpired();

        // The Story tab calls this when it opens: fetches the current character's quests unless a copy
        // younger than the cache window exists (or force is set). Also marks that someone is looking, so
        // later character changes fetch too.
        Task RequestCharacterProgressAsync(bool force = false);
    }
}
