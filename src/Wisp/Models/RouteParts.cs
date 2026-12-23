namespace Wisp.Models
{
    // 0.20.0: how much of a shown route Pathing draws. Bits, so what two routes want can be combined; stored as a number.
    public enum RouteParts
    {
        PointsOnly = 1,
        PathsOnly = 2,
        PointsAndPaths = PointsOnly | PathsOnly,
    }
}
