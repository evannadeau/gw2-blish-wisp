// 0.31.0 (docs/USAGE-STATS.md): one usage report, field for field what the server takes, and the fixed lists that go with it. No Blish in it,
// so the tests compile it.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Wisp.Services
{
    // Written to JSON as it is, names and order included. A new, changed or removed field means another Format, and asking the player again.
    // Only numbers, yes or no, and texts from a fixed list: nothing that says who or where someone is, or what they're after.
    public sealed class UsageReport
    {
        // 1.1.0: 2, with what the player clicks and searches. 1.0.x sends 1, and what it still had waiting goes in that one.
        public const int CurrentFormat = 2;

        // The server takes less than this.
        public const int MaxBytes = 2048;

        // Over several lines, so what the player is shown is the request to the letter.
        private static readonly JsonSerializerOptions Json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

        private static readonly Regex VersionStart = new Regex(@"^([0-9]{1,3})\.([0-9]{1,3})\.([0-9]{1,3})(?![0-9])", RegexOptions.CultureInvariant);

        public string Id { get; set; }

        public int Format { get; set; }

        public string Wisp { get; set; }

        public int Report { get; set; }

        public int Minutes { get; set; }

        public int TrackedStory { get; set; }

        public int TrackedOther { get; set; }

        public int TrackedPackItems { get; set; }

        public bool TargetList { get; set; }

        public int Guided2d { get; set; }

        public int Guided3d { get; set; }

        public int GuidedArrows { get; set; }

        public bool BhudLens { get; set; }

        public int PointsShown { get; set; }

        public int RoutesByHand { get; set; }

        public bool Pathing { get; set; }

        public string PackItems { get; set; }

        public int HideAll { get; set; }

        public int HideStory { get; set; }

        public int Restore { get; set; }

        public int CardEyes { get; set; }

        // Format 2, from here to SettingsSupport. Null in a report of format 1, which doesn't have them: the server takes no other names.
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? Searches { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? BadgeFilterAll { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? BadgeFilterHere { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? WispClicks { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? WaypointCopies { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? WikiLinks { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? StepsByHand { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? InspectorOpened { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? HelpOpened { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? SettingsGuide { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? SettingsTargetList { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? SettingsInspector { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? SettingsGeneral { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? SettingsHuntEsc { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? SettingsProfiles { get; set; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? SettingsSupport { get; set; }

        public int StepsGuided { get; set; }

        public int StepsUnguided { get; set; }

        public int AchievementsGuided { get; set; }

        public int AchievementsUnguided { get; set; }

        public int TabStory { get; set; }

        public int TabHere { get; set; }

        public int TabClosest { get; set; }

        public int TabAll { get; set; }

        public int Inspector { get; set; }

        public int Characters { get; set; }

        public bool TargetListPerCharacter { get; set; }

        public bool PathingPerCharacter { get; set; }

        public int PathingProfiles { get; set; }

        public IReadOnlyList<string> TurnedOff { get; set; }

        // Null when Wisp can't know it.
        public int? AchievementsDone { get; set; }

        public int? StoryDone { get; set; }

        public string ToJson() => JsonSerializer.Serialize(this, Json);

        // Three numbers of at most three digits: "0.31.0-beta" and "0.31.0.4" are "0.31.0".
        public static string VersionOf(string version)
        {
            var match = VersionStart.Match(version ?? string.Empty);
            return match.Success ? string.Join(".", match.Groups.Cast<Group>().Skip(1).Select(g => int.Parse(g.Value))) : "0.0.0";
        }

        // A random (version 4) one, as Guid.NewGuid().ToString() gives it.
        public static bool IsId(string id)
            => id != null && Regex.IsMatch(id, @"^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}\z", RegexOptions.CultureInvariant);
    }

    // What can be switched off, by the name it has in a report and Wisp's setting for it. A bit each, by position: only ever add at the end.
    public static class UsageFeatures
    {
        public const string PackItems = "packItems";
        public const string TargetListPerCharacter = "targetListPerCharacter";
        public const string PathingPerCharacter = "pathingPerCharacter";

        // Setting: null for the two that aren't a yes or no setting. Pack items is on while it's Tracked.
        public static readonly IReadOnlyList<(string Name, string Setting)> All = new[]
        {
            ("guide", "GuideToNearest"),
            ("guideHeading", "TargetListGuideHeading"),
            ("listArrows", "ShowArrowOnListItems"),
            ("listDistance", "ShowDistance"),
            ("hereInTargetList", "HereInTargetList"),
            ("hereNotice", "HereToast"),
            ("targetListOverlay", "TargetListOverlay"),
            ("inspectorOverlay", "InspectorOverlay"),
            ("autoUntrack", "AutoUntrackCompleted"),
            (PackItems, null),
            (TargetListPerCharacter, "TargetListPerCharacter"),
            (PathingPerCharacter, null),
            ("cornerIcon", "ShowCornerIcon"),
        };

        public static int Bit(string name)
        {
            for (var i = 0; i < All.Count; i++)
            {
                if (All[i].Name == name)
                {
                    return 1 << i;
                }
            }

            throw new ArgumentException("Not a feature", nameof(name));
        }

        public static List<string> Names(int bits) => All.Where((f, i) => (bits & (1 << i)) != 0).Select(f => f.Name).ToList();
    }
}
