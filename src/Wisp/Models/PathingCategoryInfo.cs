namespace Wisp.Models
{
    // 0.13.0 (docs/NO-SPOILERS-DESIGN.md): one Pathing category as the hide buttons see it, read in one pass over
    // Pathing's tree. RawInactive is the category's own state (its explicit override, else the pack default), not the
    // inherited one, so it is never the 100 ms stale evaluated view. Handle is Pathing's category object, so a pass can
    // call the SetInactive(PathingCategory, bool) overload without a Find per write; null in tests.
    public sealed class PathingCategoryInfo
    {
        public const int NoAchievement = -1;

        public PathingCategoryInfo(string categoryNamespace, string displayName, int achievementId, bool rawInactive, object handle = null)
        {
            this.Namespace = categoryNamespace;
            this.DisplayName = displayName ?? string.Empty;
            this.AchievementId = achievementId;
            this.RawInactive = rawInactive;
            this.Handle = handle;
        }

        public string Namespace { get; }

        public string DisplayName { get; }

        // The category's own achievementId attribute, or NoAchievement.
        public int AchievementId { get; }

        public bool RawInactive { get; }

        public object Handle { get; }

        public override string ToString() => this.Namespace;
    }
}
