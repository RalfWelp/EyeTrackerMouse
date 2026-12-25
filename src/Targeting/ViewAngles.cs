namespace EyeTrackerMouse.Targeting;

/// <summary>
/// Perspective projection of a 3D game view on screen (docs/ROADMAP.md, section 3.6). A
/// screen point maps to a view direction through the horizontal field of view; the angle
/// between two directions does not depend on resolution, and unlike a pixel distance it
/// stays the same towards the edges of a wide field of view.
/// </summary>
internal sealed record ViewProjection(double CenterX, double CenterY, double HalfWidth, double TanHalfFov)
{
    /// <summary>Viewport in screen pixels and horizontal field of view; null if not usable.</summary>
    public static ViewProjection? Create(double left, double top, double width, double height, double horizontalFovDeg)
    {
        if (!double.IsFinite(left) || !double.IsFinite(top) || !(width > 0) || !(height > 0) ||
            !double.IsFinite(width) || !double.IsFinite(height) || !(horizontalFovDeg > 0) || !(horizontalFovDeg < 180))
            return null;
        return new ViewProjection(left + width / 2, top + height / 2, width / 2,
            Math.Tan(horizontalFovDeg * Math.PI / 360));
    }

    /// <summary>Angle in degrees between the view directions through two screen points.</summary>
    public double AngleDeg(double ax, double ay, double bx, double by)
    {
        var (x1, y1, z1) = Direction(ax, ay);
        var (x2, y2, z2) = Direction(bx, by);
        double cx = y1 * z2 - z1 * y2, cy = z1 * x2 - x1 * z2, cz = x1 * y2 - y1 * x2;
        // atan2 of |cross| and dot stays precise for small angles, unlike acos.
        return Math.Atan2(Math.Sqrt(cx * cx + cy * cy + cz * cz), x1 * x2 + y1 * y2 + z1 * z2) * 180 / Math.PI;
    }

    private (double X, double Y, double Z) Direction(double x, double y)
    {
        double u = (x - CenterX) / HalfWidth * TanHalfFov;
        double v = (y - CenterY) / HalfWidth * TanHalfFov;
        double n = Math.Sqrt(1 + u * u + v * v);
        return (1 / n, u / n, v / n);
    }
}

/// <summary>
/// Targets of a 3D view ranked by angle: each target's aim point (screen pixels, by node
/// id) and the largest distance between gaze and target at which a target is a candidate.
/// The distance is the angle to the aim point minus <see cref="BoxShare"/> of the box's
/// angular radius towards the gaze (an ellipse through the box edges), so a near target
/// stays a candidate while the gaze is on its body away from the centre. The mod's boxes
/// are too wide for near enemies, hence only a share of them counts.
/// </summary>
internal sealed record AngularTargets(ViewProjection View, IReadOnlyDictionary<string, double[]> Aim, double RadiusDeg,
    double BoxShare = 0.5)
{
    /// <summary>Angle between gaze and the target's aim point; null without a usable aim point.</summary>
    public double? Angle(string id, double gazeX, double gazeY)
    {
        if (!TryGetAim(id, out double ax, out double ay) || !double.IsFinite(gazeX) || !double.IsFinite(gazeY))
            return null;
        return View.AngleDeg(gazeX, gazeY, ax, ay);
    }

    /// <summary>Distance in degrees used for ranking (see the type); null without an aim point.</summary>
    public double? Distance(GameNode node, double gazeX, double gazeY)
    {
        if (Angle(node.Id, gazeX, gazeY) is not double center || !TryGetAim(node.Id, out double ax, out double ay))
            return null;
        double[] rect = node.Rect;
        if (BoxShare <= 0 || center == 0 || rect.Length != 4 || rect.Any(value => !double.IsFinite(value)))
            return center;
        double edgeX = gazeX >= ax ? rect[0] + rect[2] : rect[0];
        double edgeY = gazeY >= ay ? rect[1] + rect[3] : rect[1];
        // Edges on the wrong side of the aim point (clamped boxes) give no extent.
        double h = (gazeX >= ax) == (edgeX >= ax) ? View.AngleDeg(ax, ay, edgeX, ay) : 0;
        double v = (gazeY >= ay) == (edgeY >= ay) ? View.AngleDeg(ax, ay, ax, edgeY) : 0;
        double dx = gazeX - ax, dy = gazeY - ay, length = Math.Sqrt(dx * dx + dy * dy);
        double radius = h <= 0 || v <= 0 || length == 0 ? 0 :
            h * v / Math.Sqrt(Math.Pow(v * dx / length, 2) + Math.Pow(h * dy / length, 2));
        return Math.Max(0, center - BoxShare * radius);
    }

    private bool TryGetAim(string id, out double x, out double y)
    {
        x = y = 0;
        if (!Aim.TryGetValue(id, out double[]? aim) || aim.Length != 2 ||
            !double.IsFinite(aim[0]) || !double.IsFinite(aim[1]))
            return false;
        (x, y) = (aim[0], aim[1]);
        return true;
    }
}
