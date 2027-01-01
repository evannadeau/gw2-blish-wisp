namespace Wisp.Models.Persistence
{
    // On-disk shape of one unlabelled pin or trail the player stopped the guiding to (see DismissedPinService). X and Z are the pack
    // marker's own fields, unchanged since the first version: an older Wisp reads just those, and hides that one point.
    public class DismissedPin
    {
        public int MapId { get; set; }

        public float X { get; set; }

        public float Z { get; set; }

        // 0.33.2, for a trail: this is one of its points, and the whole connected trail goes with it. Y is that point's third field.
        public bool Trail { get; set; }

        public float Y { get; set; }

        // 0.33.2: the step (API bit) it was dropped for with a right-click in the Inspector. Null: the Stop guiding button.
        public int? Step { get; set; }

        // 0.33.2: dropped by the same click as the one before it in the list, so one Undo brings both back.
        public bool WithPrevious { get; set; }

        public DismissedPin Clone() => (DismissedPin)this.MemberwiseClone();
    }
}
