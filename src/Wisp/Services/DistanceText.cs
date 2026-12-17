using Wisp.Models;

namespace Wisp.Services
{
    // One way to say "how far", so the Target List row, the Nearest strip, the Inspector's Next line, the
    // card and the tooltips stop disagreeing ("~12 m" in one, "12 m (ground)" in another).
    public static class DistanceText
    {
        // A height gap under this is noise next to the walking distance, and is left out.
        public const float HeightHintMinMetres = 5f;

        // "12 m", or "~12 m" when the position is only known on the ground plane or as an area (so the
        // number cannot move when you gain altitude, and may be off by the wiki's own error).
        public static string Metres(RemainingObjective objective)
            => (objective.Precision == ObjectivePrecision.Exact ? string.Empty : "~") + objective.DistanceMetres.ToString("F0") + " m";

        // "8 m up" / "8 m down" for a pack objective at least 5 m above or below the player; null for a
        // ground-only or area objective (no height to speak of) and for small gaps.
        public static string HeightHint(RemainingObjective objective, float playerZ)
        {
            if (objective.Precision != ObjectivePrecision.Exact)
            {
                return null;
            }

            var delta = objective.Position.Z - playerZ;
            return System.Math.Abs(delta) < HeightHintMinMetres
                ? null
                : System.Math.Abs(delta).ToString("F0") + " m " + (delta > 0f ? "up" : "down");
        }

        // The distance as shown beside an objective's name: "12 m", "~12 m", or "12 m, 8 m up".
        public static string Format(RemainingObjective objective, float playerZ)
        {
            var height = HeightHint(objective, playerZ);
            return height is null ? Metres(objective) : Metres(objective) + ", " + height;
        }
    }
}
