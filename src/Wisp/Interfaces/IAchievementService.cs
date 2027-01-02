using Wisp.Models;
using Wisp.WikiData.Achievement;
using Gw2Sharp.WebApi.V2.Models;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Wisp.Interfaces
{
    public interface IAchievementService : IDisposable
    {
        IReadOnlyList<AchievementTableEntry> Achievements { get; }

        // Lazy -- achievement_tables.json (20.7 MB) is only parsed the first time this is awaited.
        // See AchievementService.LoadAsync (Phase 46).
        Task<IReadOnlyList<CollectionAchievementTable>> GetAchievementDetailsAsync();

        // 0.33.2: the same tables, read anew and not kept unless the lazy copy is there already.
        Task<IReadOnlyList<CollectionAchievementTable>> ReadAchievementTablesAsync();

        // The cached achievement_tables.json's own last-write time, so a UI element sourcing text from
        // it (the Inspector's Notes column, Phase 47) can say how current the guidance is.
        DateTime AchievementTablesSnapshotDate { get; }

        IEnumerable<AchievementGroup> AchievementGroups { get; }

        IEnumerable<AchievementCategory> AchievementCategories { get; }

        IEnumerable<AccountAchievement> PlayerAchievements { get; }

        IReadOnlyDictionary<int, AccountAchievement> PlayerAchievementsById { get; }

        IReadOnlyDictionary<int, AchievementTableEntry> AchievementsById { get; }

        // 0.27.0: there is progress to show, the account's own or what Wisp saved last session.
        bool HasProgress { get; }

        // Ok once the account's own achievements are in; otherwise why not (yet), also while saved progress is shown. To act on
        // progress (announce, untrack, track what's unfinished) ask for Ok; to show it, HasProgress is enough. Read it, don't
        // cache it: the permission part is checked live.
        AchievementApiStatus ApiStatus { get; }

        // Raised when a player-achievements fetch fails (ApiUnreachable) or the first subtoken arrives
        // (Loading may become NoPermission); a success raises PlayerAchievementsLoaded instead.
        event Action ApiStatusChanged;

        // Called once Blish has delivered this module's API subtoken, or by Module after a 2 minute wait
        // without one. Until then ApiStatus says Loading, not NoPermission: the permissions aren't known
        // yet, and a healthy key shouldn't flash a warning.
        void MarkSubtokenReceived();

        // 1.1.0: Blish handed over a new API key, its own one renewed or another account's. Asks whose it is, and for the progress when
        // that's another account's or there is none yet.
        Task OnNewKeyAsync();

        // 1.1.0: goes up when the progress turns out to be another account's than before, last session's included.
        int AccountSwitches { get; }

        // 1.1.0: done, but not by what the player did just now: nothing to report (ProgressOwner.OldNews). For an account's first answer.
        bool IsOldNews(int achievementId);

        // The progress changed: an answer from the API, a manual tick, saved progress at the start, or none any more because another
        // account logged in.
        event Action PlayerAchievementsLoaded;

        event Action ApiAchievementsLoaded;

        // True from a failed attempt at the GW2 API's achievement groups/categories until the next
        // attempt starts; the Wisp tab shows "loading" until then, not an error.
        bool ApiAchievementsFailed { get; }

        event Action ApiAchievementsLoadFailed;

        // 0.30.0: from the game's API, so a problem report can replace them: every account of this session. Empty until it's known.
        IReadOnlyCollection<string> AccountNames { get; }

        // The expansion an achievement belongs to when the account doesn't own it, else null. Also null
        // while account access is unknown (no permission, fetch failed): nothing is filtered then.
        string MissingExpansionFor(int achievementId);

        // What the game's API says the account has: the game and its expansions. Null until it answers.
        IReadOnlyCollection<string> AccountAccess { get; }

        // The API's final tier count, from the cache only; 0 while the record isn't in it.
        int TargetCountFor(int achievementId);

        // Asks for these achievements' API records (which hold the target count), batched and cached, so a
        // counter's target is known once it is shown or tracked. Cheap to call again: an id already cached,
        // or recently failed, costs no request. TargetCountsLoaded follows a fetch that brought records in,
        // on a background thread: marshal before touching controls.
        void RequestTargetCounts(IEnumerable<int> achievementIds);

        event Action TargetCountsLoaded;

        // 0.8.7: true when the game would show this achievement with a lock: it is flagged RequiresUnlock,
        // the account's record doesn't say Unlocked, and it isn't done. Read from the cached API record, so
        // false while that record isn't in. lockedText is the API's locked_text ("Unlocks a short time
        // after ..."), or null when it has none.
        bool IsLocked(int achievementId, out string lockedText);

        bool HasFinishedAchievement(int achievementId);

        bool HasFinishedAchievementBit(int achievementId, int positionIndex);

        // Same check as HasFinishedAchievementBit, but bit is already an API bit index (a marker pack's
        // achievementBit, not a wiki row) -- no MapRowToBit translation. Always false for a negative bit.
        bool HasFinishedBitIndex(int achievementId, int bit);

        Task LoadPlayerAchievements(bool forceRefresh = false, CancellationToken cancellationToken = default);
        void ToggleManualCompleteStatus(int achievementId, int bit);
        event Action ManualStepsChanged;
    }
}
