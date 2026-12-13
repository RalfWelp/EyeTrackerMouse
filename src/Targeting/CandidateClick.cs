namespace EyeTrackerMouse.Targeting;

internal static class CandidateClick
{
    private const string HandCardClass = "NCardHolderHitbox";

    public static bool MatchesCurrent(GameSnapshot original, GameNode selected, Point point,
        GameSnapshot current, IEnumerable<Rectangle> screens)
    {
        if (original.Screen != current.Screen || original.Window != current.Window ||
            original.Aim?.Id != current.Aim?.Id || original.Aim?.TargetType != current.Aim?.TargetType)
            return false;
        GameNode[] nodes = current.Aim?.Targets ?? current.Nodes;
        GameNode[] matches = nodes.Where(node => node.Id == selected.Id).Take(2).ToArray();
        return matches.Length == 1 && matches[0].Enabled && matches[0].Class == selected.Class &&
            TryGetPoint(matches[0], current, screens, out Point currentPoint) && currentPoint == point;
    }

    public static bool TryGetPoint(GameNode node, GameSnapshot snapshot, IEnumerable<Rectangle> screens, out Point point)
    {
        if (snapshot.Screen != "NCombatRoom" || node.Class != HandCardClass)
            return TryGetPoint(node, snapshot.Window, screens, out point);

        point = default;
        if (!node.Enabled || !TryGetArea(node.Rect, out Area card) ||
            snapshot.Window.Width <= 0 || snapshot.Window.Height <= 0)
            return false;

        var window = new Area(snapshot.Window.X, snapshot.Window.Y,
            (double)snapshot.Window.X + snapshot.Window.Width, (double)snapshot.Window.Y + snapshot.Window.Height);
        var visible = new List<Area>();
        foreach (Rectangle screen in screens)
        {
            var display = new Area(screen.Left, screen.Top, (double)screen.Left + screen.Width,
                (double)screen.Top + screen.Height);
            if (Intersect(card, window, out Area inWindow) && Intersect(inWindow, display, out Area onScreen))
                visible.Add(onScreen);
        }

        foreach (GameNode other in snapshot.Nodes)
        {
            if (other.Id == node.Id || other.Class != HandCardClass || !TryGetArea(other.Rect, out Area cover))
                continue;
            var remaining = new List<Area>();
            foreach (Area area in visible)
            {
                if (!Intersect(area, cover, out Area overlap))
                {
                    remaining.Add(area);
                    continue;
                }
                AddArea(remaining, area.Left, area.Top, area.Right, overlap.Top);
                AddArea(remaining, area.Left, overlap.Bottom, area.Right, area.Bottom);
                AddArea(remaining, area.Left, overlap.Top, overlap.Left, overlap.Bottom);
                AddArea(remaining, overlap.Right, overlap.Top, area.Right, overlap.Bottom);
            }
            if (remaining.Count > 4096) return false;
            visible = remaining;
            if (visible.Count == 0) return false;
        }

        foreach (Area area in visible.OrderByDescending(a => (a.Right - a.Left) * (a.Bottom - a.Top)))
        {
            double x = Math.Max(Math.Ceiling(area.Left), Math.Floor(area.Left + (area.Right - area.Left) / 2));
            double y = Math.Max(Math.Ceiling(area.Top), Math.Floor(area.Top + (area.Bottom - area.Top) / 2));
            if (x >= area.Left && x < area.Right && y >= area.Top && y < area.Bottom &&
                x >= int.MinValue && x <= int.MaxValue && y >= int.MinValue && y <= int.MaxValue)
            {
                point = new Point((int)x, (int)y);
                return true;
            }
        }
        return false;
    }

    public static bool TryGetPoint(GameNode node, GameWindow window, IEnumerable<Rectangle> screens, out Point point)
    {
        point = default;
        double[] rect = node.Rect;
        if (!node.Enabled || rect.Length != 4 || rect.Any(value => !double.IsFinite(value)) ||
            rect[2] <= 0 || rect[3] <= 0 || window.Width <= 0 || window.Height <= 0)
            return false;
        double x = Math.Floor(rect[0] + rect[2] / 2);
        double y = Math.Floor(rect[1] + rect[3] / 2);
        if (!double.IsFinite(x) || !double.IsFinite(y) ||
            x < int.MinValue || x > int.MaxValue || y < int.MinValue || y > int.MaxValue ||
            x < rect[0] || x >= rect[0] + rect[2] || y < rect[1] || y >= rect[1] + rect[3] ||
            x < window.X || x >= (double)window.X + window.Width ||
            y < window.Y || y >= (double)window.Y + window.Height)
            return false;
        var target = new Point((int)x, (int)y);
        if (!screens.Any(screen => screen.Contains(target))) return false;
        point = target;
        return true;
    }

    private readonly record struct Area(double Left, double Top, double Right, double Bottom);

    private static bool TryGetArea(double[] rect, out Area area)
    {
        area = default;
        if (rect.Length != 4 || rect.Any(value => !double.IsFinite(value)) || rect[2] <= 0 || rect[3] <= 0)
            return false;
        double right = rect[0] + rect[2];
        double bottom = rect[1] + rect[3];
        if (!double.IsFinite(right) || !double.IsFinite(bottom)) return false;
        area = new Area(rect[0], rect[1], right, bottom);
        return true;
    }

    private static bool Intersect(Area a, Area b, out Area intersection)
    {
        intersection = new Area(Math.Max(a.Left, b.Left), Math.Max(a.Top, b.Top),
            Math.Min(a.Right, b.Right), Math.Min(a.Bottom, b.Bottom));
        return intersection.Left < intersection.Right && intersection.Top < intersection.Bottom;
    }

    private static void AddArea(List<Area> areas, double left, double top, double right, double bottom)
    {
        if (left < right && top < bottom) areas.Add(new Area(left, top, right, bottom));
    }
}
