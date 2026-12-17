using Microsoft.Xna.Framework;
using Wisp.Models;

namespace Wisp.Services
{
    // One way to say "how far", so the Target List row, the Nearest strip, the Inspector's Next line, the
    // card and the tooltips stop disagreeing ("~12 m" in one, "12 m (ground)" in another).
    public static class DistanceText
    {
        // "12 m", or "~12 m" when the position is only known on the ground plane or as an area (so the
        // number cannot move when you gain altitude, and may be off by the wiki's own error).
        public static string Metres(RemainingObjective objective)
            => (objective.Precision == ObjectivePrecision.Exact ? string.Empty : "~") + objective.DistanceMetres.ToString("F0") + " m";

        // "8 m up" / "8 m down" for a pack objective when the player is close and on another level (the
        // thresholds are DirectionMath.HeightShown*); null for a ground-only or area objective (no height
        // to speak of) and whenever the rule says it would not help.
        public static string HeightHint(RemainingObjective objective, Vector3 player)
        {
            if (objective.Precision != ObjectivePrecision.Exact)
            {
                return null;
            }

            var delta = objective.Position.Z - player.Z;
            var dx = objective.Position.X - player.X;
            var dy = objective.Position.Y - player.Y;
            var ground = (float)System.Math.Sqrt((dx * dx) + (dy * dy));

            return DirectionMath.ShowHeight(ground, delta)
                ? System.Math.Abs(delta).ToString("F0") + " m " + (delta > 0f ? "up" : "down")
                : null;
        }

        // The distance as shown beside an objective's name: "12 m", "~12 m", or "12 m, 8 m up".
        public static string Format(RemainingObjective objective, Vector3 player)
        {
            var height = HeightHint(objective, player);
            return height is null ? Metres(objective) : Metres(objective) + ", " + height;
        }
    }
}
