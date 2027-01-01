using System;
using Wisp.Models.Markers;

namespace Wisp.Services
{
    // 0.33.2: what decides whether one achievement's unlabelled points still count as left, asked by RouteShape.UntaggedLeft for
    // everything that shows or follows them.
    public sealed class UntaggedRule
    {
        // Every step the wiki puts on this map is done.
        public Func<int, bool> MapFinished { get; set; }

        public Func<int, StepAreas> Areas { get; set; }

        // The player stopped the guiding to something of this achievement. Without that, a point with no guid (every point of a trail)
        // can't be done.
        public bool AnyDismissed { get; set; }

        // Dismissed by itself, or gathered in Pathing.
        public Func<AchievementObjective, bool> PinDone { get; set; }

        public Func<RoutePiece, bool> TrailDropped { get; set; }
    }
}
