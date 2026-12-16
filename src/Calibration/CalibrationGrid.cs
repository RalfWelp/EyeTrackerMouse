using System.Drawing;

namespace EyeTrackerMouse;

internal static class CalibrationGrid
{
    private const int GridSize = 5;
    public const int PointCount = GridSize * GridSize;
    public const int PointRadius = 16;

    public static Point PointPosition(Size clientSize, int index)
    {
        int marginX = Math.Max(PointRadius + 6, clientSize.Width / 20);
        int marginY = Math.Max(PointRadius + 59, clientSize.Height / 20);
        int x = marginX + (clientSize.Width - 2 * marginX) * (index % GridSize) / (GridSize - 1);
        int y = marginY + (clientSize.Height - 2 * marginY) * (index / GridSize) / (GridSize - 1);
        return new Point(x, y);
    }

    public static void DrawPoint(Graphics graphics, Point center, Color color)
    {
        using var brush = new SolidBrush(color);
        graphics.FillEllipse(brush, center.X - PointRadius, center.Y - PointRadius, PointRadius * 2, PointRadius * 2);
        graphics.DrawEllipse(Pens.White, center.X - PointRadius, center.Y - PointRadius, PointRadius * 2, PointRadius * 2);
    }
}
