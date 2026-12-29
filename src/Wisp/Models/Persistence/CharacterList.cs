using System.Collections.Generic;

namespace Wisp.Models.Persistence
{
    // 0.21.0 (docs/PER-CHARACTER-DESIGN.md): one character's Target List while another character is on.
    public class CharacterList
    {
        public List<int> Tracked { get; set; } = new List<int>();

        // The achievements with their own points/paths choice.
        public Dictionary<int, RouteParts> RouteParts { get; set; } = new Dictionary<int, RouteParts>();

        // Routes shown by hand.
        public List<int> Revealed { get; set; } = new List<int>();

        [System.Text.Json.Serialization.JsonIgnore]
        public bool IsEmpty => this.Tracked.Count == 0 && this.RouteParts.Count == 0 && this.Revealed.Count == 0;

        public CharacterList Clone() => new CharacterList
        {
            Tracked = new List<int>(this.Tracked ?? new List<int>()),
            RouteParts = new Dictionary<int, RouteParts>(this.RouteParts ?? new Dictionary<int, RouteParts>()),
            Revealed = new List<int>(this.Revealed ?? new List<int>()),
        };
    }
}
