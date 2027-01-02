// 0.27.0: whose word the achievement progress is, and what follows from that. Blish-free, so the test project links it.
using System;
using Wisp.Models;

namespace Wisp.Services
{
    public enum ProgressSource
    {
        None,

        // From Wisp's own file, as the account was when Blish last ran (SavedProgressStore).
        Saved,

        // From the game's API, this session.
        Account,
    }

    public static class ProgressRule
    {
        // Saved progress is a stand-in: it never stops the first real fetch or a retry.
        // keyKnown: whose the newest API key is. Until the API says so, the progress can be another account's.
        public static bool MustFetch(ProgressSource source, bool forceRefresh, bool keyKnown) => forceRefresh || source != ProgressSource.Account || !keyKnown;

        // Ok only for the account's own progress. Behind saved progress a missing permission or an API that's down is still told.
        // An earlier answer still counts as Ok after a failed refresh: the progress shown is just a poll old.
        public static AchievementApiStatus Status(ProgressSource source, bool subtokenReceived, Func<bool> hasPermissions, bool lastFetchFailed)
            => source == ProgressSource.Account ? AchievementApiStatus.Ok
                : !subtokenReceived ? AchievementApiStatus.Loading
                : !hasPermissions() ? AchievementApiStatus.NoPermission
                : lastFetchFailed ? AchievementApiStatus.ApiUnreachable
                : AchievementApiStatus.Loading;
    }
}
