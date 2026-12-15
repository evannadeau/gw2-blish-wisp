using Wisp.WikiData.Achievement;
using Wisp.UserInterface.Views;
using Gw2Sharp.WebApi.V2.Models;
using System.Collections.Generic;

namespace Wisp.Interfaces
{
    public interface IAchievementItemOverviewFactory
    {
        AchievementItemOverview Create(IEnumerable<(AchievementCategory, AchievementTableEntry)> achievements, string title);
    }
}
