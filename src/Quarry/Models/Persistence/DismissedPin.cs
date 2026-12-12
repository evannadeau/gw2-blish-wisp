namespace Quarry.Models.Persistence
{
    // On-disk shape of one dismissed unlabelled pin (see DismissedPinService). X and Z are the pack
    // marker's horizontal position, the same fields ObjectiveGeometry reads.
    public class DismissedPin
    {
        public int MapId { get; set; }

        public float X { get; set; }

        public float Z { get; set; }
    }
}
