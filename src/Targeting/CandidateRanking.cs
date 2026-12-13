namespace EyeTrackerMouse.Targeting;

internal static class CandidateRanking
{
    public static double DistanceSquared(double x, double y, double[] rect)
    {
        double dx = Math.Max(Math.Max(rect[0] - x, 0), x - (rect[0] + rect[2]));
        double dy = Math.Max(Math.Max(rect[1] - y, 0), y - (rect[1] + rect[3]));
        return dx * dx + dy * dy;
    }

    public static GameNode[] Rank(IEnumerable<GameNode> nodes, double x, double y) =>
        nodes.OrderBy(node => DistanceSquared(x, y, node.Rect))
            .ThenBy(node => node.Id, StringComparer.Ordinal).ToArray();
}
