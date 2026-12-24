using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Interfaces;
using Wisp.Models.Persistence;

namespace Wisp.Services
{
    // 0.21.0 (docs/PER-CHARACTER-DESIGN.md): with the setting on, each character keeps its own Target List, points/paths
    // choices and hand-shown routes. The live character's are in the services themselves, as they are with the setting off;
    // this holds the other characters'. Blish-free, so the test project links it. Update runs on the main thread.
    public class CharacterSwitchService
    {
        private readonly IAchievementTrackerService achievementTrackerService;
        private readonly IHuntService huntService;
        private readonly IRoutePartsService routePartsService;
        private readonly Func<bool> enabled;
        private readonly Func<string> characterName;
        private readonly Action<string> logInfo;
        private readonly Dictionary<string, CharacterList> others = new Dictionary<string, CharacterList>(StringComparer.Ordinal);

        public CharacterSwitchService(IAchievementTrackerService achievementTrackerService, IHuntService huntService, IRoutePartsService routePartsService, Func<bool> enabled, Func<string> characterName, Action<string> logInfo)
        {
            this.achievementTrackerService = achievementTrackerService;
            this.huntService = huntService;
            this.routePartsService = routePartsService;
            this.enabled = enabled;
            this.characterName = characterName;
            this.logInfo = logInfo ?? (_ => { });
        }

        // Raised after a switch, or when the setting was turned on or off, so the module saves soon after.
        public event Action Changed;

        // Held for a whole switch. A save takes it too, so it can't write one character's list under another's name.
        public object SyncRoot { get; } = new object();

        // Whose list is live; null while the setting is off or no character has been seen since it was turned on.
        public string LiveCharacter { get; private set; }

        // The other characters' lists, copied for a save.
        public Dictionary<string, CharacterList> Snapshot()
        {
            lock (this.SyncRoot)
            {
                return this.others.ToDictionary(kv => kv.Key, kv => kv.Value.Clone(), StringComparer.Ordinal);
            }
        }

        // forgetRevealed: "Turn off Wisp's routes on disable" is on, so routes shown by hand don't outlive a restart.
        public void Load(string liveCharacter, IReadOnlyDictionary<string, CharacterList> saved, bool forgetRevealed)
        {
            lock (this.SyncRoot)
            {
                this.LiveCharacter = string.IsNullOrWhiteSpace(liveCharacter) ? null : liveCharacter;

                foreach (var entry in saved ?? new Dictionary<string, CharacterList>())
                {
                    if (entry.Value is null)
                    {
                        continue;
                    }

                    var list = entry.Value.Clone();
                    if (forgetRevealed)
                    {
                        list.Revealed.Clear();
                    }

                    this.others[entry.Key] = list;
                }
            }
        }

        // The saved file was edited outside Wisp while another character's list was live there: adds to that character's list.
        // False when the list is the live one, or everyone's.
        public bool AddTracked(string character, IReadOnlyCollection<int> achievements)
        {
            lock (this.SyncRoot)
            {
                if (character is null || this.LiveCharacter is null || character == this.LiveCharacter || !this.others.TryGetValue(character, out var list))
                {
                    return false;
                }

                list.Tracked = list.Tracked.Union(achievements).ToList();
                return true;
            }
        }

        // Every frame. Does nothing until the setting or the character changes.
        public void Update()
        {
            var on = this.enabled();
            var name = on ? this.characterName() : null;

            // On, and no character yet (character select, loading): whatever is live stays.
            if (on ? string.IsNullOrWhiteSpace(name) || name == this.LiveCharacter : this.LiveCharacter is null)
            {
                return;
            }

            lock (this.SyncRoot)
            {
                if (this.LiveCharacter != null)
                {
                    this.others[this.LiveCharacter] = this.Capture();
                }

                if (!on)
                {
                    this.logInfo("Target List per character: off; the current list is now everyone's.");
                }
                else if (this.LiveCharacter is null)
                {
                    this.logInfo("Target List per character: on; this character keeps the current list.");
                }
                else if (this.others.TryGetValue(name, out var next))
                {
                    this.Apply(next);
                    this.logInfo($"Target List per character: switched to this character's list ({next.Tracked.Count} tracked).");
                }
                else
                {
                    this.logInfo("Target List per character: new character, starting with a copy of the current list.");
                }

                this.LiveCharacter = name;

                if (name != null)
                {
                    _ = this.others.Remove(name);
                }
            }

            this.Changed?.Invoke();
        }

        private CharacterList Capture() => new CharacterList
        {
            Tracked = this.achievementTrackerService.ActiveAchievements.ToList(),
            RouteParts = this.routePartsService.Choices.ToDictionary(kv => kv.Key, kv => kv.Value),
            Revealed = this.huntService.RevealedIds.ToList(),
        };

        // The choices go last: dropping an achievement forgets its choice. A step that fails (a window that listens, say) doesn't
        // stop the next: half a list must never be saved as this character's.
        private void Apply(CharacterList list)
        {
            foreach (var step in new Action[]
            {
                () => this.huntService.ReplaceReveals(Array.Empty<int>()),
                () => this.achievementTrackerService.Replace(list.Tracked),
                () => this.huntService.ReplaceReveals(list.Revealed),
                () => this.routePartsService.Replace(list.RouteParts),
            })
            {
                try
                {
                    step();
                }
                catch (Exception ex)
                {
                    this.logInfo($"Target List per character: a step of the switch failed: {ex}");
                }
            }
        }
    }
}
