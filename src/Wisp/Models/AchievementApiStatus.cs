namespace Wisp.Models
{
    // Whether the account's own achievement progress is in, and if not, why. Derived by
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
        public const string Saved = "Progress from your last session";

        // Null for Ok: there is nothing to say. hasProgress (0.27.0): the player sees saved progress meanwhile.
        public static string For(AchievementApiStatus status, bool hasProgress = false)
        {
            if (hasProgress && status != AchievementApiStatus.Ok)
            {
                return status == AchievementApiStatus.NoPermission ? Saved + ". Check API key."
                    : status == AchievementApiStatus.ApiUnreachable ? Saved + ". Can't reach the API."
                    : Saved;
            }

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
