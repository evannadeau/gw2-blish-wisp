namespace Quarry.Models
{
    // Whether the account's achievement progress is available, and if not, why. Derived by
    // IAchievementService.ApiStatus from state it already has; the Target List's Here strip, the
    // Inspector and the Here tab all show the same one-line text for it.
    public enum AchievementApiStatus
    {
        Ok,
        Loading,
        NoPermission,
        ApiUnreachable,
    }

    public static class AchievementApiStatusText
    {
        // Null for Ok: there is nothing to say.
        public static string For(AchievementApiStatus status)
        {
            switch (status)
            {
                case AchievementApiStatus.Loading:
                    return "Loading achievement data…";
                case AchievementApiStatus.NoPermission:
                    return "Achievements unavailable. Check API key.";
                case AchievementApiStatus.ApiUnreachable:
                    return "Achievements unavailable. Can't reach the API.";
                default:
                    return null;
            }
        }
    }
}
