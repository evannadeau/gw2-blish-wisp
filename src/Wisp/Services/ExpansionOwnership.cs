using System;
using System.Collections.Generic;
using System.Linq;
using Wisp.Models;

namespace Wisp.Services
{
    // 0.3.2: which expansion story seasons an account owns, from /v2/account's `access` list. Seasons are
    // matched by their /v2/stories/seasons GUID (names are localised). Only expansion seasons are in the
    // map: My Story, Living World and The Icebrood Saga are never flagged, whatever the account holds.
    public static class ExpansionOwnership
    {
        // GUIDs checked against GET /v2/stories/seasons?ids=all on 2026-12-15.
        private static readonly Dictionary<string, string> AccessBySeasonId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["B8901E58-DC9D-4525-ADB2-79C93593291E"] = "HeartOfThorns",
            ["EAB597C0-C484-4FD3-9430-31433BAC81B6"] = "PathOfFire",
            ["D1B709AB-92B6-4EE9-8B40-2B7C628E5022"] = "EndOfDragons",
            ["AEE99452-D323-4ABB-8F49-D7C0A752CBD1"] = "SecretsOfTheObscure",
            ["5EFFBB71-7C6D-4594-A87D-88B8CF38FDA3"] = "JanthirWilds",
            ["5F35F25C-AE33-4D92-A061-227CE54FA5DC"] = "VisionsOfEternity",
        };

        // 1.0.1: whether the account has an expansion, by its name as the API writes it in the list or anywhere else. True as well when the
        // list can't tell, so an expansion is never called missing by mistake:
        // - without a list (not fetched, denied, failed, or empty);
        // - Visions of Eternity, which the API leaves out for everybody (github.com/gw2-api/issues/issues/118);
        // - Heart of Thorns next to Path of Fire, which it came with: the API then lists only Path of Fire (issue 86 there).
        public static bool Owns(IReadOnlyCollection<string> access, string expansion)
        {
            if (access is null || access.Count == 0)
            {
                return true;
            }

            var name = Normalize(expansion);
            return name == "visionsofeternity"
                || access.Any(a => Normalize(a) == name)
                || (name == "heartofthorns" && access.Any(a => Normalize(a) == "pathoffire"));
        }

        // Letters and digits only, in lower case: the list has "HeartOfThorns", the achievement groups "Heart of Thorns".
        public static string Normalize(string name)
            => new string((name ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

        // Season ids whose expansion is missing from access. Null or empty access (not fetched, denied,
        // failed) flags nothing: everything shows as owned.
        public static HashSet<string> UnownedSeasonIds(IEnumerable<StorySeasonInfo> seasons, IReadOnlyCollection<string> access)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (seasons is null)
            {
                return result;
            }

            foreach (var season in seasons.Where(s => s?.Id != null))
            {
                if (AccessBySeasonId.TryGetValue(season.Id.Trim(), out var needed) && !Owns(access, needed))
                {
                    _ = result.Add(season.Id);
                }
            }

            return result;
        }
    }
}
