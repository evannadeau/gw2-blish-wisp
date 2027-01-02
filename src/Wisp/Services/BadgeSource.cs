using Blish_HUD;
using Blish_HUD.Modules.Managers;
using Gw2Sharp.WebApi.Exceptions;
using Gw2Sharp.WebApi.V2.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Wisp.Interfaces;

namespace Wisp.Services
{
    // 1.1.0: the game API's side of AchievementBadges. Records come from the cache the cards fill, in the cards' own batches.
    public static class BadgeSource
    {
        private const int ApiBatchSize = 200;

        public static AchievementBadges Create(Gw2ApiManager api, IAchievementService achievements, IBitAlignmentService records, Logger logger)
        {
            var badges = new AchievementBadges(
                id => records.TryGetCachedAchievement(id, out var achievement) ? (achievement.Rewards ?? Array.Empty<AchievementReward>()).Select(Read).ToList() : null,
                achievements.RequestTargetCounts,
                ids => NamesAsync(ids, batch => api.Gw2ApiClient.V2.Titles.ManyAsync(batch), t => t.Id, t => t.Name, _ => true),
                ids => NamesAsync(ids, batch => api.Gw2ApiClient.V2.Items.ManyAsync(batch), i => i.Id, i => i.Name, IsKept),
                id => achievements.HasProgress && achievements.HasFinishedAchievement(id),
                m => logger.Warn(m));

            records.RecordsFetched += badges.RecordsCame;
            achievements.PlayerAchievementsLoaded += badges.ProgressCame;
            return badges;
        }

        private static BadgeReward Read(AchievementReward reward)
            => reward is AchievementMasteryReward mastery ? new BadgeReward("Mastery", mastery.Id, mastery.Region)
                : reward is AchievementTitleReward title ? new BadgeReward("Title", title.Id)
                : reward is AchievementItemReward item ? new BadgeReward("Item", item.Id)
                : new BadgeReward(reward.Type.RawValue, 0);

        private static bool IsKept(Item item)
        {
            var details = (item as ItemConsumable)?.Details;
            return KeptItems.IsKept(item.Id, item.Type.RawValue, details?.Type.RawValue, details?.UnlockType?.RawValue);
        }

        private static async Task<IReadOnlyDictionary<int, string>> NamesAsync<T>(IReadOnlyCollection<int> ids, Func<IEnumerable<int>, Task<IReadOnlyList<T>>> fetch, Func<T, int> getId, Func<T, string> getName, Func<T, bool> isWanted)
        {
            var names = new Dictionary<int, string>();

            for (var i = 0; i < ids.Count; i += ApiBatchSize)
            {
                try
                {
                    foreach (var fetched in (await fetch(ids.Skip(i).Take(ApiBatchSize)).ConfigureAwait(false)).Where(isWanted))
                    {
                        names[getId(fetched)] = getName(fetched);
                    }
                }
                catch (NotFoundException)
                {
                    // The API has none of them.
                }
            }

            return names;
        }
    }
}
