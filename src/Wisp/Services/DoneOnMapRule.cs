using System;
using Wisp.Models;

namespace Wisp.Services
{
    // 0.34.0: whether nothing of an achievement's route is left on a map, so that its points and paths can be hidden there. What isn't known
    // yet is never done: hiding something that's still to do is worse than showing something that isn't.
    public sealed class DoneOnMapRule
    {
        public bool HasRouteHere { get; set; }

        // By the API. Wisp let go of its route then, so one that's on was switched on for its own sake.
        public bool AchievementDone { get; set; }

        // By the player's own ticks too.
        public bool EveryStepDone { get; set; }

        // The wiki places steps of it somewhere. Which map that is takes the order of the steps and the map's own data.
        public bool HasWikiSteps { get; set; }

        public bool StepOrderKnown { get; set; }

        public bool MapKnown { get; set; }

        public Func<GuidanceTier> Guidance { get; set; }

        // 0.35.0: the account's achievements are in, or those saved last time.
        public bool ProgressKnown { get; set; } = true;

        // Null for "not known yet", when a map that was done before stays so for a while (RoutePartsService).
        public bool? Answer
            => this.IsDone ? true
                : this.HasRouteHere && !this.AchievementDone && (!this.ProgressKnown || (this.HasWikiSteps && !(this.StepOrderKnown && this.MapKnown))) ? (bool?)null
                : false;

        public bool IsDone
            => this.HasRouteHere
                && !this.AchievementDone
                && (this.EveryStepDone
                    || ((!this.HasWikiSteps || (this.StepOrderKnown && this.MapKnown)) && this.Guidance() == GuidanceTier.None));
    }
}
