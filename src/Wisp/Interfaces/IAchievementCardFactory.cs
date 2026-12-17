using Wisp.Models;
using Wisp.UserInterface.Controls;
using Wisp.WikiData.Achievement;

namespace Wisp.Interfaces
{
    // Phase 40. Replaces IAchievementListItemFactory -- deleted in Phase 44 along with
    // AchievementListItem/AchievementButton, the View/DetailsButton path this supersedes.
    public interface IAchievementCardFactory
    {
        AchievementCard Create(AchievementTableEntry achievement, string icon, GuidanceInfo guidance = null, IHereCardActions hereCardActions = null, int? rank = null, string lockReason = null);
    }
}
