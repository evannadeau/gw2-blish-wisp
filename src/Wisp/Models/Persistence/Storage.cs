using System;
using System.Collections.Generic;

namespace Wisp.Models.Persistence
{
    public class Storage
    {
        // The old AchievementInformation / ItemInformation dictionaries (detail-window positions) were
        // dropped with the legacy detail windows in Batch H Phase 53. System.Text.Json ignores unknown
        // members by default, so a persistanceStorage.json that still carries those keys loads cleanly.

        public Dictionary<int, List<int>> ManualCompletedAchievements { get; set; } = new Dictionary<int, List<int>>();

        public List<int> TrackedAchievements { get; set; } = new List<int>();

        // Phase 31: the Here list's "don't offer me this" state. Owned at runtime by
        // HereExclusionService (PersistenceService.Save() rebuilds Storage from the services), these are
        // only its on-disk shape. Snooze values are UTC instants, serialised ISO-8601 by System.Text.Json.
        public List<int> HiddenAchievements { get; set; } = new List<int>();

        public Dictionary<int, DateTime> SnoozedAchievements { get; set; } = new Dictionary<int, DateTime>();

        // Phase 16: namespaces HuntService flipped active for a tracked achievement's routes -- id -> the
        // namespaces *we* enabled (leaf + inactive ancestors), so untracking reverts only what we touched.
        public Dictionary<int, List<string>> HuntEnabledNamespaces { get; set; } = new Dictionary<int, List<string>>();

        // 0.12.25: the same for reveals (Pack items' "show this route" click), so a reveal open at shutdown can still be
        // hidden after a restart. Defaults empty so older files load.
        public Dictionary<int, List<string>> PackItemsRevealed { get; set; } = new Dictionary<int, List<string>>();

        // 0.21.0: the achievements whose routes are shown by hand. PackItemsRevealed can lag behind it while Pathing is away or
        // loading. Null in older files.
        public List<int> HandShown { get; set; }

        // 0.20.0: points, paths or both, for the achievements that don't follow the setting. Owned at runtime by
        // RoutePartsService. Defaults empty so older files load.
        public Dictionary<int, RouteParts> RouteParts { get; set; } = new Dictionary<int, RouteParts>();

        // 0.35.0: by shown achievement, the maps where nothing of it was left when the player was last there. Owned at runtime by
        // RoutePartsService. Defaults empty so older files load.
        public Dictionary<int, List<int>> DoneMaps { get; set; } = new Dictionary<int, List<int>>();

        // 0.35.0: by achievement, the categories that are off in Pathing only because their maps are done: they go back on when one opens
        // again. Owned at runtime by HuntService. Defaults empty so older files load.
        public Dictionary<int, List<string>> UntickedAsDone { get; set; } = new Dictionary<int, List<string>>();

        // Unlabelled marker-pack pins the player dismissed, per achievement id. Owned at runtime by
        // DismissedPinService; this is only its on-disk shape. Defaults empty so older files load.
        public Dictionary<int, List<DismissedPin>> DismissedPins { get; set; } = new Dictionary<int, List<DismissedPin>>();

        // 0.3.0: the Story tab's per-character state, keyed by character name. Owned at runtime by
        // StoryService; defaults empty so older files load.
        public Dictionary<string, StoryCharacterState> StoryCharacters { get; set; } = new Dictionary<string, StoryCharacterState>();

        // 0.21.0 (docs/PER-CHARACTER-DESIGN.md): with "Target List per character" on, whose list the fields above hold, and
        // the other characters' lists by name. Null and empty otherwise.
        public string LiveCharacter { get; set; }

        public Dictionary<string, CharacterList> Characters { get; set; } = new Dictionary<string, CharacterList>();

        // 0.24.0 (docs/PROFILES-PAGE-DESIGN.md): which of TrackedAchievements are in All characters. Null in older files. Characters has
        // the live character too when it has a copy of its own of one of these.
        public List<int> ForAll { get; set; }

        // 0.28.0: whose list TrackedAchievements was when "Target List per character" was turned off. Null in older files, and
        // while it's on.
        public string TurnedOffOn { get; set; }

        // 0.24.0: the All characters section of the Target List is folded. For every character, like the window's place.
        public bool AllCharactersFolded { get; set; }

        // 0.25.0: how many rows a fitted Target List shows before it scrolls. Older files start at the default (WindowFit.DefaultMaxRows).
        public int TargetListMaxRows { get; set; } = 15;

        // 0.23.0: the version of the newest "What's new" note the player has dismissed. Null in older files.
        public string NotesSeen { get; set; }

        public int TrackWindowLocationX { get; set; } = -1;

        public int TrackWindowLocationY { get; set; } = -1;

        // 0.12.3: the Target List's outer rectangle as fractions of the screen (top-left X/Y, width, height); -1 =
        // not saved yet (an older file), in which case the pixel fields above are converted using the current
        // screen. The pixel fields are still written, for compatibility.
        public double TrackWindowLocationXFraction { get; set; } = -1;

        public double TrackWindowLocationYFraction { get; set; } = -1;

        public double TrackWindowWidthFraction { get; set; } = -1;

        public double TrackWindowHeightFraction { get; set; } = -1;

        // 0.12.4: the Inspector's (default instance) and the main Wisp window's outer rectangles as fractions of the
        // screen; -1 = not saved yet, in which case Blish's default placement stands. The Wisp window's pixel size
        // fields below are still written and are used when no fractions are saved.
        public double InspectorXFraction { get; set; } = -1;

        public double InspectorYFraction { get; set; } = -1;

        public double InspectorWidthFraction { get; set; } = -1;

        public double InspectorHeightFraction { get; set; } = -1;

        public double OverviewXFraction { get; set; } = -1;

        public double OverviewYFraction { get; set; } = -1;

        public double OverviewWidthFraction { get; set; } = -1;

        public double OverviewHeightFraction { get; set; } = -1;

        public bool ShowTrackWindow { get; set; } = false;

        public int TrackWindowCompactWidth { get; set; } = -1;

        public int TrackWindowCompactHeight { get; set; } = -1;

        // Phase 42: the Wisp window's own chosen size, once CanResize lets it have one -- -1 means
        // "never resized", so the screen-fraction default in AchievementOverviewWindow still applies.
        public int OverviewWindowWidth { get; set; } = -1;

        public int OverviewWindowHeight { get; set; } = -1;
    }
}
