using System.Collections.Generic;
using System.Linq;
using Wisp.Models;

namespace Wisp.Services
{
    // 0.33.2: the areas of one map that an achievement's steps name, by whether those steps are done. An unlabelled point can't be
    // ticked off itself, but in the area of a finished step it belonged to that step.
    public sealed class StepAreas
    {
        public static readonly StepAreas None = new StepAreas(new (MapSector, bool)[0], false);

        private readonly List<MapSector> finished;
        private readonly List<MapSector> open;
        private readonly bool unplacedOpenStep;

        // steps: the area each step names, and whether that step is done. Several steps can share one (three posters in Shire of
        // Beetletun), so an area is finished once all of them are. unplacedOpenStep: an unfinished step could be anywhere on this map.
        public StepAreas(IEnumerable<(MapSector Area, bool Finished)> steps, bool unplacedOpenStep)
        {
            var byArea = steps.GroupBy(s => s.Area).ToLookup(g => g.All(s => s.Finished), g => g.Key);
            this.finished = byArea[true].ToList();
            this.open = byArea[false].ToList();
            this.unplacedOpenStep = unplacedOpenStep;
        }

        // A marker goes by where it is. A trail passes through other areas, so it goes as one or not at all: only when it comes by a
        // finished step's area and can't be the way to an unfinished one.
        public bool Covers(RoutePiece piece)
            => this.finished.Count > 0 && (piece.IsTrail
                ? !this.unplacedOpenStep && this.finished.Any(piece.Touches) && !this.open.Any(piece.Touches)
                : this.finished.Any(piece.Touches));
    }
}
