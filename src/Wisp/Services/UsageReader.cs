using System;
using System.Collections.Generic;
using System.Linq;
using Blish_HUD;
using Blish_HUD.Settings;
using Wisp.Interfaces;
using Wisp.Models;
using Wisp.UserInterface.Windows;

namespace Wisp.Services
{
    // 0.31.0 (docs/USAGE-STATS.md): how things are now, for UsageStats: main thread, once a second, and only after a yes.
    public sealed class UsageReader
    {
        private readonly DependencyInjectionContainer container;
        private readonly SettingEntry<PackItemsMode> packItems;
        private readonly Wisp.Guide.WispGuideService guideService;
        private readonly Func<AchievementOverviewWindow> overviewWindow;
        private readonly Func<AchievementTrackWindow> targetList;
        private readonly List<(int Bit, SettingEntry<bool> Setting)> features;

        // Both worked out again only when what they come from is replaced.
        private (object Achievements, object Instances) storySource;
        private HashSet<int> storyIds = new HashSet<int>();
        private object achievementsSource;
        private int? achievementsDone;
        private object storySnapshot;
        private int? storyDone;

        // overviewWindow, targetList: null while there's no such window yet.
        public UsageReader(DependencyInjectionContainer container, SettingCollection settings, SettingEntry<PackItemsMode> packItems, Wisp.Guide.WispGuideService guideService, Func<AchievementOverviewWindow> overviewWindow, Func<AchievementTrackWindow> targetList)
        {
            this.container = container;
            this.packItems = packItems;
            this.guideService = guideService;
            this.overviewWindow = overviewWindow;
            this.targetList = targetList;
            this.features = UsageFeatures.All
                .Where(f => f.Setting != null)
                .Select(f => (UsageFeatures.Bit(f.Name), settings[f.Setting] as SettingEntry<bool>))
                .Where(f => f.Item2 != null)
                .ToList();
        }

        public UsageSample Read()
        {
            var tracked = this.container.AchievementTrackerService.ActiveAchievements.ToList();
            var story = this.StoryIds();
            var storyTracked = tracked.Count(story.Contains);
            var guidedTo = new HashSet<int>();
            var arrows = this.targetList()?.AddArrowTargets(guidedTo) ?? false;
            var guiding = this.guideService.Guiding;

            if (guiding != null)
            {
                _ = guidedTo.Add(guiding.Value.AchievementId);
            }

            return new UsageSample
            {
                InGame = GameService.GameIntegration.Gw2Instance.IsInGame,
                Character = GameService.Gw2Mumble.PlayerCharacter.Name,
                TrackedStory = storyTracked,
                TrackedOther = tracked.Count - storyTracked,
                TrackedPackItems = tracked.Count(id => this.container.MarkerPackIndexService.TryGet(id, out _)),
                TargetList = this.targetList()?.Visible ?? false,
                Wisp = guiding is null ? UsageWisp.None : guiding.Value.World ? UsageWisp.World : UsageWisp.Flat,
                Arrows = arrows,
                GuidedTo = guidedTo,
                BhudLens = IsOn(Wisp.Guide.LiveWispStatus.BhudLensNamespace),
                Pathing = IsOn("bh.community.pathing"),
                PackItems = this.packItems.Value,
                Tab = this.overviewWindow()?.ShownTab,
                Inspector = this.container.InspectorWindowManager.IsShown,
                PathingProfiles = this.container.PathingProfileService.Profiles.Count,
                On = this.On(),
                AchievementsDone = this.AchievementsDone(),
                StoryDone = this.StoryDone(),
            };
        }

        private static bool IsOn(string moduleNamespace)
            => GameService.Module.Modules.Any(m => m.Enabled && m.Manifest?.Namespace == moduleNamespace);

        private int On()
        {
            var on = this.packItems.Value == PackItemsMode.Tracked ? UsageFeatures.Bit(UsageFeatures.PackItems) : 0;
            on |= this.container.PathingProfileService.PerCharacter ? UsageFeatures.Bit(UsageFeatures.PathingPerCharacter) : 0;

            foreach (var (bit, setting) in this.features)
            {
                on |= setting.Value ? bit : 0;
            }

            return on;
        }

        // As the Story tab has them: tied to a story, or to one of its instances.
        private HashSet<int> StoryIds()
        {
            var source = ((object)this.container.StoryService.StoryAchievements, (object)this.container.StoryService.Instances);

            if (!ReferenceEquals(source.Item1, this.storySource.Achievements) || !ReferenceEquals(source.Item2, this.storySource.Instances))
            {
                this.storyIds = new HashSet<int>(this.container.StoryService.StoryAchievements.Values.SelectMany(ids => ids).Concat(this.container.StoryService.Instances.Keys));
                this.storySource = source;
            }

            return this.storyIds;
        }

        // Of the achievements Wisp knows. Only by the account's own progress, not what was saved last time.
        private int? AchievementsDone()
        {
            var service = this.container.AchievementService;
            var known = service.AchievementsById;

            if (service.ApiStatus != AchievementApiStatus.Ok || known is null)
            {
                return null;
            }

            var progress = service.PlayerAchievementsById;
            if (!ReferenceEquals(progress, this.achievementsSource))
            {
                this.achievementsDone = UsageCounter.Share(progress.Values.Count(a => a.Done && known.ContainsKey(a.Id)), known.Count);
                this.achievementsSource = progress;
            }

            return this.achievementsDone;
        }

        // Of the character being played, without the paths they didn't take.
        private int? StoryDone()
        {
            var service = this.container.StoryService;
            var snapshot = service.Snapshot;

            if (snapshot is null || snapshot.CharacterName != service.CharacterName)
            {
                return null;
            }

            if (!ReferenceEquals(snapshot, this.storySnapshot))
            {
                var quests = snapshot.Seasons.SelectMany(s => s.Stories).SelectMany(s => s.Quests).Where(q => !q.NotTaken).ToList();
                this.storyDone = UsageCounter.Share(quests.Count(q => q.Done), quests.Count);
                this.storySnapshot = snapshot;
            }

            return this.storyDone;
        }
    }
}
