using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Models;

namespace Wisp.Services
{
    // 0.22.0 (docs/PER-CHARACTER-DESIGN.md): what a Pathing profile says about each category, or what one character has
    // different from it. Pure, so the test project links it.
    public sealed class PathingChoices
    {
        // Category to on or off, by its own state.
        public Dictionary<string, bool> States { get; private set; } = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        // What Restore goes by. In a layer, null means the same as in the profile.
        public PathingSnapshot Hidden { get; set; }

        // For putting the list of profiles together again if it's lost: the profile's name, or the layer's character.
        public string Name { get; set; }

        public bool IsEmpty => this.States.Count == 0 && this.Hidden is null;

        public PathingChoices Clone() => new PathingChoices
        {
            States = new Dictionary<string, bool>(this.States, StringComparer.OrdinalIgnoreCase),
            Hidden = this.Hidden?.Clone(),
            Name = this.Name,
        };

        // This with the other's choices over it.
        public PathingChoices With(IEnumerable<KeyValuePair<string, bool>> over)
        {
            var result = this.Clone();
            foreach (var entry in over)
            {
                result.States[entry.Key] = entry.Value;
            }

            return result;
        }

        // The player's own choices: what's on now, less what Wisp turned on.
        public static Dictionary<string, bool> OwnStates(IEnumerable<PathingCategoryInfo> categories, IReadOnlyCollection<string> wispHeld)
        {
            var held = new HashSet<string>(wispHeld ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var own = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            foreach (var category in categories)
            {
                own[category.Namespace] = !category.RawInactive && !held.Contains(category.Namespace);
            }

            return own;
        }

        // What a character has different from the profile. unknown gets the categories the profile doesn't have yet (a new pack):
        // they belong in the profile. What the old layer says about packs that aren't loaded is kept, unless the profile
        // says the same by now. hidden is what Restore goes by: one of the new ones that a Hide turned off is on in the profile, and the
        // Hide is the character's.
        public static PathingChoices LayerOf(PathingChoices oldLayer, PathingChoices profile, IReadOnlyDictionary<string, bool> own, PathingSnapshot hidden, out Dictionary<string, bool> unknown)
        {
            var layer = new PathingChoices { Name = oldLayer?.Name };
            unknown = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in own)
            {
                if (!profile.States.TryGetValue(entry.Key, out var on))
                {
                    var wasHidden = !entry.Value && hidden != null && hidden.WasOn.Contains(entry.Key);
                    unknown[entry.Key] = entry.Value || wasHidden;

                    if (wasHidden)
                    {
                        layer.States[entry.Key] = false;
                    }
                }
                else if (on != entry.Value)
                {
                    layer.States[entry.Key] = entry.Value;
                }
            }

            foreach (var entry in oldLayer?.States ?? new Dictionary<string, bool>())
            {
                if (!own.ContainsKey(entry.Key) && !(profile.States.TryGetValue(entry.Key, out var on) && on == entry.Value))
                {
                    layer.States[entry.Key] = entry.Value;
                }
            }

            return layer;
        }

        // The categories to turn on and off so that Pathing shows the profile with the layer over it, in the given order (parents
        // first). One that neither knows goes back to the player's own state.
        public static void Plan(IEnumerable<PathingCategoryInfo> categories, IReadOnlyDictionary<string, bool> own, PathingChoices profile, PathingChoices layer, out List<PathingCategoryInfo> turnOn, out List<PathingCategoryInfo> turnOff)
        {
            turnOn = new List<PathingCategoryInfo>();
            turnOff = new List<PathingCategoryInfo>();

            foreach (var category in categories)
            {
                var ns = category.Namespace;
                if (!(layer != null && layer.States.TryGetValue(ns, out var on)) && !profile.States.TryGetValue(ns, out on))
                {
                    on = own[ns];
                }

                if (on == category.RawInactive)
                {
                    (on ? turnOn : turnOff).Add(category);
                }
            }
        }

        // A new category that a Hide turned off before this profile saw it is on in it: the Hide belongs to what was live. True when
        // there were any.
        public static bool AddHidden(ref PathingChoices profile, PathingChoices layer, PathingSnapshot hiddenUntilNow)
        {
            var (known, over, own) = (profile.States, layer?.States, HiddenOf(profile, layer));
            var add = hiddenUntilNow.WasOn.Where(ns => !known.ContainsKey(ns) && !(over?.ContainsKey(ns) ?? false) && !(own?.Knows(ns) ?? false)).ToList();

            if (add.Count > 0)
            {
                profile = profile.With(add.Select(ns => new KeyValuePair<string, bool>(ns, true)));
            }

            return add.Count > 0;
        }

        // What Restore goes by with the layer over the profile. The layer's own record alone isn't enough: what a Hide turned off in
        // the profile since is off here too, and would never come back.
        public static PathingSnapshot HiddenOf(PathingChoices profile, PathingChoices layer)
            => layer is null ? profile.Hidden : Combine(layer, profile.Hidden, ns => profile.States.TryGetValue(ns, out var on) && on);

        // The layer's record with what's under it added: what that says was on and is off now (isOn is false). Not what the layer
        // has a choice of its own about: that's on, or it was the player who turned it off.
        public static PathingSnapshot Combine(PathingChoices layer, PathingSnapshot under, Func<string, bool> isOn)
        {
            var hidden = layer.Hidden?.Clone() ?? under?.Clone() ?? new PathingSnapshot();

            if (layer.Hidden is null)
            {
                _ = hidden.WasOn.RemoveWhere(layer.States.ContainsKey);
                return hidden;
            }

            foreach (var ns in (under?.WasOn ?? Enumerable.Empty<string>()).Where(ns => !layer.States.ContainsKey(ns) && !isOn(ns)))
            {
                _ = hidden.WasOn.Add(ns);
                _ = hidden.WasOff.Remove(ns);
            }

            return hidden;
        }

        public static bool SameHidden(PathingSnapshot a, PathingSnapshot b)
            => (a is null || a.IsEmpty)
                ? b is null || b.IsEmpty
                : b != null && a.WasOn.SetEquals(b.WasOn) && a.WasOff.SetEquals(b.WasOff);

        // A name that isn't in use: "Main", then "Main 2". Never empty, and short enough for the dropdown.
        public static string UniqueName(string wanted, IEnumerable<string> taken)
        {
            var name = string.Join(" ", (wanted ?? string.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            name = name.Length == 0 ? "Profile" : name.Length > MaxName ? name.Substring(0, MaxName).TrimEnd() : name;

            var used = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase) { LoadedOne };
            var result = name;
            for (var i = 2; used.Contains(result); i++)
            {
                var suffix = $" {i}";
                result = name.Substring(0, Math.Min(name.Length, MaxName - suffix.Length)).TrimEnd() + suffix;
            }

            return result;
        }

        public const int MaxName = 30;

        // An entry in the "New characters start with" dropdown, so no profile can be called that.
        public const string LoadedOne = "The loaded one";
    }
}
