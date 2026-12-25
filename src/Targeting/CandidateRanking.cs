namespace EyeTrackerMouse.Targeting;

internal static class CandidateRanking
{
    public static double DistanceSquared(double x, double y, double[] rect)
    {
        double dx = Math.Max(Math.Max(rect[0] - x, 0), x - (rect[0] + rect[2]));
        double dy = Math.Max(Math.Max(rect[1] - y, 0), y - (rect[1] + rect[3]));
        return dx * dx + dy * dy;
    }

    /// <summary>
    /// Nodes nearest to the gaze first: by pixel distance to the rectangle (2D screens), or,
    /// for a 3D view, by angular distance (<see cref="AngularTargets.Distance"/>), keeping only
    /// targets within the radius; ties (gaze on several bodies) go to the nearer aim point.
    /// </summary>
    public static GameNode[] Rank(IEnumerable<GameNode> nodes, double x, double y, AngularTargets? angular = null)
    {
        if (angular == null)
            return nodes.OrderBy(node => DistanceSquared(x, y, node.Rect))
                .ThenBy(node => node.Id, StringComparer.Ordinal).ToArray();
        return nodes.Select(node => (Node: node, Distance: angular.Distance(node, x, y), Angle: angular.Angle(node.Id, x, y)))
            .Where(entry => entry.Distance is double distance && distance <= angular.RadiusDeg)
            .OrderBy(entry => entry.Distance)
            .ThenBy(entry => entry.Angle)
            .ThenBy(entry => entry.Node.Id, StringComparer.Ordinal)
            .Select(entry => entry.Node).ToArray();
    }
}
