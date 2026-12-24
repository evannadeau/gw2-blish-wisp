using System;
using System.Collections.Generic;
using System.Linq;

namespace Wisp.Models.Persistence
{
    // 0.22.0 (docs/PER-CHARACTER-DESIGN.md): wisp/profiles/index.json. Which Pathing profiles there are and which one is live.
    // The choices themselves are in a file per profile and per character's layer (PathingProfileStore).
    public class PathingProfileIndex
    {
        public int Version { get; set; } = 1;

        public List<PathingProfileEntry> Profiles { get; set; } = new List<PathingProfileEntry>();

        // The id of the profile that's on in Pathing.
        public string Live { get; set; }

        // "Each character keeps its own changes on top".
        public bool PerCharacter { get; set; }

        // Whose layer is on in Pathing. Null with PerCharacter off, or until a character is seen after it's turned on.
        public string LiveCharacter { get; set; }

        // The profile a character Wisp hasn't seen yet gets; null for the one that's live then.
        public string NewCharacters { get; set; }

        // By character name.
        public Dictionary<string, PathingProfileCharacter> Characters { get; set; } = new Dictionary<string, PathingProfileCharacter>();

        // Live and LiveCharacter are still being put on, or Pathing may not have saved it yet: a start that finds this puts them
        // on again.
        public bool Applying { get; set; }

        public PathingProfileEntry Find(string id) => id is null ? null : this.Profiles.FirstOrDefault(p => p.Id == id);

        // The character's entry, made if it isn't there.
        public PathingProfileCharacter CharacterOf(string name)
        {
            if (!this.Characters.TryGetValue(name, out var character))
            {
                this.Characters[name] = character = new PathingProfileCharacter { Id = NewId() };
            }

            return character;
        }

        public static string NewId() => Guid.NewGuid().ToString("N").Substring(0, 12);

        public PathingProfileIndex Clone() => new PathingProfileIndex
        {
            Version = this.Version,
            Profiles = this.Profiles.Select(p => new PathingProfileEntry { Id = p.Id, Name = p.Name }).ToList(),
            Live = this.Live,
            PerCharacter = this.PerCharacter,
            LiveCharacter = this.LiveCharacter,
            NewCharacters = this.NewCharacters,
            Characters = this.Characters.ToDictionary(kv => kv.Key, kv => new PathingProfileCharacter { Id = kv.Value.Id, Profile = kv.Value.Profile }),
            Applying = this.Applying,
        };
    }

    public class PathingProfileEntry
    {
        public string Id { get; set; }

        public string Name { get; set; }
    }

    public class PathingProfileCharacter
    {
        // Names the character's layer files.
        public string Id { get; set; }

        // The profile it last used; null when that isn't known.
        public string Profile { get; set; }
    }
}
