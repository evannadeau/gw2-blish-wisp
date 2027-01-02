using Blish_HUD;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.UserInterface.Controls;
using Wisp.WikiData.Achievement;

namespace Wisp.Services.Factories
{
    public class AchievementCardFactory : IAchievementCardFactory
    {
        private readonly IAchievementTrackerService achievementTrackerService;
        private readonly IAchievementService achievementService;
        private readonly ITextureService textureService;
        private readonly IHuntService huntService;
        private readonly INearestObjectiveService nearestObjectiveService;
        private readonly ICurrentMapService currentMapService;

        private readonly IObjectiveHintService objectiveHintService;
        private readonly IRoutePartsService routeParts;
        private readonly CharacterSwitchService characterSwitchService;
        private readonly AchievementBadges badges;

        public AchievementCardFactory(
            IAchievementTrackerService achievementTrackerService,
            IAchievementService achievementService,
            ITextureService textureService,
            IHuntService huntService,
            INearestObjectiveService nearestObjectiveService,
            ICurrentMapService currentMapService,
            IObjectiveHintService objectiveHintService,
            IRoutePartsService routeParts,
            CharacterSwitchService characterSwitchService,
            AchievementBadges badges)
        {
            this.badges = badges;
            this.characterSwitchService = characterSwitchService;
            this.routeParts = routeParts;
            this.objectiveHintService = objectiveHintService;
            this.achievementTrackerService = achievementTrackerService;
            this.achievementService = achievementService;
            this.textureService = textureService;
            this.huntService = huntService;
            this.nearestObjectiveService = nearestObjectiveService;
            this.currentMapService = currentMapService;
        }

        public AchievementCard Create(AchievementTableEntry achievement, string icon, GuidanceInfo guidance = null, IHereCardActions hereCardActions = null, int? rank = null, string lockReason = null)
            => new AchievementCard(
                achievement,
                this.achievementTrackerService,
                this.characterSwitchService,
                this.achievementService,
                this.textureService,
                this.huntService,
                this.routeParts,
                this.nearestObjectiveService,
                this.currentMapService,
                this.objectiveHintService,
                icon,
                guidance,
                hereCardActions,
                rank,
                this.badges,
                lockReason);
    }
}
